using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using MultifariousInstaller.Cli;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The command-line compiler's reader of its command line (TDD 7.3): each switch in each form Inno Setup's help
/// gives, the switches that are refused by name, and what is wrong with a command line that can't be used.
/// </summary>
public class CommandLineTests
{
    private static CommandLine Line(params string[] arguments)
    {
        var (line, wrong) = CommandLine.Read(arguments);
        Assert.Null(wrong);
        return line!;
    }

    private static string Wrong(params string[] arguments)
    {
        var (line, wrong) = CommandLine.Read(arguments);
        Assert.Null(line);
        return wrong!;
    }

    [Fact]
    public void AScriptAlone_IsCompiledAsItIs()
    {
        var line = Line(@"Installers\My Script.iss");

        Assert.Equal(@"Installers\My Script.iss", line.Script);
        Assert.Empty(line.Defines);
        Assert.Null(line.OutputFolder);
        Assert.Null(line.OutputName);
        Assert.Equal(Printing.Everything, line.Printing);
        Assert.False(line.Help);
    }

    [Theory]
    [InlineData("/DEdition=gold")]
    [InlineData("-DEdition=gold")]
    [InlineData("/dEdition=gold")]
    [InlineData("-dEdition=gold")]
    [InlineData("--define=Edition=gold")]
    public void ADefine_IsTakenInEveryForm(string argument)
    {
        var defined = Assert.Single(Line(argument, "Notes.iss").Defines);

        Assert.Equal("Edition", defined.Key);
        Assert.Equal("gold", defined.Value);
    }

    [Fact]
    public void ADefine_HasEverythingAfterItsFirstEqualsSign_OrNothing()
    {
        var defines = Line("/DFormula=a=b", "/DLicence=Trial Licence.txt", "/DBare", "/DEmpty=", "--define=Long", "Notes.iss").Defines;

        Assert.Equal("a=b", defines["Formula"]);
        Assert.Equal("Trial Licence.txt", defines["Licence"]);
        Assert.Equal("", defines["Bare"]);
        Assert.Equal("", defines["Empty"]);
        Assert.Equal("", defines["Long"]);
    }

    /// <summary>As Inno Setup 6.5.4's compiler does: <c>/DTag=x /DTAG=y</c> leaves the name with y.</summary>
    [Fact]
    public void ANameDefinedTwice_HasItsLaterValue_WhateverItsCase()
    {
        var defined = Assert.Single(Line("/DTag=x", "Notes.iss", "--define=TAG=y").Defines);

        Assert.Equal("y", defined.Value);
        Assert.Equal("y", Line("/DTag=x", "/Dtag=y", "Notes.iss").Defines["TAG"]);
    }

    [Theory]
    [InlineData("/OBuilt Installers")]
    [InlineData("-OBuilt Installers")]
    [InlineData("/oBuilt Installers")]
    [InlineData("--output-dir=Built Installers")]
    public void TheOutputFolder_IsTakenInEveryForm(string argument) =>
        Assert.Equal("Built Installers", Line(argument, "Notes.iss").OutputFolder);

    [Theory]
    [InlineData("/FNotes-2.0")]
    [InlineData("-FNotes-2.0")]
    [InlineData("/fNotes-2.0")]
    [InlineData("--output-filename=Notes-2.0")]
    public void TheOutputName_IsTakenInEveryForm(string argument) =>
        Assert.Equal("Notes-2.0", Line(argument, "Notes.iss").OutputName);

    /// <summary>This compiler's own two switches, for a signed uninstaller, which have a long form only.</summary>
    [Fact]
    public void TheUninstallersFile_IsTaken_ToWriteOrToUse()
    {
        var write = Line(@"--write-uninstaller=Signing\Notes uninstaller.exe", "Notes.iss");
        Assert.Equal((@"Signing\Notes uninstaller.exe", null), (write.WriteUninstaller, write.SignedUninstaller));

        var use = Line("Notes.iss", "--signed-uninstaller=First.exe", "--signed-uninstaller=Second.exe");
        Assert.Equal((null, "Second.exe"), (use.WriteUninstaller, use.SignedUninstaller));

        var neither = Line("Notes.iss");
        Assert.Equal((null, null), (neither.WriteUninstaller, neither.SignedUninstaller));

        Assert.Equal("--write-uninstaller and --signed-uninstaller are for two runs: write the uninstaller, sign it, then make the installer with it.",
            Wrong("--write-uninstaller=a.exe", "--signed-uninstaller=b.exe", "Notes.iss"));
    }

