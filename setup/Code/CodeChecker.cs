using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// Checks <c>[Code]</c> once it is read (TDD 4.6), so what is wrong with it stops the compile and not an
/// installation: a name that isn't known, the wrong number of arguments, a value of the wrong type, an event that
/// isn't declared as setup calls it, an import that can't be called, and a constant in a text that is given whole to
/// <c>ExpandConstant</c>.  As it goes it works out what each name is, where each variable is kept and what each
/// operator does, which is what <see cref="CodeRunner"/> runs from.  A name is known only below its declaration, as
/// in Pascal.
/// </summary>
internal sealed class CodeChecker
{
    /// <summary>The most an import can take.  The scripts' imports take three at most.</summary>
    public const int MostImportParameters = 8;

    private sealed record Local(int Slot, CodeType Type);

    private readonly List<ScriptError> errors;
    private readonly List<CustomMessageUse> uses;

    /// <summary>What is declared so far: a <see cref="ConstantDeclaration"/>, a <see cref="Variable"/> or a
    /// <see cref="Routine"/>, by its name.</summary>
    private readonly Dictionary<string, object> declared = new(StringComparer.OrdinalIgnoreCase);

    private Dictionary<string, Local>? locals;
    private int loops;

    private CodeChecker(List<ScriptError> errors, List<CustomMessageUse> uses)
    {
        this.errors = errors;
        this.uses = uses;
    }

    /// <param name="run">The <c>[Run]</c> entries, whose <c>Check</c> parameters name functions of the code.</param>
    /// <param name="uses">Takes each <c>{cm:Name}</c> in a text given whole to <c>ExpandConstant</c>.</param>
    public static void Check(CodeProgram program, IEnumerable<RunEntry> run, List<ScriptError> errors, List<CustomMessageUse> uses)
    {
        var checker = new CodeChecker(errors, uses);
        foreach (var each in program.Order)
        {
            switch (each)
            {
                case ConstantDeclaration constant:
                    checker.Constant(constant);
                    break;

                case Variable variable:
                    checker.Resolve(variable.Type);
                    variable.Slot = program.GlobalSlots++;
                    checker.Declare(variable.Name, variable.At, variable);
                    break;

                case Routine routine:
                    checker.Routine(routine);
                    break;
            }
        }

        foreach (var entry in run)
        {
            if (entry.Check is null) continue;

            foreach (var name in entry.Check.Names().Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var function = checker.declared.GetValueOrDefault(name) is Routine { Function: true, Parameters.Count: 0 } routine &&
                               CodeTypes.IsBoolean(routine.ResultType);
                if (!function) errors.Add(ScriptErrors.CheckNotAFunction(entry.Origin, name));
            }
        }
    }

    private void Declare(string name, Origin at, object what)
    {
        if (declared.ContainsKey(name) || IsSupport(name)) errors.Add(ScriptErrors.CodeDuplicateName(at, name));
        else declared[name] = what;
    }

    private static bool IsSupport(string name) =>
        CodeSupport.Functions.ContainsKey(name) || CodeSupport.Constants.ContainsKey(name) || CodeSupport.Types.ContainsKey(name);

    private void Resolve(TypeName type)
    {
        if (type.Type != CodeType.None) return;

        if (CodeSupport.Types.TryGetValue(type.Name, out var known))
        {
            type.Type = known;
            return;
        }

        errors.Add(ScriptErrors.CodeUnknownName(type.At, type.Name));
        type.Type = CodeType.Unknown;
    }

    private void Constant(ConstantDeclaration constant)
    {
        var type = Check(constant.Value);

        if (type != CodeType.Unknown)
        {
            if (Fold(constant.Value) is { } value) constant.Folded = value;
            else errors.Add(ScriptErrors.CodeNotConstant(constant.At, constant.Name));
        }

        Declare(constant.Name, constant.At, constant);
    }

