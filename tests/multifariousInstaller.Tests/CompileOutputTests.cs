using System.Globalization;
using System.Text.RegularExpressions;
using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Tests;

/// <summary>
/// A compile with its output (TDD 7.3): the lines the command-line compiler prints and the application shows, what
/// each line is, the script error an error's line is for, and how the compile ended.  Each script is in a folder of
/// its own in the temporary folder, and the tests' own program stands in for the setup engine.
/// </summary>
public class CompileOutputTests
{
    /// <summary>A script with three things wrong: nothing for the version, a file that isn't there, and, in a file it
    /// includes, a source that matches nothing.</summary>
    private const string Wrong = """
        [Setup]
        AppName=Sample Notes
        DefaultDirName={autopf}\Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible

        [Languages]
        Name: "en"; MessagesFile: "compiler:Default.isl"

        [Files]
        #include "Parts\Shared.iss"
        Source: "Files\Missing.txt"; DestDir: "{app}"
        """;

    private const string Shared = """
        ; Files more than one script installs.
        Source: "Shared\*.dll"; DestDir: "{app}"
        """;

    private sealed record Ran(CompileRun Run, IReadOnlyList<OutputLine> Lines);

    private static Ran Run(string script, string? engine = null, IProgress<CompileProgress>? progress = null,
        CancellationToken? cancelled = null)
    {
        var lines = new List<OutputLine>();
        var request = new CompileRequest(script, engine ?? TestInstaller.StandInEngine) { CompilerFolder = TestLanguages.Bundled };
        var run = CompileOutput.Run(request, line =>
        {
            lock (lines) lines.Add(line);
        }, progress, cancelled ?? TestContext.Current.CancellationToken);
        return new Ran(run, lines);
    }

    private static void NoInstaller(TestInstaller test) =>
        Assert.DoesNotContain(Directory.EnumerateFiles(test.Folder, "*", SearchOption.AllDirectories),
            file => Path.GetExtension(file) is ".exe" or ".tmp");

    [Fact]
    public void ACompileThatWorks_GivesTheScript_TheTenths_AndTheInstaller()
    {
        using var test = TestInstaller.Sample();
        var progress = new TestProgress();

        var ran = Run(test.Script, progress: progress);

        Assert.Equal(CompileEnd.Made, ran.Run.End);
        Assert.Equal(test.SampleInstaller, ran.Run.Installer);
        Assert.Empty(ran.Run.Errors);
        Assert.True(File.Exists(test.SampleInstaller));

        // The script first, the installer last, and nothing a command-line compiler writes to its error output.
        Assert.Equal(new OutputLine(OutputKind.Compiling, $"Compiling {test.Script}"), ran.Lines[0]);
        Assert.Equal(OutputKind.Installer, ran.Lines[^1].Kind);
        var bytes = new FileInfo(test.SampleInstaller).Length.ToString("N0", CultureInfo.InvariantCulture);
        Assert.Matches($@"^Installer: {Regex.Escape(test.SampleInstaller)} \({bytes} bytes, \d+\.\d s\)$", ran.Lines[^1].Text);
        Assert.DoesNotContain(ran.Lines, line => line.IsProblem);
        Assert.All(ran.Lines, line => Assert.Null(line.Error));

        // Between them, how far the compressing has got: a tenth at most once, in order, ending with the whole.
        var tenths = ran.Lines.Skip(1).SkipLast(1).ToList();
        Assert.NotEmpty(tenths);
        Assert.All(tenths, line => Assert.Equal(OutputKind.Progress, line.Kind));
        Assert.All(tenths, line => Assert.Matches(@"^Compressing: (10|20|30|40|50|60|70|80|90|100) %$", line.Text));
        var texts = tenths.Select(line => line.Text).ToList();
        Assert.Equal(texts.Distinct(), texts);
        Assert.Equal(texts.OrderBy(text => int.Parse(text.Split(' ')[1], CultureInfo.InvariantCulture)), texts);
        Assert.Equal("Compressing: 100 %", texts[^1]);

        // Every report of the compiler's is passed on, which is what a progress bar is drawn from.
        Assert.NotEmpty(progress.Reports);
        Assert.Equal(1.0, progress.Reports.Max(report => report.Fraction));
    }

