using System.Diagnostics;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The compiler (TDD 7): a script and its files into one setup exe, read back and compared.  The tests' own program
/// stands in for the setup engine (<see cref="TestInstaller.StandInEngine"/>).
/// </summary>
public class CompilerTests
{
    /// <summary>The first lines of a script a test writes.</summary>
    private const string Setup = """
        [Setup]
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName={autopf}\Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible

        """;

    private static InstallerPackage Open(string installer)
    {
        Assert.Equal(PackageState.Good, InstallerPackage.Open(installer, out var package));
        return package!;
    }

    [Fact]
    public void TheSample_CompilesToOneExe_WhereTheScriptNamesIt()
    {
        using var test = TestInstaller.Sample();

        var result = test.Compile();

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Empty(result.Errors);
        Assert.Equal(test.SampleInstaller, result.Installer);

        // The installer and nothing else: the temporary file it was written as is gone.
        Assert.Equal(["SampleNotesSetup-1.2.3.exe"], Directory.EnumerateFileSystemEntries(test.Path(@"Compile\Output")).Select(Path.GetFileName));
    }

    [Fact]
    public void TheSample_HasEveryFile_OfEachFormOfSource()
    {
        using var test = TestInstaller.Sample();
        using var package = Open(test.Compiled());

        Assert.Equal(
        [
            (0, "Licence.txt"),

            // A folder's files, then those of the folders in it.
            (1, "Hidden.cfg"),
            (1, "Readme.txt"),
            (1, "SampleNotes.txt"),
            (1, @"Help\Index.txt"),
            (1, @"Help\Topics\First.txt"),
            (1, @"Help\Topics\Second.txt"),
            (2, "Letter.note"),
            (2, "List.note"),
            (3, "Plain.txt"),
            (4, @"Help\Index.txt"),
        ], package.Files.Select(file => (file.Entry, file.Path)));

        // createallsubdirs: the folders no file would make.
        Assert.Equal([(1, "Data"), (1, @"Help\Drafts"), (1, @"Help\Drafts\Old")], package.Folders.Select(folder => (folder.Entry, folder.Path)));
    }

    [Fact]
    public void TheSample_ReadsBack_EveryFileAsItWas()
    {
        using var test = TestInstaller.Sample();
        using var package = Open(test.Compiled());
        string[] folders = [@"Compile", @"Compile\Program", @"Compile\Templates", @"Compile\Templates", @"Compile\Program"];

        using var content = package.OpenContent();
        foreach (var file in package.Files)
        {
            var source = test.Path(Path.Combine(folders[file.Entry], file.Path));
            var bytes = new byte[file.Size];
            content.ReadExactly(bytes);

            Assert.Equal(File.ReadAllBytes(source), bytes);
            Assert.Equal(File.GetLastWriteTimeUtc(source), file.Modified);
            Assert.Equal(DateTimeKind.Utc, file.Modified.Kind);
        }

        Assert.Equal(0, content.Read(new byte[1], 0, 1));
        Assert.True(package.ReadsBack());
    }

    [Fact]
    public void TheSample_CarriesItsScript_AndItsLanguages()
    {
        using var test = TestInstaller.Sample();
        using var package = Open(test.Compiled());

        var script = ScriptReader.Read(test.Script).Script!;
        var languages = SetupLanguages.Load(script, TestLanguages.Bundled).Languages!;

        Assert.Equal(ModelText.Lines(script, forData: true), ModelText.Lines(package.Script, forData: false));
        Assert.Equal(ModelText.Lines(languages), ModelText.Lines(package.Languages));
        Assert.Equal(["en", "nl"], package.Languages.Select(language => language.Name));
        Assert.Equal("&Volgende >", package.Languages[1].Message("ButtonNext"));
    }