    [Theory]
    [InlineData("/Q", false)]
    [InlineData("/q", false)]
    [InlineData("-Q", false)]
    [InlineData("--quiet", false)]
    [InlineData("/Qp", true)]
    [InlineData("/QP", true)]
    [InlineData("-qp", true)]
    [InlineData("--quiet-progress", true)]
    public void Quiet_IsTakenInEveryForm(string argument, bool withProgress) =>
        Assert.Equal(withProgress ? Printing.Progress : Printing.Errors, Line(argument, "Notes.iss").Printing);

    [Theory]
    [InlineData("/?")]
    [InlineData("-?")]
    [InlineData("--help")]
    public void Help_NeedsNoScript(string argument)
    {
        var line = Line(argument);

        Assert.True(line.Help);
        Assert.Null(line.Script);
        Assert.True(Line("Notes.iss", argument).Help);
    }

    [Fact]
    public void ASwitchGivenTwice_HasItsLaterValue()
    {
        var line = Line("/OFirst", "/FOne", "/Q", "Notes.iss", "--output-dir=Second", "-fTwo", "/Qp");

        Assert.Equal("Second", line.OutputFolder);
        Assert.Equal("Two", line.OutputName);
        Assert.Equal(Printing.Progress, line.Printing);
    }

    /// <summary>Inno Setup 6.5.4's compiler takes a switch that comes after the script, and so does this one.</summary>
    [Fact]
    public void ASwitchAfterTheScript_IsTaken()
    {
        var line = Line("Notes.iss", "/FAfter", "/DEdition=gold");

        Assert.Equal("Notes.iss", line.Script);
        Assert.Equal("After", line.OutputName);
        Assert.Equal("gold", line.Defines["Edition"]);
    }

    [Theory]
    [InlineData("/Zzz")]
    [InlineData("-zzz")]
    [InlineData("--nothing")]
    [InlineData("/")]
    [InlineData("/Qx")]
    [InlineData("/Quiet")]
    [InlineData("/Nx")]
    [InlineData("/Expand")]
    [InlineData("--quiet=yes")]
    [InlineData("--help=me")]
    // The long forms are in lower case only, as Inno Setup's help has them.
    [InlineData("--Quiet")]
    [InlineData("--DEFINE=Edition=gold")]
    public void ASwitchThatIsNotKnown_IsNamed(string argument) =>
        Assert.Equal($"{argument}: this switch is not known.", Wrong(argument, "Notes.iss"));

