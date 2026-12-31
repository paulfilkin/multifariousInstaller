using MultifariousInstaller.Setup.Code;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Real scripts, which are not in the repository.  <c>MFI_TESTSCRIPTS</c> names the folders they are under, with
/// semicolons between them; every <c>.iss</c> file below those folders must read without an error, and so must its
/// languages (TDD 9.1) and its <c>[Code]</c> (TDD 4.6).  Without the variable the test is skipped.
/// </summary>
public class RealScriptTests
{
    private const string Variable = "MFI_TESTSCRIPTS";

    /// <summary>Folders that hold build output, packages and tools, where no script of ours is.</summary>
    private static readonly string[] Skipped = ["bin", "obj", "node_modules", "packages", "publish", "Releases"];

    [Fact]
    public void EveryRealScript_IsRead()
    {
        var folders = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folders), $"{Variable} is not set.");

        var scripts = folders!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(Scripts)
            .ToList();
        Assert.NotEmpty(scripts);

        var failures = new List<string>();
        var withCode = 0;
        foreach (var script in scripts)
        {
            var result = ScriptReader.Read(script);
            failures.AddRange(result.Errors.Select(error => error.ToString()));
            if (result.Script is null) continue;

            // A file with no [Setup] is one another script includes.  Its paths are relative to that script's folder,
            // so its languages are loaded with that script.
            if (result.Script.Setup.Count == 0) continue;

            // Its languages, from the bundled message files and its own (TDD 4.5).
            var languages = SetupLanguages.Load(result.Script, TestLanguages.Bundled);
            failures.AddRange(languages.Errors.Select(error => error.ToString()));

            // Its [Code], read and checked as the compiler does it (TDD 4.6).
            var code = ScriptCode.Read(result.Script);
            failures.AddRange(code.Errors.Select(error => error.ToString()));
            if (result.Script.Code.Any(line => line.Text.Trim().Length > 0)) withCode++;
            foreach (var use in languages.Languages is null ? [] : code.CustomMessageUses)
            {
                failures.AddRange(languages.Languages!.Where(language => !language.CustomMessages.ContainsKey(use.Name))
                    .Select(language => $"{use.Origin.File}({use.Origin.Line}): the language '{language.Name}' has no custom message '{use.Name}'."));
            }
        }

        Assert.True(failures.Count == 0, $"{scripts.Count} scripts read, with errors:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
        TestContext.Current.SendDiagnosticMessage("{0} real scripts read, {1} of them with [Code].", scripts.Count, withCode);
    }

    /// <summary>
    /// What the editor does with each real script (TDD 8.5): its file read and written back has the same bytes, and
    /// it is coloured whole.  A problem is named by the script's file name and line, never by its text.
    /// </summary>
    [Fact]
    public void EveryRealScript_IsSavedAsItWas_AndColouredWhole()
    {
        var folders = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(folders), $"{Variable} is not set.");

        var scripts = folders!.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .SelectMany(Scripts)
            .ToList();
        Assert.NotEmpty(scripts);

        var failures = new List<string>();
        foreach (var script in scripts)
        {
            var bytes = File.ReadAllBytes(script);
            var file = Setup.Edit.ScriptFile.Read(bytes, script, out var error);
            if (file is null)
            {
                failures.Add(error!.ToString());
                continue;
            }

            if (!file.Write(file.Text).AsSpan().SequenceEqual(bytes)) failures.Add($"{script}: read and written, its bytes differ");
            failures.AddRange(ScriptColoursTests.Problems(script, Setup.Edit.ScriptFile.Lines(file.Text).Lines));
        }

        Assert.True(failures.Count == 0, $"{scripts.Count} scripts, with problems:{Environment.NewLine}{string.Join(Environment.NewLine, failures)}");
    }

    private static IEnumerable<string> Scripts(string folder)
    {
        foreach (var script in Directory.EnumerateFiles(folder, "*.iss")) yield return script;

        foreach (var child in Directory.EnumerateDirectories(folder))
        {
            var name = Path.GetFileName(child);
            if (name.StartsWith('.') || Skipped.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;

            // A folder that can't be opened, or a link to one, holds nothing to read.
            if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) != 0) continue;

            IEnumerable<string> below;
            try
            {
                below = Scripts(child).ToList();
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var script in below) yield return script;
        }
    }
}
