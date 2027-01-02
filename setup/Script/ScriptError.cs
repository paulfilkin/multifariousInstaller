namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// Something in a script that can't be read or isn't supported.  <see cref="Id"/> stays the same when the text changes,
/// so a caller can tell one kind from another.  The texts are in <see cref="ScriptErrors"/>.  A compile's warnings are
/// of this type too, in a list of their own (<c>CompileResult.Warnings</c>).
/// </summary>
public sealed record ScriptError(string Id, Origin Origin, string Message)
{
    /// <summary>The line a command-line compiler writes (TDD 7.3): <c>file(line): message</c>.</summary>
    public override string ToString() =>
        Origin.Line > 0 ? $"{Origin.File}({Origin.Line}): {Message}" : $"{Origin.File}: {Message}";
}

/// <summary>What reading a script gave: the model, or the errors.  There is no model when there is an error.</summary>
public sealed record ScriptResult(ScriptModel? Script, IReadOnlyList<ScriptError> Errors)
{
    public bool Succeeded => Script is not null;
}