    /// <summary>Every other switch of Inno Setup's compiler: refused by name, never passed over.</summary>
    [Theory]
    [InlineData("/Sbyparam=$p", CliTexts.SignTool)]
    [InlineData("-sbyparam=$p", CliTexts.SignTool)]
    [InlineData("--signtool=byparam=$p", CliTexts.SignTool)]
    [InlineData("/ni", CliTexts.NoSignTools)]
    [InlineData("--no-ide-signtools", CliTexts.NoSignTools)]
    [InlineData("/NC", CliTexts.NoCompression)]
    [InlineData("--no-compression", CliTexts.NoCompression)]
    [InlineData("/ns", CliTexts.NoSigning)]
    [InlineData("--no-signing", CliTexts.NoSigning)]
    [InlineData("/nsc", CliTexts.NoSignCheck)]
    [InlineData("--no-signcheck", CliTexts.NoSignCheck)]
    [InlineData("/mj", CliTexts.JsonMessages)]
    [InlineData("--messages-jsonl", CliTexts.JsonMessages)]
    [InlineData("/E", CliTexts.PreprocessOnly)]
    [InlineData("--preprocess", CliTexts.PreprocessOnly)]
    [InlineData("/O+", CliTexts.OutputOnOrOff)]
    [InlineData("-o-", CliTexts.OutputOnOrOff)]
    [InlineData("--output=no", CliTexts.OutputOnOrOff)]
    [InlineData("/$c-", CliTexts.PreprocessorOption)]
    [InlineData("/Pu+", CliTexts.ParserOption)]
    [InlineData(@"/IC:\Includes;D:\Includes", CliTexts.IncludeFolders)]
    [InlineData(@"--include-dirs=C:\Includes", CliTexts.IncludeFolders)]
    [InlineData("/JDefines.iss", CliTexts.IncludeFile)]
    [InlineData("--include=Defines.iss", CliTexts.IncludeFile)]
    [InlineData("/{#<<", CliTexts.InlineMarks)]
    [InlineData("/}>>", CliTexts.InlineMarks)]
    [InlineData("--inline-start=<<", CliTexts.InlineMarks)]
    [InlineData("--inline-end=>>", CliTexts.InlineMarks)]
    [InlineData("/V3", CliTexts.VerboseLevel)]
    [InlineData("--verbose=3", CliTexts.VerboseLevel)]
    [InlineData("--version", CliTexts.VersionAlone)]
    [InlineData("-", CliTexts.StandardInput)]
    public void ASwitchOfInnoSetupsThatIsNotSupported_IsRefusedByName(string argument, string feature)
    {
        Assert.Equal($"{argument}: {feature} is not supported.", Wrong(argument, "Notes.iss"));
        Assert.Equal($"{argument}: {feature} is not supported.", Wrong("Notes.iss", argument));
    }

    [Theory]
    [InlineData("/D", "a name")]
    [InlineData("/D=gold", "a name")]
    [InlineData("--define", "a name")]
    [InlineData("--define==gold", "a name")]
    [InlineData("/O", "a folder")]
    [InlineData("--output-dir", "a folder")]
    [InlineData("--output-dir=", "a folder")]
    [InlineData("/F", "a file name")]
    [InlineData("--output-filename", "a file name")]
    [InlineData("--output-filename= ", "a file name")]
    [InlineData("--write-uninstaller", "a file")]
    [InlineData("--write-uninstaller=", "a file")]
    [InlineData("--signed-uninstaller", "a file")]
    [InlineData("--signed-uninstaller= ", "a file")]
    public void ASwitchWithoutWhatItNeeds_IsNamed(string argument, string needs) =>
        Assert.Equal($"{argument}: this needs {needs} after it.", Wrong(argument, "Notes.iss"));

    [Fact]
    public void NoScript_AndMoreThanOne_AreWrong()
    {
        Assert.Equal("No script is named.", Wrong());
        Assert.Equal("No script is named.", Wrong("/Q", "/DEdition=gold"));
        Assert.Equal("No script is named.", Wrong("  "));
        Assert.Equal("More than one script is named: 'Notes.iss' and 'More Notes.iss'. One is compiled at a time.",
            Wrong("Notes.iss", "/Q", "More Notes.iss"));
    }
}

/// <summary>
/// A run of the command-line compiler (TDD 7.3) with the tests' own program as the setup engine: what it prints and
/// where, what each switch changes, and the exit codes.  The tests run in the folder the tests' program is in, and
/// each script is in a folder of its own in the temporary folder, so every one of them compiles from another folder.
/// </summary>
public class CompilerRunTests
{
    /// <summary>A script that takes its installer's name from a name the command line can define.</summary>
    private const string Defined = """
        #ifndef Edition
        #define Edition "plain"
        #endif

        [Setup]
        AppName=Sample Notes
        AppVersion=2.0.0
        DefaultDirName={autopf}\Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        OutputBaseFilename=Notes-{#Edition}

        [Languages]
        Name: "en"; MessagesFile: "compiler:Default.isl"

        [Files]
        Source: "Files\Notes.txt"; DestDir: "{app}"
        """;

    private sealed record Ran(int ExitCode, string[] Output, string[] Errors);

