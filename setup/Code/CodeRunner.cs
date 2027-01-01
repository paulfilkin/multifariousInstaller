using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// Runs a script's <c>[Code]</c> (TDD 4.6) by walking what <see cref="CodeParser"/> read and <see cref="CodeChecker"/>
/// checked: nothing is compiled, so it runs under NativeAOT.  The global variables live as long as this does, so
/// what one event sets a later one reads.  One call runs at a time.
/// </summary>
public sealed class CodeRunner
{
    /// <summary>How deep calls can nest before the code is stopped, so a function that calls itself for ever ends
    /// as a failure and not as a crash.</summary>
    public const int DeepestCalls = 200;

    /// <summary>What <c>Exec</c> gives for the exit code of a program it didn't wait for, as an installer Inno
    /// Setup made does: Windows' number for a program that is still running.</summary>
    private const int StillRunning = 259;

    private enum Flow
    {
        On,
        Break,
        Exit,
    }

    private readonly CodeProgram program;
    private readonly ICodeHost host;
    private readonly Cell[] globals;
    private readonly Dictionary<string, nint> libraries = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Routine, nint> imports = [];
    private readonly object gate = new();
    private int depth;

    public CodeRunner(CodeProgram program, ICodeHost host)
    {
        this.program = program;
        this.host = host;
        globals = new Cell[program.GlobalSlots];
        foreach (var variable in program.Globals) globals[variable.Slot] = new Cell { Value = CodeValue.Start(variable.Type.Type) };
    }

    /// <summary>Whether the code has a function or procedure of this name.</summary>
    public bool Has(string name) => program.Has(name);

    /// <summary>Calls a function that takes nothing and gives a Boolean: an event, or a <c>Check</c>.</summary>
    /// <exception cref="CodeFailure">The code failed.</exception>
    public bool CallFunction(string name) => Call(name, null).Truth;

    /// <summary>Calls a procedure that takes nothing, or one number: an event.</summary>
    /// <exception cref="CodeFailure">The code failed.</exception>
    public void CallProcedure(string name, long? argument = null) => Call(name, argument);

    private CodeValue Call(string name, long? argument)
    {
        var routine = program.Find(name) ?? throw new ArgumentException($"[Code] has no '{name}'.", nameof(name));
        if (routine.Parameters.Count != (argument is null ? 0 : 1)) throw new ArgumentException($"'{name}' does not take that.", nameof(argument));

        lock (gate)
        {
            var frame = Frame(routine);
            if (argument is { } given) frame[routine.Function ? 1 : 0] = new Cell { Value = CodeValue.Of(given) };
            return Run(routine, frame, routine.At);
        }
    }

    /// <summary>A routine's variables, each at its start: the result, the parameters still to fill, the locals.</summary>
    private static Cell[] Frame(Routine routine)
    {
        var frame = new Cell[routine.Slots];
        if (routine.Function) frame[0] = new Cell { Value = CodeValue.Start(routine.ResultType) };
        foreach (var local in routine.Locals) frame[local.Slot] = new Cell { Value = CodeValue.Start(local.Type.Type) };
        return frame;
    }

    private CodeValue Run(Routine routine, Cell[] frame, Origin at)
    {
        if (depth >= DeepestCalls) throw CodeFailure.TooDeep(at, DeepestCalls);

        depth++;
        try
        {
            Execute(routine.Body!, frame);
        }
        finally
        {
            depth--;
        }

        return routine.Function ? frame[0].Value : default;
    }

    // Statements

