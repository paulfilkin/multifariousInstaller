using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>What reading a script's <c>[Code]</c> gave: the code, ready to run, or the errors.  There is no code
/// when there is an error.</summary>
/// <param name="CustomMessageUses">Each <c>{cm:Name}</c> in a text given whole to <c>ExpandConstant</c>, for the
/// check that every language has the message (TDD 4.5).</param>
public sealed record CodeResult(CodeProgram? Program, IReadOnlyList<ScriptError> Errors, IReadOnlyList<CustomMessageUse> CustomMessageUses);

/// <summary>
/// Reads and checks a script's <c>[Code]</c> (TDD 4.6).  The compiler does it, so what is wrong with the code stops
/// the compile, each error with its line; setup and the uninstaller do it again to run the code, from the lines an
/// installer's data and an installation's record keep.
/// </summary>
public static class ScriptCode
{
    /// <summary>A script's code, with its <c>[Run]</c> entries' <c>Check</c> functions checked against it.</summary>
    public static CodeResult Read(ScriptModel script) => Read(script.Code, script.Run);

    /// <param name="code">The lines of <c>[Code]</c>, as the reader kept them.</param>
    /// <param name="run">The <c>[Run]</c> entries, or none for code that is read to run.</param>
    public static CodeResult Read(IReadOnlyList<SourceLine> code, IEnumerable<RunEntry>? run = null)
    {
        var errors = new List<ScriptError>();
        var uses = new List<CustomMessageUse>();

        // Each step is taken only when the one before found nothing wrong: a string that is never closed leaves
        // nothing to read after it, and what a name is can't be told in code that can't be read.
        var tokens = CodeLexer.Read(code, errors);
        if (errors.Count > 0) return new CodeResult(null, errors, uses);

        var program = CodeParser.Read(tokens, errors);
        if (errors.Count == 0) CodeChecker.Check(program, run ?? [], errors, uses);

        return new CodeResult(errors.Count == 0 ? program : null, errors, uses);
    }
}