    private static Ran Run(params string[] arguments) => RunWith(TestInstaller.StandInEngine, cancelled: false, arguments);

    /// <param name="cancelled">The run is cancelled before it starts, as by Ctrl+C.</param>
    private static Ran RunWith(string engine, bool cancelled, params string[] arguments)
    {
        using var output = new StringWriter();
        using var errors = new StringWriter();
        var stopped = cancelled ? new CancellationToken(canceled: true) : TestContext.Current.CancellationToken;
        var exitCode = CompilerRun.Run(arguments, output, errors, engine, TestLanguages.Bundled, stopped);
        return new Ran(exitCode, Lines(output), Lines(errors));
    }

    private static string[] Lines(StringWriter written) =>
        written.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>The script above with the file it installs, in a folder of the test's own.</summary>
    private static TestInstaller WithDefined()
    {
        var test = TestInstaller.Empty();
        test.Write("Defined.iss", Defined);
        test.Write(@"Files\Notes.txt", "Notes\r\n");
        return test;
    }

    private static void NoInstaller(TestInstaller test) =>
        Assert.DoesNotContain(Directory.EnumerateFiles(test.Folder, "*", SearchOption.AllDirectories),
            file => Path.GetExtension(file) is ".exe" or ".tmp");

    [Fact]
    public void AScript_IsCompiled_AndWhatIsPrintedNamesTheInstaller()
    {
        using var test = TestInstaller.Sample();

        var ran = Run(test.Script);

        Assert.Equal(0, ran.ExitCode);
        Assert.Empty(ran.Errors);
        Assert.True(File.Exists(test.SampleInstaller));

        // The script, how far the compressing has got in tenths, each once and in order, and the installer.
        Assert.Equal($"Compiling {test.Script}", ran.Output[0]);
        var progress = ran.Output[1..^1];
        Assert.NotEmpty(progress);
        Assert.All(progress, line => Assert.Matches(@"^Compressing: (10|20|30|40|50|60|70|80|90|100) %$", line));
        Assert.Equal(progress.Distinct(), progress);
        Assert.Equal(progress.OrderBy(line => int.Parse(line.Split(' ')[1])), progress);
        Assert.Equal("Compressing: 100 %", progress[^1]);
        var bytes = new FileInfo(test.SampleInstaller).Length.ToString("N0", CultureInfo.InvariantCulture);
        Assert.Matches($@"^Installer: {Regex.Escape(test.SampleInstaller)} \({bytes} bytes, \d+\.\d s\)$", ran.Output[^1]);
    }

    [Fact]
    public void Quiet_PrintsNothingOfACompileThatWorks_AndQuietProgressItsProgress()
    {
        using var test = TestInstaller.Sample();

        var quiet = Run("/Q", test.Script);
        Assert.Equal(0, quiet.ExitCode);
        Assert.Empty(quiet.Output);
        Assert.Empty(quiet.Errors);
        Assert.True(File.Exists(test.SampleInstaller));

        var progress = Run(test.Script, "--quiet-progress");
        Assert.Equal(0, progress.ExitCode);
        Assert.NotEmpty(progress.Output);
        Assert.All(progress.Output, line => Assert.StartsWith("Compressing: ", line));
        Assert.Empty(progress.Errors);
    }

    [Fact]
    public void AWarning_GoesToTheOutput_AndTheExitCodeIs0()
    {
        // The script has no AppPublisher.
        using var test = WithDefined();
        var script = test.Path("Defined.iss");
        var warning = $"{script}: Warning: [Setup] has no AppPublisher. The installer's version details have no company name.";

        var ran = Run(script);
        Assert.Equal(0, ran.ExitCode);
        Assert.Empty(ran.Errors);
        Assert.Equal(warning, ran.Output[^2]);
        Assert.StartsWith("Installer: ", ran.Output[^1]);

        // Writing the uninstaller has it too: that is the same program with the same details.
        var written = Run("--write-uninstaller=" + test.Path("unins000.exe"), script);
        Assert.Equal(0, written.ExitCode);
        Assert.Empty(written.Errors);
        Assert.Equal(3, written.Output.Length);
        Assert.Equal(warning, written.Output[1]);

        // Quiet leaves it out, and quiet progress too.
        var quiet = Run("/Q", script);
        Assert.Equal(0, quiet.ExitCode);
        Assert.Empty(quiet.Output);
        Assert.Empty(quiet.Errors);
        var progress = Run("/Qp", script);
        Assert.Equal(0, progress.ExitCode);
        Assert.NotEmpty(progress.Output);
        Assert.All(progress.Output, line => Assert.StartsWith("Compressing: ", line));
        Assert.Empty(progress.Errors);
    }

