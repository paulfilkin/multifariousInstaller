using System.Text;

namespace MultifariousInstaller.Setup.Script;

/// <summary>One <c>Name: value</c> of an entry, the value without its quotes.</summary>
internal readonly record struct Parameter(string Name, string Value);

/// <summary>
/// An entry's line in a section such as <c>[Files]</c> (TDD 4.2): parameters written <c>Name: value</c> with
/// semicolons between them.  A value in double quotes can hold semicolons and spaces at its ends, and a double quote
/// written twice.  A value without quotes ends at the next semicolon and loses the spaces round it.
/// </summary>
internal static class ParameterLine
{
    /// <summary>The line's parameters, or null with an error added when the line can't be read.</summary>
    public static List<Parameter>? Parse(string line, Origin at, List<ScriptError> errors)
    {
        var parameters = new List<Parameter>();
        var i = 0;

        while (true)
        {
            while (i < line.Length && (char.IsWhiteSpace(line[i]) || line[i] == ';')) i++;
            if (i >= line.Length) return parameters;

            var nameStart = i;
            while (i < line.Length && line[i] != ':' && line[i] != ';') i++;
            var name = line[nameStart..i].Trim();
            if (i >= line.Length || line[i] != ':' || !Preprocessor.IsName(name))
            {
                errors.Add(ScriptErrors.ParameterSyntax(at, name));
                return null;
            }

            i++;
            while (i < line.Length && char.IsWhiteSpace(line[i])) i++;

            string value;
            if (i < line.Length && line[i] == '"')
            {
                i++;
                var text = new StringBuilder();
                var closed = false;
                while (i < line.Length)
                {
                    if (line[i] != '"')
                    {
                        text.Append(line[i++]);
                    }
                    else if (i + 1 < line.Length && line[i + 1] == '"')
                    {
                        text.Append('"');
                        i += 2;
                    }
                    else
                    {
                        closed = true;
                        i++;
                        break;
                    }
                }

                if (!closed)
                {
                    errors.Add(ScriptErrors.QuoteNotClosed(at, name));
                    return null;
                }

                while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                if (i < line.Length && line[i] != ';')
                {
                    errors.Add(ScriptErrors.TextAfterQuote(at, name));
                    return null;
                }

                value = text.ToString();
            }
            else
            {
                var valueStart = i;
                while (i < line.Length && line[i] != ';') i++;
                value = line[valueStart..i].Trim();
            }

            if (parameters.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            {
                errors.Add(ScriptErrors.DuplicateParameter(at, name));
                return null;
            }

            parameters.Add(new Parameter(name, value));
        }
    }
}
