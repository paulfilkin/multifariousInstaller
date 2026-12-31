namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// A script as read (TDD 4): what the compiler makes an installer from and the setup engine installs from.  Texts that
/// can hold constants are kept as written (<see cref="Constants.Expand"/>).  Paths are as written too: a relative one
/// is relative to <see cref="Folder"/>, also when it was written in an included file.
/// </summary>
public sealed class ScriptModel
{
    /// <summary>The script's full path.  In a model read from an installer's data it is the script's name alone, and
    /// each <see cref="Origin"/> has a path relative to the script's folder: an installer doesn't record where it was
    /// made (TDD 7.2).</summary>
    public required string File { get; init; }

    /// <summary>The folder the script is in.</summary>
    public string Folder => Path.GetDirectoryName(File) ?? "";

    /// <summary>The <c>[Setup]</c> directives by name, whatever the case (TDD 4.3).</summary>
    public required IReadOnlyDictionary<string, SetupDirective> Setup { get; init; }

    public required IReadOnlyList<LanguageEntry> Languages { get; init; }

    public required IReadOnlyList<CustomMessageEntry> CustomMessages { get; init; }

    public required IReadOnlyList<TaskEntry> Tasks { get; init; }

    public required IReadOnlyList<FileEntry> Files { get; init; }

    public required IReadOnlyList<IconEntry> Icons { get; init; }

    public required IReadOnlyList<RegistryEntry> Registry { get; init; }

    public required IReadOnlyList<RunEntry> Run { get; init; }

    public required IReadOnlyList<DeleteEntry> InstallDelete { get; init; }

    public required IReadOnlyList<DeleteEntry> UninstallDelete { get; init; }

    /// <summary>The lines of <c>[Code]</c> as written, for the interpreter (TDD 4.6), each with its file and line.</summary>
    public required IReadOnlyList<SourceLine> Code { get; init; }

    /// <summary>Each <c>{cm:Name}</c> in the directives and parameters setup expands, so every language can be
    /// checked for the message (TDD 4.5).  Those in <c>[Code]</c> are not here.</summary>
    public required IReadOnlyList<CustomMessageUse> CustomMessageUses { get; init; }

    /// <summary>A directive's value, or null when the script doesn't set it.</summary>
    public string? Directive(string name) => Setup.TryGetValue(name, out var directive) ? directive.Value : null;

    /// <summary>A <c>yes</c> or <c>no</c> directive's value, or <paramref name="whenNotSet"/>.</summary>
    public bool Flag(string name, bool whenNotSet) =>
        Setup.TryGetValue(name, out var directive) ? SetupDirectives.IsYes(directive.Value) : whenNotSet;
}

/// <summary>A line of <c>[Setup]</c>: <c>Name=Value</c>.</summary>
public sealed record SetupDirective(Origin Origin, string Name, string Value);

/// <summary>A line of <c>[Languages]</c>.  <see cref="MessagesFile"/> is as written, <c>compiler:</c> included.</summary>
public sealed record LanguageEntry(Origin Origin, string Name, string MessagesFile);

/// <summary>A line of <c>[CustomMessages]</c>.  <see cref="Language"/> is null for a text in every language.</summary>
public sealed record CustomMessageEntry(Origin Origin, string? Language, string Name, string Text);

/// <summary>A <c>{cm:Name}</c> in the script: the message's name, and the line the constant is on.</summary>
public sealed record CustomMessageUse(Origin Origin, string Name);

/// <summary>A line of <c>[Tasks]</c>.  <see cref="Unchecked"/> is its only flag.</summary>
public sealed record TaskEntry(Origin Origin, string Name, string Description, string? GroupDescription, bool Unchecked);

/// <summary>A line of <c>[Files]</c>.  <see cref="Source"/> can hold wildcards.</summary>
public sealed record FileEntry(Origin Origin, string Source, string DestDir, FileFlags Flags);

/// <summary>A line of <c>[Icons]</c>: a shortcut.</summary>
public sealed record IconEntry(Origin Origin, string Name, string Filename, string? WorkingDir, string? IconFilename,
    string? Parameters, string? Comment, Condition? Tasks);

/// <summary>A line of <c>[Registry]</c>.  <see cref="ValueName"/> is null for a key alone and empty for the key's
/// default value.</summary>
public sealed record RegistryEntry(Origin Origin, RegistryRoot Root, string Subkey, RegistryValueType ValueType,
    string? ValueName, string? ValueData, RegistryFlags Flags, Condition? Tasks);

/// <summary>A line of <c>[Run]</c>.</summary>
public sealed record RunEntry(Origin Origin, string Filename, string? Description, RunFlags Flags, Condition? Check);

/// <summary>A line of <c>[InstallDelete]</c> or <c>[UninstallDelete]</c>.</summary>
public sealed record DeleteEntry(Origin Origin, DeleteType Type, string Name);

[Flags]
public enum FileFlags
{
    None = 0,
    IgnoreVersion = 1,
    RecurseSubdirs = 2,
    CreateAllSubdirs = 4,
}

[Flags]
public enum RegistryFlags
{
    None = 0,
    UninsDeleteKey = 1,
    UninsDeleteKeyIfEmpty = 2,
    UninsDeleteValue = 4,
}

[Flags]
public enum RunFlags
{
    None = 0,
    NoWait = 1,
    PostInstall = 2,
    SkipIfSilent = 4,
}

public enum RegistryRoot
{
    Hkcu,
    Hklm,
}

public enum RegistryValueType
{
    None,
    String,
}

public enum DeleteType
{
    Files,
    FilesAndOrDirs,
    DirIfEmpty,
}
