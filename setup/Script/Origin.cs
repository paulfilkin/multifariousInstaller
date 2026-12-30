namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// Where something in a script was written: the file, which is the script or a file it includes, and the line in that
/// file, counted from 1.  Line 0 is the file as a whole.
/// </summary>
public readonly record struct Origin(string File, int Line);

/// <summary>A line of a script after the preprocessor (TDD 4.1), with where it was written.</summary>
public readonly record struct SourceLine(Origin Origin, string Text);
