using System.Diagnostics;
using System.Xml.Linq;

namespace MultifariousInstaller.Tests;

/// <summary>
/// multifariousInstaller's own installer script (TDD 13), which comes beside the tests with the three project files
/// whose version it repeats.  It is compiled here with a few files in place of the published application.
/// </summary>
public class OwnInstallerTests
{
    private const string Published = @"bin\Release\net10.0-windows\win-x64\publish";

    private static readonly string Product = Path.Combine(AppContext.BaseDirectory, "Product");

    private static readonly string Script = Path.Combine(Product, "multifariousInstaller.iss");

    private static string VersionOf(string project)
    {
        var versions = XDocument.Load(Path.Combine(Product, project)).Descendants("Version").ToList();
        return Assert.Single(versions).Value;
    }

    [Fact]
    public void TheThreeProjects_HaveOneVersion()
    {
        var version = VersionOf("multifariousInstaller.csproj");

        Assert.Equal(version, VersionOf("multifariousInstaller.Engine.csproj"));
        Assert.Equal(version, VersionOf("multifariousInstaller.Cli.csproj"));
    }

    /// <summary>The lines are looked for as they are written, since the release tool changes them as text.</summary>
    [Fact]
    public void TheScript_HasTheProjectsVersion_WrittenOutOnEachOfItsFourLines()
    {
        var version = VersionOf("multifariousInstaller.csproj");
        var lines = File.ReadAllLines(Script);

        Assert.Equal([$"AppVersion={version}"], lines.Where(line => line.StartsWith("AppVersion=")));
        Assert.Equal([$"AppVerName=multifariousInstaller {version}"], lines.Where(line => line.StartsWith("AppVerName=")));
        Assert.Equal([$"VersionInfoVersion={version}.0"], lines.Where(line => line.StartsWith("VersionInfoVersion=")));
        Assert.Equal([$"OutputBaseFilename=multifariousInstallerSetup-{version}"], lines.Where(line => line.StartsWith("OutputBaseFilename=")));
    }

    [Fact]
    public void TheScript_Compiles_WithNoWarning_IntoAnInstallerOfThePublishedFolder()
    {
        var version = VersionOf("multifariousInstaller.csproj");
        using var test = TestInstaller.Empty();
        var script = test.WriteBytes(@"app\multifariousInstaller.iss", File.ReadAllBytes(Script));
        test.WriteBytes(@"app\Resources\multifariousInstaller.ico", File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Icon", "multifariousInstaller.ico")));
        string[] files = ["multifariousInstaller.exe", "mic.exe", "multifariousInstaller.Engine.exe", "Default.isl", "LICENSE", @"Languages\Dutch.isl", @"DotNet\LICENSE.TXT"];
        foreach (var file in files) test.Write($@"app\{Published}\{file}", "A stand-in for " + file);

        var result = test.Compile(script);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Empty(result.Warnings);
        Assert.Equal(test.Path($@"Releases\multifariousInstallerSetup-{version}.exe"), result.Installer);

        var details = FileVersionInfo.GetVersionInfo(result.Installer!);
        Assert.Equal(version, details.ProductVersion);
        Assert.Equal($"{version}.0", details.FileVersion);
        Assert.Equal("multifariousInstaller", details.ProductName);
        Assert.Equal("multifarious", details.CompanyName);
        Assert.Equal("Copyright (C) multifarious", details.LegalCopyright);
    }

    /// <summary>It installs for one person, asks for no rights, and leaves the desktop shortcut to be chosen.</summary>
    [Fact]
    public void TheScript_InstallsForOnePerson_WithTheDesktopShortcutUnticked()
    {
        var result = ScriptReader.Read(Script);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        Assert.Equal("lowest", result.Script!.Setup["PrivilegesRequired"].Value);
        var task = Assert.Single(result.Script.Tasks);
        Assert.Equal("desktopicon", task.Name);
        Assert.True(task.Unchecked);
    }
}
