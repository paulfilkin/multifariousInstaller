using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>The types <c>[Code]</c> has (TDD 4.6).  The three kinds of whole number can be given to one another.</summary>
internal enum CodeType
{
    /// <summary>No value: what a procedure gives.</summary>
    None,

    /// <summary><c>Integer</c> and <c>LongInt</c>: 32 bits, with a sign.</summary>
    Integer,

    /// <summary><c>Cardinal</c>, <c>LongWord</c> and <c>DWORD</c>: 32 bits, without a sign.</summary>
    Cardinal,

    /// <summary><c>THandle</c>: as wide as a pointer.</summary>
    Handle,

    Boolean,

    /// <summary><c>BOOL</c>, Windows' Boolean of 32 bits.  It is a <see cref="Boolean"/> everywhere but in an
    /// import's result.</summary>
    Bool,

    String,

    /// <summary><c>TSetupStep</c>.</summary>
    SetupStep,

    /// <summary><c>TUninstallStep</c>.</summary>
    UninstallStep,

    /// <summary>What <c>MsgBox</c> takes for its picture: <c>mbConfirmation</c>.</summary>
    MessageKind,

    /// <summary>What <c>Exec</c> takes for its wait: <c>ewNoWait</c>, <c>ewWaitUntilTerminated</c>.</summary>
    ExecWait,

    /// <summary>The type of something that has an error already, so it gets no second one.</summary>
    Unknown,
}

internal static class CodeTypes
{
    public static bool IsNumber(CodeType type) => type is CodeType.Integer or CodeType.Cardinal or CodeType.Handle;

    public static bool IsBoolean(CodeType type) => type is CodeType.Boolean or CodeType.Bool;

    /// <summary>Whether a value of one type can go where another is asked for.</summary>
    public static bool Fits(CodeType wanted, CodeType given) =>
        wanted == given || wanted == CodeType.Unknown || given == CodeType.Unknown ||
        (IsNumber(wanted) && IsNumber(given)) || (IsBoolean(wanted) && IsBoolean(given));

    /// <summary>The type as an error names it.</summary>
    public static string Shown(CodeType type) => type switch
    {
        CodeType.None => "nothing",
        CodeType.Integer or CodeType.Cardinal or CodeType.Handle => "a whole number",
        CodeType.Boolean or CodeType.Bool => "a Boolean",
        CodeType.String => "a string",
        CodeType.SetupStep => "a TSetupStep",
        CodeType.UninstallStep => "a TUninstallStep",
        CodeType.MessageKind => "a TMsgBoxType",
        CodeType.ExecWait => "a TExecWait",
        _ => "something unknown",
    };

    /// <summary>A number as a variable of the type keeps it.</summary>
    public static long Narrow(CodeType type, long number) => type switch
    {
        CodeType.Integer => (int)number,
        CodeType.Cardinal => (uint)number,
        CodeType.Boolean or CodeType.Bool => number != 0 ? 1 : 0,
        _ => number,
    };

    /// <summary>The type of what two numbers give: the wider of theirs.</summary>
    public static CodeType Wider(CodeType left, CodeType right) =>
        left == CodeType.Handle || right == CodeType.Handle ? CodeType.Handle
        : left == CodeType.Cardinal || right == CodeType.Cardinal ? CodeType.Cardinal
        : CodeType.Integer;
}

/// <summary>A value while the code runs: a string, or a number, which a Boolean (0 and 1) and a step are too.</summary>
internal readonly record struct CodeValue(long Number, string? Text)
{
    public static CodeValue Of(long number) => new(number, null);

    public static CodeValue Of(bool value) => new(value ? 1 : 0, null);

    public static CodeValue Of(string text) => new(0, text);

    public bool Truth => Number != 0;

    /// <summary>What a variable of a type holds before anything is given to it.</summary>
    public static CodeValue Start(CodeType type) => type == CodeType.String ? Of("") : Of(0);
}

/// <summary>Where a variable's value is kept.  A <c>var</c> parameter is the caller's own.</summary>
internal sealed class Cell
{
    public CodeValue Value;
}

internal enum Operator
{
    Add, Subtract, Multiply, Divide, Modulo, Concatenate,
    And, Or, Not, BitAnd, BitOr, BitNot, Negate,
    Equal, NotEqual, Less, LessOrEqual, Greater, GreaterOrEqual,
}

internal abstract class Expr(Origin at)
{
    public Origin At { get; } = at;

    /// <summary>Set when the code is checked.</summary>
    public CodeType Type { get; set; }
}

internal sealed class NumberExpr(Origin at, long value) : Expr(at)
{
    public long Value { get; } = value;
}

internal sealed class TextExpr(Origin at, string value) : Expr(at)
{
    public string Value { get; } = value;
}

/// <summary>What a name turned out to be, when the code was checked.</summary>
internal enum NameKind
{
    Unknown,
    Local,
    Global,
    Constant,
    Routine,
    Support,
}

/// <summary>A name: a variable, a constant, or a call, which needs no brackets when it takes nothing.</summary>
internal sealed class NameExpr(Origin at, string name, List<Expr> arguments, bool brackets) : Expr(at)
{
    public string Name { get; } = name;

    public List<Expr> Arguments { get; } = arguments;

    /// <summary>Written with brackets, so it can only be a call.</summary>
    public bool Brackets { get; } = brackets;