    [Fact]
    public void AnInstaller_DoesNotRecord_WhereItWasMade()
    {
        using var test = TestInstaller.Empty();
        test.Write(@"Parts\Tasks.iss", "[Tasks]\r\nName: \"desktop\"; Description: \"A desktop shortcut\"\r\n");
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + """
            #include "Parts\Tasks.iss"

            [Files]
            Source: "Note.txt"; DestDir: "{app}"
            """);

        var installer = test.Compiled(script);
        using var package = Open(installer);

        Assert.Equal("Sample.iss", package.Script.File);
        Assert.Equal(new Origin(@"Parts\Tasks.iss", 2), package.Script.Tasks[0].Origin);
        Assert.Equal(new Origin("Sample.iss", 9), package.Script.Files[0].Origin);

        // The folder's name is in none of the texts the installer carries.
        var folder = Path.GetFileName(test.Folder);
        Assert.DoesNotContain(ModelText.Lines(package.Script, forData: false), line => line.Contains(folder, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AScript_WithNoOutputDirectives_GoesToOutput_AsMysetup()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + "[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");

        Assert.Equal(test.Path(@"Output\mysetup.exe"), test.Compiled(script));
    }

    [Fact]
    public void TheRequest_CanName_TheFolderAndTheFile()
    {
        using var test = TestInstaller.Sample();

        var result = test.Compile(change: request => request with { OutputFolder = test.Path("Elsewhere"), OutputName = "Other" });

        Assert.Equal(test.Path(@"Elsewhere\Other.exe"), result.Installer);
        Assert.True(File.Exists(result.Installer));
        Assert.False(Directory.Exists(test.Path(@"Compile\Output")));
    }

    [Fact]
    public void AnInstallerAlreadyThere_IsReplaced()
    {
        using var test = TestInstaller.Sample();
        test.Write(@"Compile\Output\SampleNotesSetup-1.2.3.exe", "An older installer.");

        using var package = Open(test.Compiled());

        Assert.Equal(11, package.Files.Count);
    }

    [Fact]
    public void ANameFromTheCommandLine_ReachesTheScript()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", """
            #ifndef AppVersion
            #define AppVersion "1.0.0"
            #endif