    /// <summary>The value of an expression made of numbers, strings and constants alone; null for any other.</summary>
    private CodeValue? Fold(Expr expr)
    {
        try
        {
            switch (expr)
            {
                case NumberExpr number:
                    return CodeValue.Of(number.Value);

                case TextExpr text:
                    return CodeValue.Of(text.Value);

                case NameExpr { Kind: NameKind.Constant } name:
                    return name.Constant;

                case UnaryExpr unary:
                    return Fold(unary.Operand) is { } operand ? CodeOperators.Apply(unary.Operator, unary.Type, operand) : null;

                case BinaryExpr binary:
                    return Fold(binary.Left) is { } left && Fold(binary.Right) is { } right
                        ? CodeOperators.Apply(binary.Operator, binary.Type, left, right)
                        : null;

                default:
                    return null;
            }
        }
        catch (DivideByZeroException)
        {
            errors.Add(ScriptErrors.CodeDivisionByZero(expr.At));
            return CodeValue.Of(0);
        }
    }

    // Functions and procedures

    private void Routine(Routine routine)
    {
        foreach (var parameter in routine.Parameters) Resolve(parameter.Type);
        if (routine.Result is not null) Resolve(routine.Result);
        foreach (var local in routine.Locals) Resolve(local.Type);

        Event(routine);
        if (routine.External is not null) Import(routine, routine.External);

        // Declared before its body is checked, so it can call itself.
        Declare(routine.Name, routine.At, routine);

        locals = new Dictionary<string, Local>(StringComparer.OrdinalIgnoreCase);
        var slot = 0;
        if (routine.Function) locals["Result"] = new Local(slot++, routine.ResultType);

        foreach (var parameter in routine.Parameters)
        {
            if (!locals.TryAdd(parameter.Name, new Local(slot++, parameter.Type.Type))) errors.Add(ScriptErrors.CodeDuplicateName(parameter.At, parameter.Name));
        }

        foreach (var local in routine.Locals)
        {
            local.Slot = slot;
            if (!locals.TryAdd(local.Name, new Local(slot++, local.Type.Type))) errors.Add(ScriptErrors.CodeDuplicateName(local.At, local.Name));
        }

        routine.Slots = slot;
        loops = 0;
        if (routine.Body is not null) Statement(routine.Body);
        locals = null;
    }

    /// <summary>An event must be declared as setup calls it, and an event nothing calls is an error.</summary>
    private void Event(Routine routine)
    {
        if (CodeSupport.OtherEvents.Contains(routine.Name))
        {
            errors.Add(ScriptErrors.CodeEventNotSupported(routine.At, routine.Name));
            return;
        }

        if (!CodeSupport.Events.TryGetValue(routine.Name, out var known)) return;

        var parameters = known.Parameter is { } wanted
            ? routine.Parameters is [{ ByReference: false } only] &&
              (only.Type.Type == wanted || only.Type.Type == CodeType.Unknown || (CodeTypes.IsNumber(wanted) && CodeTypes.IsNumber(only.Type.Type)))
            : routine.Parameters.Count == 0;
        var result = known.Result == CodeType.None
            ? !routine.Function
            : routine.Function && (routine.ResultType == CodeType.Boolean || routine.ResultType == CodeType.Unknown);

        if (!parameters || !result || routine.External is not null)
            errors.Add(ScriptErrors.CodeEventDeclaration(routine.At, known.Name, known.Declaration));
    }

    /// <summary>
    /// <c>external 'Name@library.dll stdcall'</c>.  The library is one of Windows' own, named without a path, and is
    /// loaded from Windows' system folder alone.  A file of the installer's (<c>files:</c>), the options Inno
    /// Setup's help has (<c>delayload</c> and the others) and the other calling conventions are not supported.
    /// </summary>
    private void Import(Routine routine, string text)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var at = words.Length > 0 ? words[0].IndexOf('@') : -1;
        var convention = words.Length < 2 || (words.Length == 2 && words[1].Equals("stdcall", StringComparison.OrdinalIgnoreCase));
        if (at <= 0 || !convention)
        {
            errors.Add(ScriptErrors.CodeImport(routine.At, text));
            return;
        }

        var name = words[0][..at];
        var library = words[0][(at + 1)..];
        if (library.Length == 0 || library.IndexOfAny(['\\', '/', ':', '*', '?', '"', '<', '>', '|', '{', '}']) >= 0 || library is "." or "..")
        {
            errors.Add(ScriptErrors.CodeImport(routine.At, text));
            return;
        }

        routine.Import = new Import(name, library);

        if (routine.Parameters.Count > MostImportParameters)
            errors.Add(ScriptErrors.CodeImportType(routine.At, routine.Name, $"more than {MostImportParameters} parameters"));

