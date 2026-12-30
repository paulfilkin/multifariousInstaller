using System.Text;

namespace MultifariousInstaller.Tests;

/// <summary>Reads a script given as text, with any files it includes, without touching the disk.</summary>
internal static class TestScript
{
    /// <summary>The folder the script given as text is taken to be in.</summary>
    public const string Folder = @"C:\work\sample";

    public const string Main = Folder + @"\Sample.iss";

    public static ScriptResult Read(string text, params (string Name, string Text)[] included) => Read(text, null, included);

    /// <param name="included">Other files, each named relative to <see cref="Folder"/>.</param>
    public static ScriptResult Read(string text, IReadOnlyDictionary<string, string>? defines,
        params (string Name, string Text)[] included)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { [Main] = Encoding.UTF8.GetBytes(text) };
        foreach (var (name, body) in included) files[Full(name)] = Encoding.UTF8.GetBytes(body);
        return ScriptReader.Read(Main, defines, path => files.GetValueOrDefault(path));
    }

    /// <summary>Reads a script given as bytes, for the tests of how a file is encoded.</summary>
    public static ScriptResult ReadBytes(byte[] bytes) => ScriptReader.Read(Main, null, path => path == Main ? bytes : null);

    /// <summary>The model of a script that must read without an error.</summary>
    public static ScriptModel Model(string text, params (string Name, string Text)[] included)
    {
        var result = Read(text, null, included);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Script!;
    }

    /// <summary>The one error of a script that must have exactly one, and no model.</summary>
    public static ScriptError Error(string text, params (string Name, string Text)[] included)
    {
        var result = Read(text, null, included);
        Assert.Null(result.Script);
        return Assert.Single(result.Errors);
    }

    public static string Full(string name) => Path.GetFullPath(Path.Combine(Folder, name));

    /// <summary>The folder of sample scripts, copied beside the tests.</summary>
    public static string Samples => Path.Combine(AppContext.BaseDirectory, "Scripts");
}