    private Flow Execute(Stmt statement, Cell[] frame)
    {
        switch (statement)
        {
            case BlockStmt block:
                return Execute(block.Body, frame);

            case AssignStmt assign:
                Variable(assign.Target, frame).Value = Kept(assign.Target.Type, Evaluate(assign.Value, frame));
                return Flow.On;

            case CallStmt call:
                Evaluate(call.Call, frame);
                return Flow.On;

            case IfStmt branch:
                if (Evaluate(branch.Condition, frame).Truth) return Execute(branch.Then, frame);
                return branch.Otherwise is null ? Flow.On : Execute(branch.Otherwise, frame);

            case WhileStmt loop:
                while (Evaluate(loop.Condition, frame).Truth)
                {
                    var flow = Execute(loop.Body, frame);
                    if (flow == Flow.Break) break;
                    if (flow == Flow.Exit) return Flow.Exit;
                }

                return Flow.On;

            case RepeatStmt loop:
                do
                {
                    var flow = Execute(loop.Body, frame);
                    if (flow == Flow.Break) break;
                    if (flow == Flow.Exit) return Flow.Exit;
                }
                while (!Evaluate(loop.Condition, frame).Truth);

                return Flow.On;

            case ForStmt loop:
                // Both ends are worked out once, before the first turn.
                var counter = Variable(loop.Variable, frame);
                var from = Evaluate(loop.From, frame).Number;
                var to = Evaluate(loop.To, frame).Number;
                for (var i = from; i <= to; i++)
                {
                    counter.Value = Kept(loop.Variable.Type, CodeValue.Of(i));
                    var flow = Execute(loop.Body, frame);
                    if (flow == Flow.Break) break;
                    if (flow == Flow.Exit) return Flow.Exit;
                }

                return Flow.On;

            case BreakStmt:
                return Flow.Break;

            case ExitStmt:
                return Flow.Exit;

            default:
                return Flow.On;
        }
    }

    private Flow Execute(List<Stmt> statements, Cell[] frame)
    {
        foreach (var statement in statements)
        {
            var flow = Execute(statement, frame);
            if (flow != Flow.On) return flow;
        }

        return Flow.On;
    }

    private Cell Variable(NameExpr name, Cell[] frame) => name.Kind == NameKind.Local ? frame[name.Slot] : globals[name.Slot];

    /// <summary>A value as a variable of a type keeps it: a number in the type's width.</summary>
    private static CodeValue Kept(CodeType type, CodeValue value) =>
        value.Text is null ? CodeValue.Of(CodeTypes.Narrow(type, value.Number)) : value;

    // Expressions