    [Fact]
    public void ADefine_TheOutputFolder_AndTheOutputName_ChangeWhatIsMade()
    {
        using var test = WithDefined();
        var script = test.Path("Defined.iss");

        // As the script has it: its own name for the edition, in Output beside the script.
        Assert.Equal(0, Run("/Q", script).ExitCode);
        Assert.True(File.Exists(test.Path(@"Output\Notes-plain.exe")));

        // A name defined on the command line comes before the script's own.
        Assert.Equal(0, Run("/Q", "/DEdition=gold", script).ExitCode);
        Assert.True(File.Exists(test.Path(@"Output\Notes-gold.exe")));

        // Defined with no value, it is there and empty.
        Assert.Equal(0, Run("/Q", "/DEdition", script).ExitCode);
        Assert.True(File.Exists(test.Path(@"Output\Notes-.exe")));

        // Another folder and another name.  The name is taken as it is, as Inno Setup 6.5.4's compiler takes it.
        var ran = Run("--define=Edition=gold", "/O" + test.Path(@"Built\Installers"), "/FOther Notes.exe", script);
        Assert.Equal(0, ran.ExitCode);
        Assert.True(File.Exists(test.Path(@"Built\Installers\Other Notes.exe.exe")));
        Assert.StartsWith($@"Installer: {test.Path(@"Built\Installers\Other Notes.exe.exe")} (", ran.Output[^1]);
        Assert.Equal(3, Directory.GetFiles(test.Path("Output")).Length);
    }

    [Fact]
    public void AScriptThatDoesNotCompile_HasEveryErrorWithItsFileAndLine_AndExitCode2()
    {
        using var test = WithDefined();
        var script = test.Write("Wrong.iss", Defined
            .Replace("AppVersion=2.0.0", "AppVersion=2.0.0\r\nNoSuchDirective=1")
            .Replace(@"Files\Notes.txt", @"Files\Missing.txt"));
        var directive = Array.IndexOf(File.ReadAllLines(script), "NoSuchDirective=1") + 1;
        var source = Array.FindIndex(File.ReadAllLines(script), line => line.Contains("Missing.txt")) + 1;

        var ran = Run(script);

        // The unknown directive stops the reader, so its error is the one there is.
        Assert.Equal(2, ran.ExitCode);
        Assert.Equal([$"Compiling {script}"], ran.Output);
        Assert.Equal(2, ran.Errors.Length);
        Assert.StartsWith($"{script}({directive}): ", ran.Errors[0]);
        Assert.Contains("NoSuchDirective", ran.Errors[0]);
        Assert.Equal("1 error. No installer is made.", ran.Errors[1]);
        NoInstaller(test);

        // With the directive gone the compiler finds the rest, each with its line, and quiet still prints them.
        File.WriteAllText(script, File.ReadAllText(script).Replace("NoSuchDirective=1", "; nothing")
            .Replace("OutputBaseFilename=Notes-{#Edition}", @"OutputBaseFilename=Notes\{#Edition}"));
        var name = Array.FindIndex(File.ReadAllLines(script), line => line.StartsWith("OutputBaseFilename")) + 1;

        var quiet = Run("/Q", script);

        Assert.Equal(2, quiet.ExitCode);
        Assert.Empty(quiet.Output);
        Assert.Equal(3, quiet.Errors.Length);
        Assert.Contains(quiet.Errors, line => line.StartsWith($"{script}({name}): OutputBaseFilename"));
        Assert.Contains(quiet.Errors, line => line.StartsWith($"{script}({source}): Source"));
        Assert.Equal("2 errors. No installer is made.", quiet.Errors[^1]);
        NoInstaller(test);
    }

