namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// The value of a <c>Tasks</c> or <c>Check</c> parameter (TDD 4.2): task names, or the names of functions in
/// <c>[Code]</c>, with <c>not</c>, <c>and</c>, <c>or</c> and brackets.  <c>not</c> binds tightest, then <c>and</c>,
/// then <c>or</c>.
/// </summary>
public abstract record Condition
{
    /// <summary>Whether the entry applies, given whether each task is selected, or what each function returns.</summary>
    public abstract bool Evaluate(Func<string, bool> value);

    /// <summary>Every name in the condition, in the order written.</summary>
    public abstract IEnumerable<string> Names();

    /// <summary>The condition, or null with an error added when the text can't be read.  Text that is empty is no
    /// condition and no error.</summary>
    /// <param name="check">True for <c>Check</c>, whose names are functions; false for <c>Tasks</c>.</param>
    internal static Condition? Parse(string text, bool check, Origin at, List<ScriptError> errors)
    {
        var tokens = Tokens(text);
        if (tokens.Count == 0) return null;

        var parser = new Parser(tokens, check);
        var condition = parser.Or();
        if (condition is not null && parser.AtEnd) return condition;

        errors.Add(parser.Arguments is not null
            ? ScriptErrors.CheckArguments(at, parser.Arguments)
            : ScriptErrors.ConditionSyntax(at, check ? "Check" : "Tasks", text));
        return null;
    }

    /// <summary>Brackets, and the runs of other characters between them and the spaces.</summary>
    private static List<string> Tokens(string text)
    {
        var tokens = new List<string>();
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c is '(' or ')')
            {
                tokens.Add(c.ToString());
                i++;
            }
            else
            {
                var start = i;
                while (i < text.Length && !char.IsWhiteSpace(text[i]) && text[i] is not ('(' or ')')) i++;
                tokens.Add(text[start..i]);
            }
        }

        return tokens;
    }

    private sealed class Parser(List<string> tokens, bool check)
    {
        private int position;

        public bool AtEnd => position >= tokens.Count;

        /// <summary>The function a <c>Check</c> calls with arguments, when that is why the text can't be read.</summary>
        public string? Arguments { get; private set; }

        private string? Next => position < tokens.Count ? tokens[position] : null;

        private bool Take(string word)
        {
            if (Next is null || !Next.Equals(word, StringComparison.OrdinalIgnoreCase)) return false;
            position++;
            return true;
        }

        public Condition? Or()
        {
            var left = And();
            while (left is not null && Take("or"))
            {
                var right = And();
                left = right is null ? null : new ConditionOr(left, right);
            }

            return left;
        }

        private Condition? And()
        {
            var left = Not();
            while (left is not null && Take("and"))
            {
                var right = Not();
                left = right is null ? null : new ConditionAnd(left, right);
            }

            return left;
        }

        private Condition? Not()
        {
            if (Take("not"))
            {
                var operand = Not();
                return operand is null ? null : new ConditionNot(operand);
            }

            if (Take("("))
            {
                var inner = Or();
                return inner is not null && Take(")") ? inner : null;
            }

            var name = Next;
            if (name is null || !IsName(name)) return null;
            position++;

            if (check && Next == "(")
            {
                Arguments = name;
                return null;
            }

            return new ConditionName(name);
        }

        /// <summary>A function's name for <c>Check</c>.  A task's name can also hold the slashes of a task under
        /// another.</summary>
        private bool IsName(string word)
        {
            if (word.Equals("and", StringComparison.OrdinalIgnoreCase) || word.Equals("or", StringComparison.OrdinalIgnoreCase) ||
                word.Equals("not", StringComparison.OrdinalIgnoreCase)) return false;
            return check
                ? Preprocessor.IsName(word)
                : word.All(c => char.IsLetterOrDigit(c) || c is '_' or '\\' or '/');
        }
    }
}

/// <summary>A task, or a function in <c>[Code]</c>.</summary>
public sealed record ConditionName(string Name) : Condition
{
    public override bool Evaluate(Func<string, bool> value) => value(Name);

    public override IEnumerable<string> Names() => [Name];
}

public sealed record ConditionNot(Condition Operand) : Condition
{
    public override bool Evaluate(Func<string, bool> value) => !Operand.Evaluate(value);

    public override IEnumerable<string> Names() => Operand.Names();
}

public sealed record ConditionAnd(Condition Left, Condition Right) : Condition
{
    public override bool Evaluate(Func<string, bool> value) => Left.Evaluate(value) && Right.Evaluate(value);

    public override IEnumerable<string> Names() => Left.Names().Concat(Right.Names());
}

public sealed record ConditionOr(Condition Left, Condition Right) : Condition
{
    public override bool Evaluate(Func<string, bool> value) => Left.Evaluate(value) || Right.Evaluate(value);

    public override IEnumerable<string> Names() => Left.Names().Concat(Right.Names());
}