    private CodeValue Evaluate(Expr expr, Cell[] frame)
    {
        switch (expr)
        {
            case NumberExpr number:
                return CodeValue.Of(number.Value);

            case TextExpr text:
                return CodeValue.Of(text.Value);

            case NameExpr name:
                return name.Kind switch
                {
                    NameKind.Local => frame[name.Slot].Value,
                    NameKind.Global => globals[name.Slot].Value,
                    NameKind.Constant => name.Constant,
                    NameKind.Routine => Call(name, frame),
                    _ => Support(name, frame),
                };

            case UnaryExpr unary:
                return CodeOperators.Apply(unary.Operator, unary.Type, Evaluate(unary.Operand, frame));

            case BinaryExpr binary:
                var left = Evaluate(binary.Left, frame);

                // The right of 'and' and 'or' is not worked out when the left settles it.
                if (binary.Operator == Operator.And && !left.Truth) return CodeValue.Of(false);
                if (binary.Operator == Operator.Or && left.Truth) return CodeValue.Of(true);

                try
                {
                    return CodeOperators.Apply(binary.Operator, binary.Type, left, Evaluate(binary.Right, frame));
                }
                catch (DivideByZeroException)
                {
                    throw CodeFailure.DivisionByZero(binary.At);
                }

            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>A call of a function or procedure of the code's own.</summary>
    private CodeValue Call(NameExpr call, Cell[] frame)
    {
        var routine = call.Routine!;
        if (routine.Import is not null) return Import(routine, call, frame);

        var called = Frame(routine);
        var slot = routine.Function ? 1 : 0;
        for (var i = 0; i < routine.Parameters.Count; i++)
        {
            var parameter = routine.Parameters[i];
            called[slot++] = parameter.ByReference
                ? Variable((NameExpr)call.Arguments[i], frame)
                : new Cell { Value = Kept(parameter.Type.Type, Evaluate(call.Arguments[i], frame)) };
        }

        return Run(routine, called, call.At);
    }

    // Imports

    /// <summary>
    /// A call of a function in one of Windows' libraries.  Every argument is passed as a value as wide as a
    /// pointer: a number, a Boolean as 0 or 1, a string as the address of its characters with a zero after them.
    /// On x64 that is how such arguments are passed whatever their declared width, so one function pointer for each
    /// number of arguments does for every import, and no code is made while setup runs.
    /// </summary>
    private unsafe CodeValue Import(Routine routine, NameExpr call, Cell[] frame)
    {
        var address = Address(routine, call.At);
        var count = routine.Parameters.Count;
        var arguments = stackalloc nint[CodeChecker.MostImportParameters];
        var texts = new List<nint>();
        try
        {
            for (var i = 0; i < count; i++)
            {
                var value = Evaluate(call.Arguments[i], frame);
                var type = routine.Parameters[i].Type.Type;
                if (value.Text is not null)
                {
                    var text = Marshal.StringToHGlobalUni(value.Text);
                    texts.Add(text);
                    arguments[i] = text;
                }
                else
                {
                    arguments[i] = (nint)CodeTypes.Narrow(type, value.Number);
                }
            }

            var a = arguments;
            var result = count switch
            {
                0 => ((delegate* unmanaged[Stdcall]<nint>)address)(),
                1 => ((delegate* unmanaged[Stdcall]<nint, nint>)address)(a[0]),
                2 => ((delegate* unmanaged[Stdcall]<nint, nint, nint>)address)(a[0], a[1]),
                3 => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint>)address)(a[0], a[1], a[2]),
                4 => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint>)address)(a[0], a[1], a[2], a[3]),
                5 => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, nint>)address)(a[0], a[1], a[2], a[3], a[4]),
                6 => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, nint, nint>)address)(a[0], a[1], a[2], a[3], a[4], a[5]),
                7 => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, nint, nint, nint>)address)(a[0], a[1], a[2], a[3], a[4], a[5], a[6]),
                _ => ((delegate* unmanaged[Stdcall]<nint, nint, nint, nint, nint, nint, nint, nint, nint>)address)(a[0], a[1], a[2], a[3], a[4], a[5], a[6], a[7]),
            };

            // A result narrower than a pointer has nothing to go by in the bits above it.
            return routine.ResultType switch
            {
                CodeType.None => default,
                CodeType.Integer => CodeValue.Of((int)result),
                CodeType.Cardinal => CodeValue.Of((uint)result),
                CodeType.Bool => CodeValue.Of((int)result != 0),
                CodeType.Boolean => CodeValue.Of((byte)result != 0),
                _ => CodeValue.Of((long)result),
            };
        }
        finally
        {
            foreach (var text in texts) Marshal.FreeHGlobal(text);
        }
    }

    /// <summary>Where an import's function is, found the first time it is called.  Its library is loaded from
    /// Windows' system folder and nowhere else, and stays loaded.</summary>
    private nint Address(Routine routine, Origin at)
    {
        if (imports.TryGetValue(routine, out var address)) return address;

        var import = routine.Import!;
        if (!libraries.TryGetValue(import.Library, out var library))
        {
            if (!NativeLibrary.TryLoad(Path.Combine(Environment.SystemDirectory, import.Library), out library)) throw CodeFailure.Library(at, import.Library);
            libraries[import.Library] = library;
        }

        if (!NativeLibrary.TryGetExport(library, import.Name, out address)) throw CodeFailure.Import(at, import.Name, import.Library);

        imports[routine] = address;
        return address;
    }

    // Support functions

    private CodeValue Support(NameExpr call, Cell[] frame)
    {
        var function = call.Support!;
        var arguments = call.Arguments;

        string Text(int index) => Evaluate(arguments[index], frame).Text ?? "";
        long Number(int index) => Evaluate(arguments[index], frame).Number;
        bool Truth(int index) => Evaluate(arguments[index], frame).Truth;
        Cell Given(int index) => Variable((NameExpr)arguments[index], frame);

        switch (function.Id)
        {
            case SupportId.WizardSilent:
                if (host.Uninstalling) throw CodeFailure.NotInTheUninstaller(call.At, function.Name);
                return CodeValue.Of(host.Silent);

            case SupportId.UninstallSilent:
                if (!host.Uninstalling) throw CodeFailure.NotInSetup(call.At, function.Name);
                return CodeValue.Of(host.Silent);

            case SupportId.WizardSelectTasks:
            case SupportId.WizardIsTaskSelected:
                var tasks = Text(0);
                if (host.Uninstalling) throw CodeFailure.NotInTheUninstaller(call.At, function.Name);
                if (!host.HasWizard) throw CodeFailure.NoWizardYet(call.At, function.Name);
                if (function.Id == SupportId.WizardIsTaskSelected) return CodeValue.Of(host.IsTaskSelected(tasks));

                host.SelectTasks(tasks);
                return default;

            case SupportId.ExpandConstant:
                var constant = Text(0);
                try
                {
                    return CodeValue.Of(host.Expand(constant));
                }
                catch (InvalidOperationException error)
                {
                    throw CodeFailure.Constant(call.At, constant, error.Message);
                }

            case SupportId.ParamCount:
                return CodeValue.Of(host.Arguments.Count);

            case SupportId.ParamStr:
                var index = Number(0);
                return CodeValue.Of(index == 0 ? host.Program : index > 0 && index <= host.Arguments.Count ? host.Arguments[(int)index - 1] : "");

            case SupportId.Exec:
            case SupportId.ExecAsOriginalUser:
                // Where setup has no administrator rights, the person who started it is who a program runs as
                // either way (TDD 5.4).
                var file = Text(0);
                var parameters = Text(1);
                var folder = Text(2);
                var show = (int)Number(3);
                var wait = Number(4) == CodeSupport.WaitUntilTerminated;
                int code;
                var started = function.Id == SupportId.ExecAsOriginalUser
                    ? host.ExecAsOriginalUser(file, parameters, folder, show, wait, out code)
                    : host.Exec(file, parameters, folder, show, wait, out code);
                Given(5).Value = CodeValue.Of(started && !wait ? StillRunning : code);
                return CodeValue.Of(started);

            case SupportId.MsgBox:
                var message = Text(0);
                Evaluate(arguments[1], frame);
                return CodeValue.Of(host.MessageBox(message, (int)Number(2)));

            case SupportId.Log:
                host.Log(Text(0));
                return default;

            case SupportId.Sleep:
                host.Sleep((int)Math.Max(0, Number(0)));
                return default;

            case SupportId.CheckForMutexes:
                return CodeValue.Of(Text(0).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(host.MutexExists));

            case SupportId.FileExists:
                return CodeValue.Of(host.FileExists(Text(0)));

            case SupportId.DirExists:
                return CodeValue.Of(host.DirExists(Text(0)));

            case SupportId.DeleteFile:
                return CodeValue.Of(host.DeleteFile(Text(0)));

            case SupportId.DelTree:
                var path = Text(0);
                var isFolder = Truth(1);
                var files = Truth(2);
                return CodeValue.Of(host.DelTree(path, isFolder, files, Truth(3)));

            case SupportId.RegQueryStringValue:
                var root = Number(0);
                var key = Text(1);
                var name = Text(2);
                if (root is not (CodeSupport.RootCurrentUser or CodeSupport.RootLocalMachine)) return CodeValue.Of(false);
                if (!host.QueryRegistryString(root == CodeSupport.RootLocalMachine ? RegistryRoot.Hklm : RegistryRoot.Hkcu, key, name, out var found))
                    return CodeValue.Of(false);

                // The variable is left as it was when there is no such string.
                Given(3).Value = CodeValue.Of(found);
                return CodeValue.Of(true);

            case SupportId.RemoveQuotes:
                return CodeValue.Of(RemoveQuotes(Text(0)));

            case SupportId.AddBackslash:
                var plain = Text(0);
                return CodeValue.Of(plain.Length == 0 || plain.EndsWith('\\') ? plain : plain + "\\");

            case SupportId.ExtractFileDir:
                return CodeValue.Of(ExtractFileDir(Text(0)));

            case SupportId.Pos:
                var sought = Text(0);
                return CodeValue.Of(sought.Length == 0 ? 0 : Text(1).IndexOf(sought, StringComparison.Ordinal) + 1);

            case SupportId.Copy:
                var whole = Text(0);
                var first = Math.Max(1, Number(1));
                var length = Number(2);
                if (length <= 0 || first > whole.Length) return CodeValue.Of("");
                return CodeValue.Of(whole.Substring((int)first - 1, (int)Math.Min(length, whole.Length - first + 1)));

            case SupportId.Length:
                return CodeValue.Of(Text(0).Length);

            case SupportId.UpperCase:
                return CodeValue.Of(Cased(Text(0), upper: true));

            case SupportId.LowerCase:
                return CodeValue.Of(Cased(Text(0), upper: false));

            case SupportId.Trim:
                // Spaces and everything below them, which the ends of lines are.
                var untrimmed = Text(0);
                var start = 0;
                var end = untrimmed.Length;
                while (start < end && untrimmed[start] <= ' ') start++;
                while (end > start && untrimmed[end - 1] <= ' ') end--;
                return CodeValue.Of(untrimmed[start..end]);

            case SupportId.IntToStr:
                return CodeValue.Of(((int)Number(0)).ToString(CultureInfo.InvariantCulture));

            case SupportId.StrToIntDef:
                var digits = Text(0);
                var otherwise = Number(1);
                return CodeValue.Of(ToNumber(digits) ?? otherwise);

            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>A quote at the start goes, and a quote at the end, whether or not the other is there.  Quotes
    /// inside stay.</summary>
    private static string RemoveQuotes(string text)
    {
        if (text.StartsWith('"')) text = text[1..];
        return text.EndsWith('"') ? text[..^1] : text;
    }

    /// <summary>A path without its last part and the backslash before it.  A drive's own folder keeps its
    /// backslash, and a name with no folder has none to give.</summary>
    private static string ExtractFileDir(string path)
    {
        var last = path.LastIndexOfAny(['\\', ':']);
        if (last < 0) return "";

        return path[last] == '\\' && last > 0 && path[last - 1] is not ('\\' or ':') ? path[..last] : path[..(last + 1)];
    }

    /// <summary>The letters a to z in the other case.  Letters with accents stay as they are.</summary>
    private static string Cased(string text, bool upper)
    {
        var result = new StringBuilder(text.Length);
        foreach (var c in text) result.Append(upper ? char.IsAsciiLetterLower(c) ? (char)(c - 32) : c : char.IsAsciiLetterUpper(c) ? (char)(c + 32) : c);
        return result.ToString();
    }

    /// <summary>A whole number of 32 bits, in decimal with a sign or in hexadecimal after <c>$</c>; null for
    /// anything else, a number with a space after it included.</summary>
    private static long? ToNumber(string text)
    {
        var digits = text.TrimStart(' ');
        if (digits.StartsWith('$'))
        {
            return digits.Length is > 1 and <= 9 && uint.TryParse(digits.AsSpan(1), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var hex)
                ? (int)hex
                : null;
        }

        return int.TryParse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number) ? number : null;
    }
}