    /// <summary>Inno Setup 6.5.4's compiler gives 2 for a script that isn't there, and so does this one.</summary>
    [Fact]
    public void AScriptThatIsNotThere_IsAnErrorWithExitCode2()
    {
        using var test = TestInstaller.Empty();
        var script = test.Path("Nothing.iss");

        var ran = Run(script);

        Assert.Equal(2, ran.ExitCode);
        Assert.Equal([$"{script}: The script was not found.", "1 error. No installer is made."], ran.Errors);
    }

    [Theory]
    [InlineData("/Zzz", "/Zzz: this switch is not known.")]
    [InlineData("/Sbyparam=$p", "/Sbyparam=$p: a sign tool is not supported.")]
    [InlineData("/O", "/O: this needs a folder after it.")]
    public void ACommandLineThatCannotBeUsed_IsExitCode1_AndNothingIsCompiled(string argument, string wrong)
    {
        using var test = TestInstaller.Sample();

        var ran = Run(argument, test.Script);

        Assert.Equal(1, ran.ExitCode);
        Assert.Empty(ran.Output);
        Assert.Equal([wrong, "mic /? lists the switches."], ran.Errors);
        NoInstaller(test);
    }

    [Fact]
    public void NoScript_IsExitCode1()
    {
        var ran = Run();

        Assert.Equal(1, ran.ExitCode);
        Assert.Empty(ran.Output);
        Assert.Equal(["No script is named.", "mic /? lists the switches."], ran.Errors);
    }

    [Fact]
    public void Help_PrintsEverySwitch_AndCompilesNothing()
    {
        using var test = TestInstaller.Sample();

        var ran = Run("/?", test.Script);

        Assert.Equal(0, ran.ExitCode);
        Assert.Empty(ran.Errors);
        NoInstaller(test);

        var usage = string.Join('\n', ran.Output);
        foreach (var form in (string[])["/D<name>[=<value>]", "/O<folder>", "/F<name>", "/Q ", "/Qp ", "/? ", "--define=", "--output-dir=", "--output-filename=", "--quiet ", "--quiet-progress", "--help", "--write-uninstaller=<file>", "--signed-uninstaller=<file>", "Exit codes: 0", "1 the command line", "2 the script"])
            Assert.Contains(form, usage);
    }

    [Fact]
    public void WithoutTheSetupEngine_NothingIsCompiled_AndTheExitCodeIs1()
    {
        using var test = TestInstaller.Sample();
        var engine = test.Path(@"Compiler\multifariousInstaller.Engine.exe");

        var ran = RunWith(engine, cancelled: false, test.Script);

        Assert.Equal(1, ran.ExitCode);
        Assert.Empty(ran.Output);
        Assert.Equal([$"The setup engine, multifariousInstaller.Engine.exe, is not beside this program in {test.Path("Compiler")}. Every installer is made from it."], ran.Errors);
        NoInstaller(test);
    }

    [Fact]
    public void ACompileThatIsCancelled_LeavesNoInstaller_AndTheExitCodeIs2()
    {
        using var test = TestInstaller.Sample();

        var ran = RunWith(TestInstaller.StandInEngine, cancelled: true, "/Q", test.Script);

        Assert.Equal(2, ran.ExitCode);
        Assert.Empty(ran.Output);
        Assert.Equal(["Cancelled. No installer is made."], ran.Errors);
        NoInstaller(test);

        var uninstaller = RunWith(TestInstaller.StandInEngine, cancelled: true, "/Q", "--write-uninstaller=" + test.Path("unins000.exe"), test.Script);

        Assert.Equal(2, uninstaller.ExitCode);
        Assert.Equal(["Cancelled. No uninstaller is written."], uninstaller.Errors);
        NoInstaller(test);
    }