            [Setup]
            AppName=Sample Notes
            AppVersion={#AppVersion}
            DefaultDirName={autopf}\Sample Notes
            ArchitecturesInstallIn64BitMode=x64compatible
            OutputBaseFilename=Setup-{#AppVersion}

            [Files]
            Source: "Note.txt"; DestDir: "{app}"
            """);

        var result = test.Compile(script, change: request => request with { Defines = new Dictionary<string, string> { ["AppVersion"] = "2.5.0" } });

        Assert.Equal(test.Path(@"Output\Setup-2.5.0.exe"), result.Installer);
    }

    // The version details and the icon

    [Fact]
    public void TheSample_HasTheScriptsVersionDetails()
    {
        using var test = TestInstaller.Sample();

        var details = FileVersionInfo.GetVersionInfo(test.Compiled());

        Assert.Equal((1, 2, 3, 0), (details.FileMajorPart, details.FileMinorPart, details.FileBuildPart, details.FilePrivatePart));
        Assert.Equal((1, 2, 3, 0), (details.ProductMajorPart, details.ProductMinorPart, details.ProductBuildPart, details.ProductPrivatePart));
        Assert.Equal("1.2.3.0", details.FileVersion);
        Assert.Equal("1.2.3", details.ProductVersion);
        Assert.Equal("Sample Notes Setup", details.FileDescription);
        Assert.Equal("Sample Notes", details.ProductName);
        Assert.Equal("Example Works", details.CompanyName);
        Assert.Equal("Copyright Example Works", details.LegalCopyright);
    }

    [Fact]
    public void VersionDetails_NotSet_AreInnoSetupsDefaults_ButForTheVersion()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + "[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");

        var details = FileVersionInfo.GetVersionInfo(test.Compiled(script));

        // Inno Setup has 0.0.0.0.
        Assert.Equal("1.2.3.0", details.FileVersion);
        Assert.Equal((1, 2, 3, 0), (details.FileMajorPart, details.FileMinorPart, details.FileBuildPart, details.FilePrivatePart));
        Assert.Equal((1, 2, 3, 0), (details.ProductMajorPart, details.ProductMinorPart, details.ProductBuildPart, details.ProductPrivatePart));
        Assert.Equal("1.2.3", details.ProductVersion);
        Assert.Equal("Sample Notes Setup", details.FileDescription);
        Assert.Equal("", details.CompanyName);
        Assert.Equal("", details.LegalCopyright);
    }

    [Theory]
    [InlineData("AppVersion=7", "7.0.0.0")]
    [InlineData("AppVersion=1.5", "1.5.0.0")]
    [InlineData("AppVersion=1.2.3.4", "1.2.3.4")]
    [InlineData("AppVersion=0.65535.0", "0.65535.0.0")]
    [InlineData("AppVersion=2027.01.02", "2027.1.2.0")]

    // Not a version of Windows' kind, so the version is what Inno Setup has.
    [InlineData("AppVersion=1.65536", "0.0.0.0")]
    [InlineData("AppVersion=1.2.3.4.5", "0.0.0.0")]
    [InlineData("AppVersion=1.2.3-beta", "0.0.0.0")]
    [InlineData("AppVersion=v1.2", "0.0.0.0")]
    [InlineData("AppVersion=1..2", "0.0.0.0")]
    [InlineData("AppVersion=-1.2", "0.0.0.0")]
    [InlineData("AppVersion={param:Version|1.2}", "0.0.0.0")]
    [InlineData("AppVerName=Sample Notes 1.2.3", "0.0.0.0")]

    // The script's own comes first, and is kept as it is written.
    [InlineData("AppVersion=1.2.3\r\nVersionInfoVersion=4.5", "4.5")]
    [InlineData("AppVersion=1.2.3-beta\r\nVersionInfoVersion=1.2.3.0", "1.2.3.0")]
    public void TheFileVersion_IsVersionInfoVersion_ElseAppVersionWhereThatIsNumbers(string directives, string expected)
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", Setup.Replace("AppVersion=1.2.3", directives));

        var details = FileVersionInfo.GetVersionInfo(test.Compiled(script));

        Assert.Equal(expected, details.FileVersion);
        var numbers = expected.Split('.').Select(int.Parse).Concat([0, 0, 0]).Take(4);
        Assert.Equal(numbers, [details.FileMajorPart, details.FileMinorPart, details.FileBuildPart, details.FilePrivatePart]);
        Assert.Equal(numbers, [details.ProductMajorPart, details.ProductMinorPart, details.ProductBuildPart, details.ProductPrivatePart]);
    }

    // A script with no publisher: a warning, and an installer all the same

    [Theory]
    [InlineData("", 0)]
    [InlineData("AppPublisher=", 6)]
    public void NoPublisher_IsAWarning_AndTheInstallerIsMade(string directive, int line)
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", Setup.TrimEnd() + "\r\n" + directive);

        var result = test.Compile(script);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Empty(result.Errors);
        var warning = Assert.Single(result.Warnings);
        Assert.Equal("MI724", warning.Id);
        Assert.Contains("AppPublisher", warning.Message);
        Assert.Equal(script, warning.Origin.File);
        Assert.Equal(line, warning.Origin.Line);
        Assert.Equal("", FileVersionInfo.GetVersionInfo(result.Installer!).CompanyName);
    }

    [Theory]
    [InlineData("AppPublisher=Example Works")]
    [InlineData("AppPublisher={param:Publisher|Example Works}")]
    public void APublisher_EvenOneWithAConstant_GivesNoWarning(string directive)
    {
        using var test = TestInstaller.Empty();

        var result = test.Compile(test.Write("Sample.iss", Setup.TrimEnd() + "\r\n" + directive));

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        Assert.Empty(result.Warnings);
    }

    [Theory]
    [InlineData("Minimal.iss", true)]
    [InlineData("Compile.iss", false)]
    [InlineData("Install.iss", false)]
    public void TheSamples_HaveAWarning_WhereTheyHaveNoPublisher(string sample, bool warned)
    {
        // The samples' files are not all there, so this one's errors are beside the warning.
        using var test = TestInstaller.Empty();
        var script = test.Write(sample, File.ReadAllText(Path.Combine(TestScript.Samples, sample)));

        Assert.Equal(warned ? ["MI724"] : [], test.Compile(script).Warnings.Select(warning => warning.Id));
    }

    [Fact]
    public void VersionInfoDescription_AndAShortVersion_AreTaken()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + """
            VersionInfoDescription=The installer of Sample Notes
            VersionInfoVersion=4.5
            AppPublisher={cm:Publisher}

            [CustomMessages]
            Publisher=Example Works

            [Files]
            Source: "Note.txt"; DestDir: "{app}"
            """);

        var details = FileVersionInfo.GetVersionInfo(test.Compiled(script));

        Assert.Equal("The installer of Sample Notes", details.FileDescription);
        Assert.Equal((4, 5, 0, 0), (details.FileMajorPart, details.FileMinorPart, details.FileBuildPart, details.FilePrivatePart));
        Assert.Equal("4.5", details.FileVersion);

        // A directive with a constant has no value until setup runs.
        Assert.Equal("", details.CompanyName);
    }

    [Fact]
    public void TheSample_HasTheScriptsIcon_AndNoOther()
    {
        using var test = TestInstaller.Sample();
        var installer = test.Compiled();

        var group = TestResources.Read(installer, TestResources.GroupIcon, 1);

        Assert.NotNull(group);
        Assert.Equal(2, BitConverter.ToUInt16(group, 4));
        Assert.Equal(TestIcon.Picture(16), TestResources.Read(installer, TestResources.Icon, 1));
        Assert.Equal(TestIcon.Picture(32), TestResources.Read(installer, TestResources.Icon, 2));
        Assert.Null(TestResources.Read(installer, TestResources.Icon, 3));
    }

    // Progress and cancelling

    [Fact]
    public void Progress_GoesFromNothingToAll_AndNeverBack()
    {
        using var test = TestInstaller.Sample();
        var progress = new TestProgress();

        var result = test.Compile(progress: progress);

        var reports = progress.Reports;
        var total = Directory.EnumerateFiles(test.Path(@"Compile\Program"), "*", SearchOption.AllDirectories).Sum(file => new FileInfo(file).Length)
            + new FileInfo(test.Path(@"Compile\Licence.txt")).Length
            + Directory.EnumerateFiles(test.Path(@"Compile\Templates")).Sum(file => new FileInfo(file).Length)
            + new FileInfo(test.Path(@"Compile\Program\Help\Index.txt")).Length;
        Assert.True(result.Succeeded);
        Assert.True(reports.Count >= 3);
        Assert.Equal(new CompileProgress(0, total), reports[0]);
        Assert.Equal(new CompileProgress(total, total), reports[^1]);
        Assert.Equal(0, reports[0].Fraction);
        Assert.Equal(1, reports[^1].Fraction);
        Assert.All(reports.Zip(reports.Skip(1)), pair => Assert.True(pair.Second.Done >= pair.First.Done));
        Assert.All(reports, report => Assert.InRange(report.Fraction, 0, 1));
    }

    [Fact]
    public void Cancelled_BeforeItStarts_WritesNothing()
    {
        using var test = TestInstaller.Sample();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() => test.CompileUntil(cancel.Token));

        Assert.False(Directory.Exists(test.Path(@"Compile\Output")));
    }

    [Fact]
    public void Cancelled_WhileCompressing_LeavesNoFile()
    {
        using var test = TestInstaller.Sample();
        using var cancel = new CancellationTokenSource();
        var progress = new TestProgress(report =>
        {
            if (report.Done > 0) cancel.Cancel();
        });

        Assert.ThrowsAny<OperationCanceledException>(() => test.CompileUntil(cancel.Token, progress: progress));

        Assert.Empty(Directory.EnumerateFileSystemEntries(test.Path(@"Compile\Output")));
    }

    // Errors

    [Fact]
    public void ASourceFile_ThatIsNotThere_IsAnError_WithItsLine()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", Setup + "[Files]\r\nSource: \"Missing.txt\"; DestDir: \"{app}\"\r\n");

        var error = test.Error(script);

        Assert.Equal("MI701", error.Id);
        Assert.Equal(new Origin(script, 7), error.Origin);
        Assert.Contains("'Missing.txt'", error.Message);
        Assert.False(Directory.Exists(test.Path("Output")));
    }

    [Theory]
    [InlineData(@"*.note", "MI702")]
    [InlineData(@"NoSuchFolder\*", "MI702")]
    [InlineData(@"NoSuchFolder\Note.txt", "MI701")]
    [InlineData(@"Fold*\Note.txt", "MI703")]
    [InlineData(@"Folder\", "MI701")]
    public void ASource_ThatFindsNothing_IsAnError(string source, string id)
    {
        using var test = TestInstaller.Empty();
        test.Write(@"Folder\Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + $"[Files]\r\nSource: \"{source}\"; DestDir: \"{{app}}\"\r\n");

        var error = test.Error(script);

        Assert.Equal(id, error.Id);
        Assert.Equal(7, error.Origin.Line);
    }

    [Fact]
    public void Createallsubdirs_WithoutRecursesubdirs_IsAnError()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + "[Files]\r\nSource: \"*\"; DestDir: \"{app}\"; Flags: createallsubdirs\r\n");

        Assert.Equal("MI704", test.Error(script).Id);
    }

    [Fact]
    public void ASource_ThatTakesInTheInstaller_IsAnError()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        test.Write(@"Output\mysetup.exe", "An older installer.");
        var script = test.Write("Sample.iss", Setup + "[Files]\r\nSource: \"*\"; DestDir: \"{app}\"; Flags: recursesubdirs\r\n");

        var error = test.Error(script);

        Assert.Equal("MI706", error.Id);
        Assert.Equal("An older installer.", File.ReadAllText(test.Path(@"Output\mysetup.exe")));
    }

    [Theory]
    [InlineData("AppVersion=1.2.3\r\nDefaultDirName={autopf}\\Sample Notes\r\nArchitecturesInstallIn64BitMode=x64compatible", "MI707", "AppName")]
    [InlineData("AppName=Sample Notes\r\nAppVersion=1.2.3\r\nArchitecturesInstallIn64BitMode=x64compatible", "MI707", "DefaultDirName")]
    [InlineData("AppName=Sample Notes\r\nDefaultDirName={autopf}\\Sample Notes\r\nArchitecturesInstallIn64BitMode=x64compatible", "MI708", "AppVersion")]
    // Without it an installer would install in 32-bit mode, which the setup engine doesn't do.
    [InlineData("AppName=Sample Notes\r\nAppVersion=1.2.3\r\nDefaultDirName={autopf}\\Sample Notes", "MI717", "ArchitecturesInstallIn64BitMode")]
    public void ADirective_AnInstallerNeeds_MustBeThere(string directives, string id, string named)
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", $"[Setup]\r\n{directives}\r\n[Files]\r\nSource: \"Note.txt\"; DestDir: \"{{app}}\"\r\n");

        var error = test.Error(script);

        Assert.Equal(id, error.Id);
        Assert.Equal(new Origin(script, 0), error.Origin);
        Assert.Contains(named, error.Message);
    }

    [Fact]
    public void AppVerName_Alone_IsEnough()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", "[Setup]\r\nAppName=Sample Notes\r\nAppVerName=Sample Notes 1.2.3\r\nDefaultDirName={autopf}\\Sample Notes\r\nArchitecturesInstallIn64BitMode=x64compatible\r\n[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");

        Assert.True(File.Exists(test.Compiled(script)));
    }

    [Fact]
    public void AnIcon_ThatIsNotThere_OrIsNotAnIcon_IsAnError()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        test.Write("Text.ico", "This is not an icon.");
        var missing = test.Write("Missing.iss", Setup + "SetupIconFile=None.ico\r\n[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");
        var wrong = test.Write("Wrong.iss", Setup + "SetupIconFile=Text.ico\r\n[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");

        Assert.Equal(("MI709", 6), (test.Error(missing).Id, test.Error(missing).Origin.Line));
        Assert.Equal(("MI710", 6), (test.Error(wrong).Id, test.Error(wrong).Origin.Line));
    }

    [Theory]
    [InlineData("OutputDir=userdocs:Installers", "MI711")]
    [InlineData("OutputBaseFilename=Sample\\Setup", "MI712")]
    public void AnOutput_ThatCannotBe_IsAnError(string directive, string id)
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", Setup + directive + "\r\n[Files]\r\nSource: \"Note.txt\"; DestDir: \"{app}\"\r\n");

        var error = test.Error(script);

        Assert.Equal(id, error.Id);
        Assert.Equal(6, error.Origin.Line);
    }

    [Fact]
    public void TheEngine_MustBeThere_AndBeAProgramWithNothingAfterIt()
    {
        using var test = TestInstaller.Sample();
        var notAProgram = test.Write("Engine.txt", "This is not a program.");
        var installer = test.Compiled();

        Assert.Equal("MI713", test.Error(change: request => request with { Engine = test.Path("None.exe") }).Id);
        Assert.Equal("MI714", test.Error(change: request => request with { Engine = notAProgram }).Id);

        // An installer is the engine with data after it, so it can't be the engine of another.
        Assert.Equal("MI714", test.Error(change: request => request with { Engine = installer, OutputName = "Second" }).Id);
    }

    [Fact]
    public void EveryError_IsGiven_NotOnlyTheFirst()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", """
            [Setup]
            AppName=Sample Notes
            SetupIconFile=None.ico

            [Languages]
            Name: "xx"; MessagesFile: "None.isl"

            [Files]
            Source: "Missing.txt"; DestDir: "{app}"
            Source: "*.none"; DestDir: "{app}"
            """);

        var result = test.Compile(script, change: request => request with { Engine = test.Path("None.exe") });

        Assert.Null(result.Installer);
        Assert.Equal(["MI601", "MI701", "MI702", "MI707", "MI708", "MI709", "MI713", "MI717"], result.Errors.Select(error => error.Id).Order());
    }

    [Fact]
    public void AScript_ThatDoesNotRead_GivesTheReadersErrors()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", Setup + "[Types]\r\nName: \"full\"\r\n");

        var result = test.Compile(script);

        Assert.Null(result.Installer);
        Assert.StartsWith("MI2", Assert.Single(result.Errors).Id);
    }

    [Fact]
    public void AnInstaller_ThatIsOpenElsewhere_IsAnError_AndStaysAsItWas()
    {
        using var test = TestInstaller.Sample();
        test.Write(@"Compile\Output\SampleNotesSetup-1.2.3.exe", "An older installer.");

        ScriptError error;
        using (File.Open(test.SampleInstaller, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            error = test.Error();
        }

        Assert.Equal("MI716", error.Id);
        Assert.Equal("An older installer.", File.ReadAllText(test.SampleInstaller));
        Assert.Equal(["SampleNotesSetup-1.2.3.exe"], Directory.EnumerateFiles(test.Path(@"Compile\Output")).Select(Path.GetFileName));
    }
}
