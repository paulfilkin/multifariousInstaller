using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// Reads the pieces of <c>[Code]</c> into its constants, variables, functions and procedures (TDD 4.6).  It knows
/// Pascal's shape and nothing of what a name means: that is <see cref="CodeChecker"/>'s.  A construct outside the
/// subset is an error that names it.  After an error the function or procedure it is in is given up, and reading
/// goes on with the next, so one compile gives an error for each.
/// </summary>
internal sealed class CodeParser
{
    /// <summary>Pascal's own words, which can't be names.  The editor colours them (TDD 8.5).</summary>
    internal static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "and", "array", "begin", "case", "const", "div", "do", "downto", "else", "end", "except", "finally", "for",
        "function", "goto", "if", "in", "label", "mod", "nil", "not", "of", "or", "procedure", "program", "record",
        "repeat", "set", "shl", "shr", "then", "to", "try", "type", "until", "var", "while", "with", "xor",
    };

    /// <summary>What can start a statement in Pascal and is not in the subset.</summary>
    private static readonly string[] OtherStatements = ["case", "try", "with", "goto", "raise", "inherited", "label"];

    /// <summary>A function or procedure that can't be read.</summary>
    private sealed class Stop : Exception;

    private readonly List<Token> tokens;
    private readonly List<ScriptError> errors;
    private int index;

    private CodeParser(List<Token> tokens, List<ScriptError> errors)
    {
        this.tokens = tokens;
        this.errors = errors;
    }

    public static CodeProgram Read(List<Token> tokens, List<ScriptError> errors)
    {
        var parser = new CodeParser(tokens, errors);
        var program = new CodeProgram();

        while (parser.Now.Kind != TokenKind.End)
        {
            var start = parser.index;
            try
            {
                parser.Declaration(program);
            }
            catch (Stop)
            {
                // On to the next function or procedure: neither can be inside another, so the word starts one.
                if (parser.index == start) parser.index++;
                while (parser.Now.Kind != TokenKind.End && !parser.Now.Is("function") && !parser.Now.Is("procedure")) parser.index++;
            }
        }

        return program;
    }

    private Token Now => tokens[index];

    private Token Ahead => tokens[Math.Min(index + 1, tokens.Count - 1)];

    private Token Take() => tokens[index < tokens.Count - 1 ? index++ : index];

    private bool IsName => Now.Kind == TokenKind.Name && !Reserved.Contains(Now.Text);

    private bool Accept(string symbol)
    {
        if (!Now.IsSymbol(symbol)) return false;

        index++;
        return true;
    }

    private Stop Expected(string what)
    {
        errors.Add(ScriptErrors.CodeSyntax(Now.At, what, Now.Shown));
        return new Stop();
    }

    private Stop NotSupported(string what)
    {
        errors.Add(ScriptErrors.CodeNotSupported(Now.At, what));
        return new Stop();
    }

    private void Expect(string symbol)
    {
        if (!Accept(symbol)) throw Expected($"'{symbol}'");
    }

    private void ExpectWord(string word)
    {
        if (!Now.Is(word)) throw Expected($"'{word}'");
        index++;
    }

    private Token ExpectName(string what)
    {
        if (!IsName) throw Expected(what);
        return Take();
    }

    private void Declaration(CodeProgram program)
    {
        if (Now.Is("const"))
        {
            Constants(program);
        }
        else if (Now.Is("var"))
        {
            var before = program.Globals.Count;
            Variables(program.Globals);
            program.Order.AddRange(program.Globals.Skip(before));
        }
        else if (Now.Is("function") || Now.Is("procedure"))
        {
            var routine = Routine();
            program.Routines.Add(routine);
            program.Order.Add(routine);
        }
        else if (Now.Is("type")) throw NotSupported("A type declaration");
        else if (Now.Is("begin")) throw NotSupported("Code outside a function or procedure");
        else throw Expected("'function', 'procedure', 'var' or 'const'");
    }

    private void Constants(CodeProgram program)
    {
        index++;
        if (!IsName) throw Expected("a constant's name");

        while (IsName)
        {
            var name = Take();
            if (Now.IsSymbol(":")) throw NotSupported("A constant with a type");
            Expect("=");
            var constant = new ConstantDeclaration(name.At, name.Text, Expression());
            Expect(";");
            program.Constants.Add(constant);
            program.Order.Add(constant);
        }
    }

    private void Variables(List<Variable> variables)
    {
        index++;
        if (!IsName) throw Expected("a variable's name");

        while (IsName)
        {
            var names = new List<Token> { Take() };
            while (Accept(",")) names.Add(ExpectName("a variable's name"));
            Expect(":");
            var type = Type();
            Expect(";");
            variables.AddRange(names.Select(name => new Variable(name.At, name.Text, type)));
        }
    }

    private TypeName Type()
    {
        if (Now.Kind == TokenKind.Name && Reserved.Contains(Now.Text)) throw NotSupported($"The type '{Now.Text.ToLowerInvariant()}'");

        var name = ExpectName("a type");
        if (Now.IsSymbol("[")) throw NotSupported("A string with a length");
        return new TypeName(name.At, name.Text);
    }

    private Routine Routine()
    {
        var function = Take().Is("function");
        var name = ExpectName(function ? "a function's name" : "a procedure's name");
        var routine = new Routine(name.At, name.Text, function);

        if (Accept("("))
        {
            if (!Now.IsSymbol(")"))
            {
                do
                {
                    Parameters(routine);
                }
                while (Accept(";"));
            }

            Expect(")");
        }

        if (function)
        {
            Expect(":");
            routine.Result = Type();
        }

        Expect(";");

        if (Now.Is("external"))
        {
            index++;
            if (Now.Kind != TokenKind.Text) throw Expected("the import's name and library, in quotes");
            routine.External = Take().Text;
            Expect(";");
            return routine;
        }

        if (Now.Is("forward")) throw NotSupported("A forward declaration");

        while (!Now.Is("begin"))
        {
            if (Now.Is("var")) Variables(routine.Locals);
            else if (Now.Is("const")) throw NotSupported("A constant inside a function or procedure");
            else if (Now.Is("function") || Now.Is("procedure"))
            {
                // Refused, and read all the same: the one it is in is then read to its end, and has the one error.
                errors.Add(ScriptErrors.CodeNotSupported(Now.At, "A function or procedure inside another"));
                Routine();
            }
            else if (Now.Is("type") || Now.Is("label")) throw NotSupported($"'{Now.Text.ToLowerInvariant()}' inside a function or procedure");
            else throw Expected("'begin'");
        }

        routine.Body = Block();
        Expect(";");
        return routine;
    }

    private void Parameters(Routine routine)
    {
        var byReference = false;
        if (Now.Is("var"))
        {
            byReference = true;
            index++;
        }
        else if (Now.Is("const"))
        {
            index++;
        }
        else if (Now.Is("out") && Ahead.Kind == TokenKind.Name)
        {
            throw NotSupported("An 'out' parameter");
        }

        var names = new List<Token> { ExpectName("a parameter's name") };
        while (Accept(",")) names.Add(ExpectName("a parameter's name"));
        Expect(":");
        var type = Type();
        routine.Parameters.AddRange(names.Select(name => new Parameter(name.At, name.Text, type, byReference)));
    }

    private BlockStmt Block()
    {
        var at = Now.At;
        ExpectWord("begin");
        var body = Statements();
        ExpectWord("end");
        return new BlockStmt(at, body);
    }

    /// <summary>Statements with semicolons between them, up to <c>end</c> or <c>until</c>.</summary>
    private List<Stmt> Statements()
    {
        var statements = new List<Stmt>();
        while (true)
        {
            if (Statement() is { } statement) statements.Add(statement);
            if (Accept(";")) continue;
            if (Now.Is("end") || Now.Is("until")) return statements;

            throw Expected("';'");
        }
    }

    /// <summary>A statement, or null for an empty one.</summary>
    private Stmt? Statement()
    {
        var at = Now.At;
        if (Now.IsSymbol(";") || Now.Is("end") || Now.Is("until") || Now.Is("else")) return null;
        if (Now.Is("begin")) return Block();

        if (Now.Is("if"))
        {
            index++;
            var condition = Expression();
            ExpectWord("then");
            var then = Statement() ?? new BlockStmt(at, []);
            Stmt? otherwise = null;
            if (Now.Is("else"))
            {
                index++;
                otherwise = Statement() ?? new BlockStmt(at, []);
            }

            return new IfStmt(at, condition, then, otherwise);
        }

        if (Now.Is("for"))
        {
            index++;
            var name = ExpectName("the loop's variable");
            Expect(":=");
            var from = Expression();
            if (Now.Is("downto")) throw NotSupported("A loop that counts down ('downto')");
            ExpectWord("to");
            var to = Expression();
            ExpectWord("do");
            return new ForStmt(at, new NameExpr(name.At, name.Text, [], brackets: false), from, to, Statement() ?? new BlockStmt(at, []));
        }

        if (Now.Is("while"))
        {
            index++;
            var condition = Expression();
            ExpectWord("do");
            return new WhileStmt(at, condition, Statement() ?? new BlockStmt(at, []));
        }

        if (Now.Is("repeat"))
        {
            index++;
            var body = Statements();
            ExpectWord("until");
            return new RepeatStmt(at, body, Expression());
        }

        if (OtherStatements.FirstOrDefault(Now.Is) is { } other) throw NotSupported($"'{other}'");
        if (!IsName) throw Expected("a statement");

        // Break and Exit are names in Pascal, not words of its own, and take nothing.
        if (!Ahead.IsSymbol(":=") && !Ahead.IsSymbol("("))
        {
            if (Now.Is("break"))
            {
                index++;
                return new BreakStmt(at);
            }

            if (Now.Is("exit"))
            {
                index++;
                return new ExitStmt(at);
            }
        }

        var target = Name();
        if (!Accept(":=")) return new CallStmt(at, target);

        return new AssignStmt(at, target, Expression());
    }

    /// <summary>A name with the arguments it is given, if any.</summary>
    private NameExpr Name()
    {
        var name = Take();
        var arguments = new List<Expr>();
        var brackets = Accept("(");
        if (brackets)
        {
            if (!Now.IsSymbol(")"))
            {
                do
                {
                    arguments.Add(Expression());
                }
                while (Accept(","));
            }

            Expect(")");
        }

        if (Now.IsSymbol("[")) throw NotSupported("A character or an item picked out with [ ]");
        if (Now.IsSymbol(".")) throw NotSupported("A field or a method ('.')");
        if (Now.IsSymbol("^")) throw NotSupported("A pointer ('^')");
        return new NameExpr(name.At, name.Text, arguments, brackets);
    }

    // Expressions, by Pascal's four levels: comparisons bind least, then + - or, then * div mod and, then not.

    private Expr Expression()
    {
        var left = Simple();
        while (Now.Kind == TokenKind.Symbol && Now.Text is "=" or "<>" or "<" or ">" or "<=" or ">=")
        {
            var symbol = Take();
            left = new BinaryExpr(symbol.At, symbol.Text, left, Simple());
        }

        if (Now.Is("in") || Now.Is("is") || Now.Is("as")) throw NotSupported($"'{Now.Text.ToLowerInvariant()}'");
        return left;
    }

    private Expr Simple()
    {
        Expr left;
        if (Now.IsSymbol("-") || Now.IsSymbol("+"))
        {
            var sign = Take();
            left = new UnaryExpr(sign.At, sign.Text, Term());
        }
        else
        {
            left = Term();
        }

        while (true)
        {
            if (Now.Is("xor")) throw NotSupported("'xor'");
            if (!Now.IsSymbol("+") && !Now.IsSymbol("-") && !Now.Is("or")) return left;

            var symbol = Take();
            left = new BinaryExpr(symbol.At, symbol.Text.ToLowerInvariant(), left, Term());
        }
    }

    private Expr Term()
    {
        var left = Factor();
        while (true)
        {
            if (Now.Is("shl") || Now.Is("shr")) throw NotSupported($"'{Now.Text.ToLowerInvariant()}'");
            if (Now.IsSymbol("/")) throw NotSupported("Division with '/', which gives a number with a fraction");
            if (!Now.IsSymbol("*") && !Now.Is("div") && !Now.Is("mod") && !Now.Is("and")) return left;

            var symbol = Take();
            left = new BinaryExpr(symbol.At, symbol.Text.ToLowerInvariant(), left, Factor());
        }
    }

    private Expr Factor()
    {
        var token = Now;
        switch (token.Kind)
        {
            case TokenKind.Number:
                index++;
                return new NumberExpr(token.At, token.Number);

            case TokenKind.Text:
                index++;
                return new TextExpr(token.At, token.Text);

            case TokenKind.Symbol when token.Text == "(":
                index++;
                var inner = Expression();
                Expect(")");
                return inner;

            case TokenKind.Symbol when token.Text is "-" or "+":
                index++;
                return new UnaryExpr(token.At, token.Text, Factor());

            case TokenKind.Symbol when token.Text == "[":
                throw NotSupported("A set ('[ ]')");

            case TokenKind.Symbol when token.Text == "@":
                throw NotSupported("The address of something ('@')");

            case TokenKind.Name when token.Is("not"):
                index++;
                return new UnaryExpr(token.At, "not", Factor());

            case TokenKind.Name when token.Is("nil"):
                throw NotSupported("'nil'");

            case TokenKind.Name when !Reserved.Contains(token.Text):
                return Name();

            default:
                throw Expected("a value");
        }
    }
}