    [Fact]
    public void AnUninstaller_IsWritten_Signed_AndUsed_InTwoRuns()
    {
        using var test = TestInstaller.Sample();
        var file = test.Path(@"Signing\unins000.exe");

        var written = Run("--write-uninstaller=" + file, test.Script);
        Assert.Equal(0, written.ExitCode);
        Assert.Empty(written.Errors);
        Assert.Equal(2, written.Output.Length);
        Assert.Equal($"Compiling {test.Script}", written.Output[0]);
        var bytes = new FileInfo(file).Length.ToString("N0", CultureInfo.InvariantCulture);
        Assert.Matches($@"^Uninstaller: {Regex.Escape(file)} \({bytes} bytes, \d+\.\d s\)$", written.Output[1]);
        Assert.False(File.Exists(test.SampleInstaller));

        // Not signed yet: an error about the file, which has no line, and no installer.
        var unsigned = Run("--signed-uninstaller=" + file, test.Script);
        Assert.Equal(2, unsigned.ExitCode);
        Assert.Equal([$"{file}: The uninstaller has no signature. Sign it, then make the installer with it.", "1 error. No installer is made."], unsigned.Errors);
        Assert.False(File.Exists(test.SampleInstaller));

        TestSignature.SignFile(file);
        var made = Run("/Q", "--signed-uninstaller=" + file, test.Script);
        Assert.Equal(0, made.ExitCode);
        Assert.Empty(made.Output);
        Assert.Empty(made.Errors);
        Assert.True(File.Exists(test.SampleInstaller));
    }

    [Fact]
    public void AnUninstaller_ThatIsNotWritten_HasItsErrors_AndExitCode2()
    {
        using var test = WithDefined();
        File.Delete(test.Path(@"Files\Notes.txt"));

        var ran = Run("/Q", "--write-uninstaller=" + test.Path("unins000.exe"), test.Path("Defined.iss"));

        Assert.Equal(2, ran.ExitCode);
        Assert.Equal(2, ran.Errors.Length);
        Assert.Equal("1 error. No uninstaller is written.", ran.Errors[1]);
        NoInstaller(test);
    }
}

/// <summary>
/// The published command-line compiler, <c>mic.exe</c>, with the setup engine and the message files beside it
/// (TDD 7.3).  <c>MFI_COMPILER</c> names it; it takes a NativeAOT build to make, and without the variable the test is
/// skipped.  It is run as a build tool runs it: from another folder, with what it prints read from its two outputs.
/// </summary>
public class PublishedCompilerTests
{
    private const string Variable = "MFI_COMPILER";

    private sealed record Ran(int ExitCode, string[] Output, string[] Errors);

    [Fact]
    public void ThePublishedCompiler_CompilesFromAnotherFolder_WithItsSwitchesAndExitCodes()
    {
        var compiler = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(compiler), $"{Variable} is not set.");
        Assert.True(File.Exists(compiler), $"{Variable} names '{compiler}', which is not there.");
        var beside = Path.GetDirectoryName(Path.GetFullPath(compiler!))!;
        Assert.True(File.Exists(Path.Combine(beside, CompilerRun.EngineName)), "The setup engine is not beside the compiler.");
        Assert.True(File.Exists(Path.Combine(beside, "Default.isl")), "Default.isl is not beside the compiler.");

        // The licences are published with it (TDD 11), and neither program holds the full path of its debug file,
        // which has the folder names of the computer it was built on (TDD 13).
        Assert.All(["LICENSE", "ThirdPartyNotices.txt", @"DotNet\LICENSE.TXT", @"DotNet\THIRD-PARTY-NOTICES.TXT"],
            file => Assert.True(File.Exists(Path.Combine(beside, file)), $"{file} is not beside the compiler."));
        Assert.All([compiler!, Path.Combine(beside, CompilerRun.EngineName)], program =>
        {
            var text = System.Text.Encoding.Latin1.GetString(File.ReadAllBytes(program));
            Assert.Contains($"{Path.GetFileNameWithoutExtension(program)}.pdb", text);
            Assert.DoesNotMatch(@"[A-Za-z]:\\[^\x00-\x1f""<>|]*\.pdb", text);
        });