    [Fact]
    public void AWarning_ComesJustBeforeTheInstaller_AndCarriesItsPlace()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Sample.iss", """
            [Setup]
            AppName=Sample Notes
            AppVersion=1.2.3
            AppPublisher=
            DefaultDirName={autopf}\Sample Notes
            ArchitecturesInstallIn64BitMode=x64compatible
            """);

        var ran = Run(script);

        Assert.Equal(CompileEnd.Made, ran.Run.End);
        Assert.Empty(ran.Run.Errors);
        var warning = Assert.Single(ran.Run.Warnings);
        Assert.Equal(new OutputLine(OutputKind.Warning, $"{script}(4): Warning: {warning.Message}", warning), ran.Lines[^2]);
        Assert.Equal(OutputKind.Installer, ran.Lines[^1].Kind);
        Assert.DoesNotContain(ran.Lines, line => line.IsProblem);
    }

    [Fact]
    public void AWarning_IsGivenBesideErrors_AndNotCountedWithThem()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Wrong.iss", Wrong);
        test.Write(@"Parts\Shared.iss", Shared);

        var ran = Run(script);

        var warning = Assert.Single(ran.Run.Warnings);
        Assert.Equal(new OutputLine(OutputKind.Warning, $"{script}: Warning: {warning.Message}", warning), ran.Lines[1]);
        Assert.DoesNotContain(warning, ran.Run.Errors);
        Assert.Equal("3 errors. No installer is made.", ran.Lines[^1].Text);
    }

    [Fact]
    public void AScriptThatDoesNotCompile_GivesEachErrorWithItsFileAndLine_AndHowMany()
    {
        using var test = TestInstaller.Empty();
        var script = test.Write("Wrong.iss", Wrong);
        var shared = test.Write(@"Parts\Shared.iss", Shared);

        var ran = Run(script);

        Assert.Equal(CompileEnd.NotCompiled, ran.Run.End);
        Assert.Null(ran.Run.Installer);
        Assert.Equal(3, ran.Run.Errors.Count);
        NoInstaller(test);

        // The script, its warning, a line to an error, and how many.
        Assert.Equal(OutputKind.Compiling, ran.Lines[0].Kind);
        Assert.Equal(OutputKind.Warning, ran.Lines[1].Kind);
        var errors = ran.Lines.Skip(2).SkipLast(1).ToList();
        Assert.Equal(3, errors.Count);
        Assert.All(errors, line => Assert.Equal(OutputKind.Error, line.Kind));
        Assert.All(errors, line => Assert.True(line.IsProblem));
        Assert.Equal(new OutputLine(OutputKind.Problem, "3 errors. No installer is made."), ran.Lines[^1]);

        // Each line is its error as text, and carries the error: the file's full path and the line, which is how the
        // application goes to it.
        Assert.All(errors, line => Assert.Equal(line.Error!.ToString(), line.Text));
        Assert.Equal(ran.Run.Errors, errors.Select(line => line.Error!));

        // An error about the script as a whole has no line.
        var whole = Assert.Single(errors, line => line.Error!.Origin.Line == 0).Error!;
        Assert.Equal(script, whole.Origin.File);
        Assert.Equal($"{script}: {whole.Message}", whole.ToString());

        // One in the script, and one in the file it includes, each at its own line of its own file.
        var inScript = Assert.Single(errors, line => line.Error!.Origin.File == script && line.Error.Origin.Line > 0);
        Assert.Equal(11, inScript.Error!.Origin.Line);
        Assert.StartsWith($"{script}(11): ", inScript.Text);
        var included = Assert.Single(errors, line => line.Error!.Origin.File == shared);
        Assert.Equal(2, included.Error!.Origin.Line);
        Assert.StartsWith($"{shared}(2): ", included.Text);
    }

    [Fact]
    public void OneError_IsCountedAsOne()
    {
        using var test = TestInstaller.Empty();

        var ran = Run(test.Path("NotThere.iss"));

        Assert.Equal(CompileEnd.NotCompiled, ran.Run.End);
        Assert.Single(ran.Run.Errors);
        Assert.Equal(OutputKind.Error, ran.Lines[^2].Kind);
        Assert.Equal(new OutputLine(OutputKind.Problem, "1 error. No installer is made."), ran.Lines[^1]);
    }

    [Fact]
    public void ACompileThatIsStopped_GivesOneLineForIt_AndLeavesNoInstaller()
    {
        using var test = TestInstaller.Sample();
        using var cancel = new CancellationTokenSource();

        // Stopped once the compressing has begun, as the Stop button does.
        var ran = Run(test.Script, progress: new TestProgress(report =>
        {
            if (report.Done > 0) cancel.Cancel();
        }), cancelled: cancel.Token);

        Assert.Equal(CompileEnd.Cancelled, ran.Run.End);
        Assert.Null(ran.Run.Installer);
        Assert.Empty(ran.Run.Errors);
        Assert.Equal(OutputKind.Compiling, ran.Lines[0].Kind);
        Assert.Equal(new OutputLine(OutputKind.Problem, "Cancelled. No installer is made."), ran.Lines[^1]);
        Assert.DoesNotContain(ran.Lines, line => line.Kind is OutputKind.Installer or OutputKind.Error);
        NoInstaller(test);
    }

    [Fact]
    public void WithoutTheSetupEngine_NothingIsCompiled_AndOneLineNamesIt()
    {
        using var test = TestInstaller.Sample();
        var engine = test.Path(SetupCompiler.EngineName);

        var ran = Run(test.Script, engine);

        Assert.Equal(CompileEnd.NoEngine, ran.Run.End);
        Assert.Null(ran.Run.Installer);
        var line = Assert.Single(ran.Lines);
        Assert.Equal(OutputKind.Problem, line.Kind);
        Assert.True(line.IsProblem);
        Assert.Contains(SetupCompiler.EngineName, line.Text);
        Assert.Contains(test.Folder, line.Text);
        NoInstaller(test);
    }

    [Fact]
    public void ACompilerThatFails_GivesOneLineWithTheReason_AndLeavesNoInstaller()
    {
        using var test = TestInstaller.Sample();

        // What the compiler can't report as a script's error: here, whatever takes its progress fails.
        var ran = Run(test.Script, progress: new TestProgress(_ => throw new InvalidOperationException("The bar broke.")));

        Assert.Equal(CompileEnd.Failed, ran.Run.End);
        Assert.Null(ran.Run.Installer);
        Assert.Empty(ran.Run.Errors);
        Assert.Equal(OutputKind.Problem, ran.Lines[^1].Kind);
        Assert.StartsWith("The compiler failed. ", ran.Lines[^1].Text);
        Assert.Contains("The bar broke.", ran.Lines[^1].Text);
        Assert.DoesNotContain(ran.Lines, line => line.Kind == OutputKind.Installer);
        NoInstaller(test);
    }

    [Theory]
    [InlineData(OutputKind.Compiling, false)]
    [InlineData(OutputKind.Progress, false)]
    [InlineData(OutputKind.Installer, false)]
    [InlineData(OutputKind.Uninstaller, false)]
    [InlineData(OutputKind.Warning, false)]
    [InlineData(OutputKind.Error, true)]
    [InlineData(OutputKind.Problem, true)]
    public void ErrorsAndProblems_AreWhatACommandLineCompilerWritesToItsErrorOutput(OutputKind kind, bool problem) =>
        Assert.Equal(problem, new OutputLine(kind, "").IsProblem);
}
