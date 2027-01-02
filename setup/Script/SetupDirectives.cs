namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// The <c>[Setup]</c> directives a script can have (TDD 4.3), and what each can be set to.  A directive that isn't
/// here is an error whatever it is set to.
/// </summary>
public static class SetupDirectives
{
    private enum Kind
    {
        /// <summary>Text setup uses, which can hold constants.</summary>
        Text,

        /// <summary>Text the compiler uses, which holds no constants.</summary>
        CompileText,

        /// <summary><c>yes</c> or <c>no</c>.</summary>
        YesNo,

        /// <summary>One of the directive's words.</summary>
        Choice,

        /// <summary>One or more of the directive's words, with spaces between them.</summary>
        Words,

        /// <summary>A compression method, with or without a level.</summary>
        Compression,

        /// <summary>Up to four numbers with full stops between them.</summary>
        Version,

        /// <summary>A Windows version, such as <c>10.0</c>.</summary>
        WindowsVersion,
    }

    private sealed record Spec(Kind Kind, params string[] Words);

    private static readonly string[] Yes = ["yes", "true", "1"];
    private static readonly string[] No = ["no", "false", "0"];
    private static readonly string[] CompressionMethods = ["zip", "bzip", "lzma", "lzma2"];

    private static readonly Spec Text = new(Kind.Text);
    private static readonly Spec CompileText = new(Kind.CompileText);
    private static readonly Spec YesNo = new(Kind.YesNo);
    private static readonly Spec AutoYesNo = new(Kind.Choice, "auto", "yes", "no");
    private static readonly Spec Architectures = new(Kind.Choice, "x64compatible", "x64");

    private static readonly Dictionary<string, Spec> Table = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AllowNoIcons"] = YesNo,
        ["AppComments"] = Text,
        ["AppCopyright"] = Text,
        ["AppId"] = Text,
        ["AppMutex"] = Text,
        ["AppName"] = Text,
        ["AppPublisher"] = Text,
        ["AppPublisherURL"] = Text,
        ["AppSupportURL"] = Text,
        ["AppUpdatesURL"] = Text,
        ["AppVerName"] = Text,
        ["AppVersion"] = Text,
        ["ArchitecturesAllowed"] = Architectures,
        ["ArchitecturesInstallIn64BitMode"] = Architectures,
        ["ChangesAssociations"] = YesNo,
        ["CloseApplications"] = new(Kind.Choice, "yes", "no", "force"),
        ["Compression"] = new(Kind.Compression),
        ["DefaultDirName"] = Text,
        ["DefaultGroupName"] = Text,
        ["DisableDirPage"] = AutoYesNo,
        ["DisableProgramGroupPage"] = AutoYesNo,
        ["DisableWelcomePage"] = YesNo,
        ["MinVersion"] = new(Kind.WindowsVersion),
        ["OutputBaseFilename"] = CompileText,
        ["OutputDir"] = CompileText,
        ["PrivilegesRequired"] = new(Kind.Choice, "lowest", "admin"),
        ["PrivilegesRequiredOverridesAllowed"] = new(Kind.Words, "dialog", "commandline"),
        ["SetupIconFile"] = CompileText,
        ["ShowLanguageDialog"] = AutoYesNo,
        ["SolidCompression"] = YesNo,
        ["UninstallDisplayIcon"] = Text,
        ["UninstallDisplayName"] = Text,
        ["UsePreviousAppDir"] = YesNo,
        ["UsePreviousPrivileges"] = YesNo,
        ["VersionInfoDescription"] = CompileText,
        ["VersionInfoVersion"] = new(Kind.Version),
        ["WizardStyle"] = CompileText,
    };

    /// <summary>The names of the directives a script can have.</summary>
    public static IReadOnlyCollection<string> Names => Table.Keys;

    /// <summary>Whether a <c>yes</c> or <c>no</c> directive's value is yes.</summary>
    public static bool IsYes(string value) => Yes.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether a value is one a <c>yes</c> or <c>no</c> directive takes.</summary>
    internal static bool IsYesOrNo(string value) => Has(Yes, value.Trim()) || Has(No, value.Trim());

    /// <summary>Whether a value is a version of Windows' kind: one to four numbers from 0 to 65535, with full stops
    /// between them.</summary>
    internal static bool IsVersion(string value)
    {
        var parts = value.Split('.');
        return parts.Length <= 4 && parts.All(part => part.All(char.IsAsciiDigit) && ushort.TryParse(part, out _));
    }

    /// <summary>Adds an error when the directive isn't supported, or its value isn't.</summary>
    /// <param name="uses">Takes each <c>{cm:Name}</c> in the value (<see cref="Constants.Check"/>).</param>
    internal static void Check(string name, string value, Origin at, List<ScriptError> errors,
        List<CustomMessageUse>? uses = null)
    {
        if (!Table.TryGetValue(name, out var spec))
        {
            errors.Add(ScriptErrors.UnknownDirective(at, name));
            return;
        }

        switch (spec.Kind)
        {
            case Kind.Text:
                Constants.Check(value, at, errors, uses);
                break;

            case Kind.YesNo:
                if (!Has(Yes, value) && !Has(No, value)) errors.Add(ScriptErrors.DirectiveValue(at, name, value, "yes, no"));
                break;

            case Kind.Choice:
                if (!Has(spec.Words, value)) errors.Add(ScriptErrors.DirectiveValue(at, name, value, string.Join(", ", spec.Words)));
                break;

            case Kind.Words:
                var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0 || words.Any(word => !Has(spec.Words, word)))
                    errors.Add(ScriptErrors.DirectiveValue(at, name, value, string.Join(", ", spec.Words)));
                break;

            case Kind.Compression:
                if (!IsCompression(value))
                    errors.Add(ScriptErrors.DirectiveValue(at, name, value, "zip, bzip, lzma, lzma2, each with or without a level, and none"));
                break;

            case Kind.Version:
                if (!IsVersion(value))
                    errors.Add(ScriptErrors.DirectiveValue(at, name, value, "up to four numbers from 0 to 65535, such as 1.2.3.0"));
                break;

            case Kind.WindowsVersion:
                if (value.Length == 0 || !char.IsAsciiDigit(value[0]))
                    errors.Add(ScriptErrors.DirectiveValue(at, name, value, "a Windows version, such as 10.0"));
                break;
        }
    }

    private static bool Has(string[] words, string value) => words.Contains(value, StringComparer.OrdinalIgnoreCase);

    /// <summary><c>lzma2</c>, <c>lzma2/max</c>, <c>zip/9</c>, <c>none</c>.  The value chooses nothing: the package
    /// has one compression of its own (TDD 7.2).</summary>
    private static bool IsCompression(string value)
    {
        if (value.Equals("none", StringComparison.OrdinalIgnoreCase)) return true;
        var slash = value.IndexOf('/');
        var method = slash < 0 ? value : value[..slash];
        var level = slash < 0 ? null : value[(slash + 1)..];
        return Has(CompressionMethods, method) && (level is null || (level.Length > 0 && level.All(char.IsAsciiLetterOrDigit)));
    }
}