        using var test = TestInstaller.Sample();
        var elsewhere = Directory.CreateDirectory(test.Path("Elsewhere")).FullName;

        // The script alone: what it names is found from its own folder, and the installer is the real engine with
        // its data, which the engine reads back.
        var plain = Start(compiler!, elsewhere, test.Script);
        Assert.Equal(0, plain.ExitCode);
        Assert.Empty(plain.Errors);
        Assert.Equal($"Compiling {test.Script}", plain.Output[0]);
        Assert.StartsWith($"Installer: {test.SampleInstaller} (", plain.Output[^1]);
        Assert.Equal(0, Start(test.SampleInstaller, elsewhere, "/CHECK").ExitCode);
        Assert.Equal("Sample Notes Setup", FileVersionInfo.GetVersionInfo(test.SampleInstaller).FileDescription);

        // A script named without its folder is in the folder the compiler was started in, and so is an output
        // folder that is not a full path, as with Inno Setup 6.5.4's compiler.
        File.Delete(test.SampleInstaller);
        var relative = Start(compiler!, test.Folder, "/Q", @"/OElsewhere\Built", "/FNamed", "Compile.iss");
        Assert.Equal(0, relative.ExitCode);
        Assert.Empty(relative.Output);
        Assert.Empty(relative.Errors);
        Assert.True(File.Exists(Path.Combine(elsewhere, @"Built\Named.exe")));
        Assert.False(File.Exists(test.SampleInstaller));

        // The uninstaller written to be signed, then the installer made with it, each file named from the folder the
        // compiler was started in.  The engine reads the installer's data back with the signature in it.
        var written = Start(compiler!, elsewhere, @"--write-uninstaller=Signing\unins000.exe", test.Script);
        Assert.Equal(0, written.ExitCode);
        var uninstaller = Path.Combine(elsewhere, @"Signing\unins000.exe");
        Assert.StartsWith($"Uninstaller: {uninstaller} (", written.Output[^1]);
        Assert.Equal(0, Start(uninstaller, elsewhere, "/CHECK").ExitCode);
        TestSignature.SignFile(uninstaller);
        Assert.Equal(0, Start(compiler!, elsewhere, "/Q", "/O.", "/FWithSigned", @"--signed-uninstaller=Signing\unins000.exe", test.Script).ExitCode);
        Assert.Equal(0, Start(Path.Combine(elsewhere, "WithSigned.exe"), elsewhere, "/CHECK").ExitCode);

        // A script that doesn't compile: its error on the error output, with its file and line.
        var wrong = test.Write("Wrong.iss", File.ReadAllText(test.Script).Replace("AppVersion=1.2.3", "NoSuchDirective=1"));
        var line = Array.IndexOf(File.ReadAllLines(wrong), "NoSuchDirective=1") + 1;
        var failed = Start(compiler!, elsewhere, wrong);
        Assert.Equal(2, failed.ExitCode);
        Assert.Equal([$"Compiling {wrong}"], failed.Output);
        Assert.StartsWith($"{wrong}({line}): ", failed.Errors[0]);
        Assert.Equal("1 error. No installer is made.", failed.Errors[^1]);

        // A command line that can't be used, and the switches.
        var unknown = Start(compiler!, elsewhere, "/Zzz", test.Script);
        Assert.Equal(1, unknown.ExitCode);
        Assert.Equal(["/Zzz: this switch is not known.", "mic /? lists the switches."], unknown.Errors);

        var help = Start(compiler!, elsewhere, "/?");
        Assert.Equal(0, help.ExitCode);
        Assert.StartsWith("Usage:  mic [switches] script.iss", help.Output[0]);
    }

    /// <summary>Runs a program in a folder with its arguments as a list, and reads its two outputs as UTF-8.</summary>
    private static Ran Start(string program, string folder, params string[] arguments)
    {
        var start = new ProcessStartInfo(program)
        {
            WorkingDirectory = folder,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start)!;
        var errors = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return new Ran(process.ExitCode, Lines(output), Lines(errors.GetAwaiter().GetResult()));
    }

    private static string[] Lines(string written) =>
        written.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);
}
