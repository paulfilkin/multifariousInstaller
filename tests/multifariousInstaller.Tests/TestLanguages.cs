using System.Text;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Loads the languages of a script given as text, with its message files given as text too, without touching the
/// disk.  The compiler's folder holds a small <c>Default.isl</c> written for the tests unless a test gives its own.
/// </summary>
internal static class TestLanguages
{
    /// <summary>The folder taken to hold the bundled message files.</summary>
    public const string Compiler = @"C:\work\compiler";

    public const string DefaultPath = Compiler + @"\Default.isl";

    /// <summary>A <c>Default.isl</c> written for the tests.  Its ids are the ones a language file can have.</summary>
    public const string Default = """
        ; The texts every language starts from.

        [LangOptions]
        LanguageName=English
        LanguageID=$0409
        LanguageCodePage=0

        [Messages]
        ButtonNext=&Next >
        ButtonCancel=Cancel
        LeaveQuestion=The installation is not finished.%n%nLeave it now?
        Installing=Installing %1 into %2
        Footer=

        [CustomMessages]
        DesktopShortcut=Put a shortcut on the &desktop
        StartProgram=Start %1
        """;

    /// <summary>The first lines of a script, for tests that are about its languages.</summary>
    public const string Setup = """
        [Setup]
        AppName=Sample Notes
        AppVersion=1.2.3

        """;

    /// <param name="files">Each file's name and text.  A name starting <c>compiler:</c> is in the compiler's
    /// folder; any other is relative to the script's.</param>
    public static LanguagesResult Load(string script, params (string Name, string Text)[] files) =>
        LoadBytes(script, [.. files.Select(file => (file.Name, (byte[]?)Encoding.UTF8.GetBytes(file.Text)))]);

    /// <summary>As <see cref="Load"/>, with each file as bytes; null bytes take a file away.</summary>
    public static LanguagesResult LoadBytes(string script, params (string Name, byte[]? Bytes)[] files)
    {
        var all = new Dictionary<string, byte[]?>(StringComparer.OrdinalIgnoreCase)
        {
            [TestScript.Main] = Encoding.UTF8.GetBytes(script),
            [DefaultPath] = Encoding.UTF8.GetBytes(Default),
        };
        foreach (var (name, bytes) in files) all[Full(name)] = bytes;

        var read = ScriptReader.Read(TestScript.Main, null, path => all.GetValueOrDefault(path));
        Assert.True(read.Succeeded, string.Join(Environment.NewLine, read.Errors));
        return SetupLanguages.Load(read.Script!, Compiler, path => all.GetValueOrDefault(path));
    }

    /// <summary>The languages of a script that must load without an error.</summary>
    public static IReadOnlyList<Language> Languages(string script, params (string Name, string Text)[] files)
    {
        var result = Load(script, files);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Languages!;
    }

    /// <summary>The one error of a script whose languages must have exactly one, and no languages.</summary>
    public static ScriptError Error(string script, params (string Name, string Text)[] files)
    {
        var result = Load(script, files);
        Assert.Null(result.Languages);
        return Assert.Single(result.Errors);
    }

    /// <summary>A script with one language, <c>xx</c>, from the file <c>Own.isl</c> beside it.</summary>
    public const string OneLanguage = Setup + """
        [Languages]
        Name: "xx"; MessagesFile: "Own.isl"

        """;

    /// <summary>The one error of a message file, read as the language of <see cref="OneLanguage"/>.</summary>
    public static ScriptError FileError(string messageFile) => Error(OneLanguage, ("Own.isl", messageFile));

    /// <summary>The language a message file gives, read as the language of <see cref="OneLanguage"/>.</summary>
    public static Language FromFile(string messageFile) => Assert.Single(Languages(OneLanguage, ("Own.isl", messageFile)));

    public static string Full(string name) =>
        name.StartsWith("compiler:", StringComparison.OrdinalIgnoreCase)
            ? Path.GetFullPath(Path.Combine(Compiler, name["compiler:".Length..]))
            : TestScript.Full(name);

    /// <summary>The folder the bundled message files are copied to: beside the tests.</summary>
    public static string Bundled => AppContext.BaseDirectory;
}