    public NameKind Kind { get; set; }

    /// <summary>A variable's place among its routine's, or among the globals.</summary>
    public int Slot { get; set; }

    public CodeValue Constant { get; set; }

    public Routine? Routine { get; set; }

    public SupportFunction? Support { get; set; }
}

internal sealed class UnaryExpr(Origin at, string symbol, Expr operand) : Expr(at)
{
    public string Symbol { get; } = symbol;

    public Expr Operand { get; } = operand;

    public Operator Operator { get; set; }
}

internal sealed class BinaryExpr(Origin at, string symbol, Expr left, Expr right) : Expr(at)
{
    public string Symbol { get; } = symbol;

    public Expr Left { get; } = left;

    public Expr Right { get; } = right;

    public Operator Operator { get; set; }
}

internal abstract class Stmt(Origin at)
{
    public Origin At { get; } = at;
}

internal sealed class AssignStmt(Origin at, NameExpr target, Expr value) : Stmt(at)
{
    public NameExpr Target { get; } = target;

    public Expr Value { get; } = value;
}

internal sealed class CallStmt(Origin at, NameExpr call) : Stmt(at)
{
    public NameExpr Call { get; } = call;
}

internal sealed class IfStmt(Origin at, Expr condition, Stmt then, Stmt? otherwise) : Stmt(at)
{
    public Expr Condition { get; } = condition;

    public Stmt Then { get; } = then;

    public Stmt? Otherwise { get; } = otherwise;
}

internal sealed class ForStmt(Origin at, NameExpr variable, Expr from, Expr to, Stmt body) : Stmt(at)
{
    public NameExpr Variable { get; } = variable;

    public Expr From { get; } = from;

    public Expr To { get; } = to;

    public Stmt Body { get; } = body;
}

internal sealed class WhileStmt(Origin at, Expr condition, Stmt body) : Stmt(at)
{
    public Expr Condition { get; } = condition;

    public Stmt Body { get; } = body;
}

internal sealed class RepeatStmt(Origin at, List<Stmt> body, Expr condition) : Stmt(at)
{
    public List<Stmt> Body { get; } = body;

    public Expr Condition { get; } = condition;
}

internal sealed class BlockStmt(Origin at, List<Stmt> body) : Stmt(at)
{
    public List<Stmt> Body { get; } = body;
}

internal sealed class BreakStmt(Origin at) : Stmt(at);

internal sealed class ExitStmt(Origin at) : Stmt(at);

/// <summary>A type as it is written, and what it is once the code is checked.</summary>
internal sealed class TypeName(Origin at, string name)
{
    public Origin At { get; } = at;

    public string Name { get; } = name;

    public CodeType Type { get; set; }
}

internal sealed class Variable(Origin at, string name, TypeName type)
{
    public Origin At { get; } = at;

    public string Name { get; } = name;

    public TypeName Type { get; } = type;

    public int Slot { get; set; }
}

internal sealed class Parameter(Origin at, string name, TypeName type, bool byReference)
{
    public Origin At { get; } = at;

    public string Name { get; } = name;

    public TypeName Type { get; } = type;

    /// <summary>A <c>var</c> parameter: the routine changes the caller's variable.</summary>
    public bool ByReference { get; } = byReference;
}

internal sealed class ConstantDeclaration(Origin at, string name, Expr value)
{
    public Origin At { get; } = at;

    public string Name { get; } = name;

    public Expr Value { get; } = value;

    public CodeValue Folded { get; set; }
}

/// <summary>A function of Windows' own that the code calls: <c>external 'Name@library.dll stdcall'</c>.</summary>
/// <param name="Name">The function's name in the library.</param>
/// <param name="Library">The library's file name, without a path.</param>
internal sealed record Import(string Name, string Library);

/// <summary>A function or a procedure.  Its variables are numbered: the result first, for a function, then the
/// parameters, then the locals.</summary>
internal sealed class Routine(Origin at, string name, bool function)
{
    public Origin At { get; } = at;

    public string Name { get; } = name;

    public bool Function { get; } = function;

    public List<Parameter> Parameters { get; } = [];

    /// <summary>Null for a procedure.</summary>
    public TypeName? Result { get; set; }

    public List<Variable> Locals { get; } = [];

    /// <summary>Null for an import.</summary>
    public BlockStmt? Body { get; set; }

    public Import? Import { get; set; }

    /// <summary>The text after <c>external</c>, until the code is checked.</summary>
    public string? External { get; set; }

    public CodeType ResultType => Result?.Type ?? CodeType.None;

    public int Slots { get; set; }
}

/// <summary>A script's <c>[Code]</c>, read and checked, ready to run (TDD 4.6).</summary>
public sealed class CodeProgram
{
    internal List<ConstantDeclaration> Constants { get; } = [];

    internal List<Variable> Globals { get; } = [];

    internal List<Routine> Routines { get; } = [];

    /// <summary>The constants, global variables and routines in the order they are written: a name can be used
    /// only below where it is declared.</summary>
    internal List<object> Order { get; } = [];

    /// <summary>How many global variables there are.</summary>
    internal int GlobalSlots { get; set; }

    internal Routine? Find(string name) => Routines.Find(routine => routine.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Whether the code has a function or procedure of this name.</summary>
    public bool Has(string name) => Find(name) is not null;
}