        foreach (var parameter in routine.Parameters)
        {
            var type = parameter.Type.Type;
            if (parameter.ByReference) errors.Add(ScriptErrors.CodeImportType(parameter.At, routine.Name, $"the 'var' parameter '{parameter.Name}'"));
            else if (!CodeTypes.IsNumber(type) && !CodeTypes.IsBoolean(type) && type is not (CodeType.String or CodeType.Unknown))
                errors.Add(ScriptErrors.CodeImportType(parameter.At, routine.Name, $"the parameter '{parameter.Name}', of the type {parameter.Type.Name}"));
        }

        var result = routine.ResultType;
        if (result == CodeType.String) errors.Add(ScriptErrors.CodeImportType(routine.At, routine.Name, "a string for its result"));
        else if (result is not (CodeType.None or CodeType.Unknown) && !CodeTypes.IsNumber(result) && !CodeTypes.IsBoolean(result))
            errors.Add(ScriptErrors.CodeImportType(routine.At, routine.Name, $"a result of the type {routine.Result!.Name}"));
    }

    // Statements

    private void Statement(Stmt statement)
    {
        switch (statement)
        {
            case BlockStmt block:
                foreach (var each in block.Body) Statement(each);
                break;

            case AssignStmt assign:
                var target = Name(assign.Target);
                var given = Check(assign.Value);
                if (assign.Target.Kind is not (NameKind.Local or NameKind.Global or NameKind.Unknown))
                    errors.Add(ScriptErrors.CodeNotAVariable(assign.At, "':='"));
                else
                    Needs(assign.Value, target, given, $"What '{assign.Target.Name}' is given");
                break;

            case CallStmt call:
                Name(call.Call);
                if (call.Call.Kind is NameKind.Local or NameKind.Global or NameKind.Constant && !call.Call.Brackets)
                    errors.Add(ScriptErrors.CodeWrongType(call.At, $"'{call.Call.Name}'", "a statement", call.Call.Kind == NameKind.Constant ? "a constant" : "a variable"));
                break;

            case IfStmt branch:
                Condition(branch.Condition, "if");
                Statement(branch.Then);
                if (branch.Otherwise is not null) Statement(branch.Otherwise);
                break;

            case WhileStmt loop:
                Condition(loop.Condition, "while");
                Loop(loop.Body);
                break;

            case RepeatStmt loop:
                loops++;
                foreach (var each in loop.Body) Statement(each);
                loops--;
                Condition(loop.Condition, "until");
                break;

            case ForStmt loop:
                var counter = Name(loop.Variable);
                if (loop.Variable.Kind is not (NameKind.Local or NameKind.Global or NameKind.Unknown))
                    errors.Add(ScriptErrors.CodeNotAVariable(loop.At, "'for'"));
                else if (counter != CodeType.Unknown && !CodeTypes.IsNumber(counter))
                    errors.Add(ScriptErrors.CodeWrongType(loop.Variable.At, $"The loop's variable '{loop.Variable.Name}'", "a whole number", CodeTypes.Shown(counter)));

                Needs(loop.From, CodeType.Integer, Check(loop.From), "What the loop starts from");
                Needs(loop.To, CodeType.Integer, Check(loop.To), "What the loop goes to");
                Loop(loop.Body);
                break;

            case BreakStmt:
                if (loops == 0) errors.Add(ScriptErrors.CodeBreakOutsideLoop(statement.At));
                break;
        }
    }

    private void Loop(Stmt body)
    {
        loops++;
        Statement(body);
        loops--;
    }

    private void Condition(Expr condition, string word) =>
        Needs(condition, CodeType.Boolean, Check(condition), $"The condition of '{word}'");

    /// <summary>Adds an error when a value's type is not the one needed.</summary>
    private void Needs(Expr value, CodeType wanted, CodeType given, string what)
    {
        if (!CodeTypes.Fits(wanted, given)) errors.Add(ScriptErrors.CodeWrongType(value.At, what, CodeTypes.Shown(wanted), CodeTypes.Shown(given)));
    }

    // Expressions

    private CodeType Check(Expr expr)
    {
        expr.Type = expr switch
        {
            NumberExpr number => number.Value > int.MaxValue ? CodeType.Cardinal : CodeType.Integer,
            TextExpr => CodeType.String,
            NameExpr name => Value(name),
            UnaryExpr unary => Unary(unary),
            BinaryExpr binary => Binary(binary),
            _ => CodeType.Unknown,
        };
        return expr.Type;
    }

    /// <summary>A name where a value is needed.</summary>
    private CodeType Value(NameExpr name)
    {
        var type = Name(name);
        if (type != CodeType.None) return type;

        errors.Add(ScriptErrors.CodeWrongType(name.At, $"'{name.Name}'", "a value", "a procedure, which gives nothing"));
        return CodeType.Unknown;
    }

    /// <summary>Works out what a name is, checks what it is given, and gives its type: <see cref="CodeType.None"/>
    /// for a procedure.</summary>
    private CodeType Name(NameExpr name)
    {
        name.Type = Find(name);
        if (name.Kind is NameKind.Local or NameKind.Global or NameKind.Constant && name.Brackets)
        {
            errors.Add(ScriptErrors.CodeNotCallable(name.At, name.Name));
            foreach (var argument in name.Arguments) Check(argument);
        }

        return name.Type;
    }

    private CodeType Find(NameExpr name)
    {
        if (locals is not null && locals.TryGetValue(name.Name, out var local))
        {
            name.Kind = NameKind.Local;
            name.Slot = local.Slot;
            return local.Type;
        }

        if (declared.TryGetValue(name.Name, out var found))
        {
            switch (found)
            {
                case ConstantDeclaration constant:
                    name.Kind = NameKind.Constant;
                    name.Constant = constant.Folded;
                    return constant.Value.Type;

                case Variable variable:
                    name.Kind = NameKind.Global;
                    name.Slot = variable.Slot;
                    return variable.Type.Type;

                case Routine routine:
                    name.Kind = NameKind.Routine;
                    name.Routine = routine;
                    Arguments(name, routine.Parameters.Select(parameter => (parameter.Type.Type, parameter.ByReference)).ToList());
                    return routine.ResultType;
            }
        }

        if (CodeSupport.Constants.TryGetValue(name.Name, out var value))
        {
            name.Kind = NameKind.Constant;
            name.Constant = CodeValue.Of(value.Value);
            return value.Type;
        }

        if (CodeSupport.Functions.TryGetValue(name.Name, out var support))
        {
            name.Kind = NameKind.Support;
            name.Support = support;
            Arguments(name, [.. support.Parameters.Select(parameter => (parameter.Type, parameter.ByReference))]);

            // A text given whole can be checked now: its constants, and that every language has its {cm:} messages.
            if (support.Id == SupportId.ExpandConstant && name.Arguments is [TextExpr text]) Constants.Check(text.Value, text.At, errors, uses);
            return support.Result;
        }

        errors.Add(ScriptErrors.CodeUnknownName(name.At, name.Name));
        foreach (var argument in name.Arguments) Check(argument);
        name.Kind = NameKind.Unknown;
        return CodeType.Unknown;
    }

    private void Arguments(NameExpr call, List<(CodeType Type, bool ByReference)> parameters)
    {
        if (call.Arguments.Count != parameters.Count)
        {
            errors.Add(ScriptErrors.CodeArgumentCount(call.At, call.Name, parameters.Count, call.Arguments.Count));
            foreach (var argument in call.Arguments) Check(argument);
            return;
        }

        for (var i = 0; i < parameters.Count; i++)
        {
            var argument = call.Arguments[i];
            var given = Check(argument);
            var what = $"Argument {i + 1} of '{call.Name}'";

            if (parameters[i].ByReference && argument is not NameExpr { Kind: NameKind.Local or NameKind.Global or NameKind.Unknown, Brackets: false })
                errors.Add(ScriptErrors.CodeNotAVariable(argument.At, what + ", a 'var' parameter,"));
            else
                Needs(argument, parameters[i].Type, given, what);
        }
    }

    private CodeType Unary(UnaryExpr unary)
    {
        var operand = Check(unary.Operand);
        if (operand == CodeType.Unknown) return CodeType.Unknown;

        if (unary.Symbol == "not")
        {
            if (CodeTypes.IsBoolean(operand))
            {
                unary.Operator = Operator.Not;
                return CodeType.Boolean;
            }

            if (CodeTypes.IsNumber(operand))
            {
                unary.Operator = Operator.BitNot;
                return operand;
            }

            errors.Add(ScriptErrors.CodeWrongType(unary.Operand.At, "What 'not' is given", "a Boolean or a whole number", CodeTypes.Shown(operand)));
            return CodeType.Unknown;
        }

        if (!CodeTypes.IsNumber(operand))
        {
            errors.Add(ScriptErrors.CodeWrongType(unary.Operand.At, $"What '{unary.Symbol}' is given", "a whole number", CodeTypes.Shown(operand)));
            return CodeType.Unknown;
        }

        unary.Operator = unary.Symbol == "-" ? Operator.Negate : Operator.Add;
        return unary.Symbol == "-" && operand == CodeType.Cardinal ? CodeType.Integer : operand;
    }

    private CodeType Binary(BinaryExpr binary)
    {
        var left = Check(binary.Left);
        var right = Check(binary.Right);
        if (left == CodeType.Unknown || right == CodeType.Unknown) return Guess(binary);

        var numbers = CodeTypes.IsNumber(left) && CodeTypes.IsNumber(right);
        var booleans = CodeTypes.IsBoolean(left) && CodeTypes.IsBoolean(right);
        var strings = left == CodeType.String && right == CodeType.String;

        switch (binary.Symbol)
        {
            case "+" when strings:
                binary.Operator = Operator.Concatenate;
                return CodeType.String;

            case "+" or "-" or "*" or "div" or "mod" when numbers:
                binary.Operator = binary.Symbol switch
                {
                    "+" => Operator.Add,
                    "-" => Operator.Subtract,
                    "*" => Operator.Multiply,
                    "div" => Operator.Divide,
                    _ => Operator.Modulo,
                };
                return CodeTypes.Wider(left, right);

            case "and" or "or" when booleans:
                binary.Operator = binary.Symbol == "and" ? Operator.And : Operator.Or;
                return CodeType.Boolean;

            case "and" or "or" when numbers:
                binary.Operator = binary.Symbol == "and" ? Operator.BitAnd : Operator.BitOr;
                return CodeTypes.Wider(left, right);

            case "=" or "<>" or "<" or "<=" or ">" or ">=" when CodeTypes.Fits(left, right) && left != CodeType.None:
                binary.Operator = binary.Symbol switch
                {
                    "=" => Operator.Equal,
                    "<>" => Operator.NotEqual,
                    "<" => Operator.Less,
                    "<=" => Operator.LessOrEqual,
                    ">" => Operator.Greater,
                    _ => Operator.GreaterOrEqual,
                };
                return CodeType.Boolean;
        }

        // The two sides don't go together.  The left decides what the right should have been, where it can.
        var wanted = binary.Symbol switch
        {
            "+" => left == CodeType.String || CodeTypes.IsNumber(left) ? left : CodeType.Unknown,
            "-" or "*" or "div" or "mod" => CodeType.Integer,
            "and" or "or" => CodeTypes.IsBoolean(left) || CodeTypes.IsNumber(left) ? left : CodeType.Unknown,
            _ => left,
        };

        if (wanted == CodeType.Unknown)
            errors.Add(ScriptErrors.CodeWrongType(binary.Left.At, $"What is on the left of '{binary.Symbol}'", binary.Symbol == "+" ? "a whole number or a string" : "a Boolean or a whole number", CodeTypes.Shown(left)));
        else if (!CodeTypes.Fits(wanted, left))
            errors.Add(ScriptErrors.CodeWrongType(binary.Left.At, $"What is on the left of '{binary.Symbol}'", CodeTypes.Shown(wanted), CodeTypes.Shown(left)));
        else
            errors.Add(ScriptErrors.CodeWrongType(binary.Right.At, $"What is on the right of '{binary.Symbol}'", CodeTypes.Shown(wanted), CodeTypes.Shown(right)));

        return Guess(binary);
    }

    /// <summary>The type an operator would give, for an expression that has an error already.</summary>
    private static CodeType Guess(BinaryExpr binary) =>
        binary.Symbol is "=" or "<>" or "<" or "<=" or ">" or ">=" ? CodeType.Boolean : CodeType.Unknown;
}
