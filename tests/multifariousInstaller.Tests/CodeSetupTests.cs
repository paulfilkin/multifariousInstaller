using MultifariousInstaller.Setup.Code;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// A script's code in setup and in the uninstaller (TDD 4.6): which events are called and when, what a
/// <c>Check</c> decides, what code that fails does to an installation, and what the code has of the computer.  The
/// order of events is the one an installer Inno Setup made keeps (checked 31 December 2026).  Each installation is
/// in the test's own places.
/// </summary>
public class CodeSetupTests
{
    private static SetupCommandLine Line(string switches) =>
        SetupCommandLine.Parse(switches.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A script's code joined to a test's installation as the engine joins it, with what it showed, asked
    /// and started kept.  No program is started, and nothing waits.</summary>
    private sealed class Joined(TestInstallation test, string switches, bool boxes = true)
    {
        public TestInstallation Test { get; } = test;

        public SetupCommandLine Line { get; } = CodeSetupTests.Line(switches);

        public SetupLog Log { get; } = SetupLog.Kept();

        /// <summary>Whether a failure in the code is shown: not with <c>/SUPPRESSMSGBOXES</c>.</summary>
        public bool ShowsFailures { get; } = boxes;

        public List<string> Shown { get; } = [];

        public List<(string Text, int Buttons)> Boxes { get; } = [];

        /// <summary>Windows' number for the button <c>MsgBox</c> is answered with: Yes, left alone.</summary>
        public int Answer { get; set; } = 6;

        public List<string> Executed { get; } = [];

        public int Ask(string text, int buttons)
        {
            Boxes.Add((text, buttons));
            return Answer;
        }

        public SetupCode? Quiet(SetupCode? code)
        {
            if (code is null) return null;

            code.Host.Sleep = _ => { };
            code.Host.Exec = (string file, string parameters, string folder, int show, bool wait, out int exitCode) =>
            {
                Executed.Add($"{Path.GetFileName(file)} {parameters}".Trim());
                exitCode = 3;
                return true;
            };
            return code;
        }

        /// <summary>The script's code for setup.</summary>
        public SetupCode? Setup() =>
            Quiet(SetupStart.Code(Test.Package.Script, Test.Places, Test.Language(), Line, Test.SetupProgram, Log, Ask, ShowsFailures ? Shown.Add : null));

        /// <summary>The log's lines without their times, with the installation folder as &lt;app&gt;.</summary>
        public List<string> Lines(string appFolder)
        {
            var path = Log.Save(Test.Files.Folder, SetupLog.Setup);
            Assert.NotNull(path);
            Log.Dispose();
            return [.. File.ReadAllLines(path).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..].Replace(appFolder, "<app>"))];
        }

        /// <summary>The lines the code's events and the code itself wrote, without the mark they start with.</summary>
        public List<string> CodeLines(string appFolder) =>
            [.. Lines(appFolder).Where(line => line.StartsWith("[Code] ", StringComparison.Ordinal)).Select(line => line[7..])];
    }

    /// <summary>Shows nothing and asks nothing: the installation runs where it stands.</summary>
    private sealed class QuietUi : ISilentUi
    {
        public List<string> Told { get; } = [];

        public TestEvents Events { get; } = new();

        public void Tell(string text, bool error) => Told.Add(text);

        public bool Ask(string text, string title) => true;

        public InstallResult Install(Func<IInstallEvents, CancellationToken, InstallResult> installation) =>
            installation(Events, TestContext.Current.CancellationToken);
    }

    /// <summary>A silent installation with the script's code, in the order the engine keeps: the code is told that
    /// setup starts, setup runs, and the code is told that it ends, however it ends.</summary>
    private static int Silent(Joined joined)
    {
        var test = joined.Test;
        var code = joined.Setup();
        try
        {
            if (code is not null && !code.InitializeSetup()) return SetupExit.NotStarted;

            var appId = UninstallEntry.AppId(test.Package.Script, new SetupConstants(test.Places, test.Language(), joined.Line.Parameters));
            var what = new SilentInstallation(test.Package, test.Places, test.Language(), UninstallEntry.Read(test.Places, appId), joined.Line, test.SetupProgram)
            {
                Code = code,
                Change = request => request with
                {
                    RetryDelay = TimeSpan.Zero,
                    Start = program =>
                    {
                        test.Started.Add(program);
                        return new ProgramStart(true, program.NoWait ? null : 0);
                    },
                },
            };
            return SilentSetup.Run(what, new QuietUi(), joined.Log);
        }
        finally
        {
            code?.DeinitializeSetup();
        }
    }

    /// <summary>An installation as the wizard asks for it once its pages are done, with the script's code given
    /// the choices: the script's own folders, and the tasks named.</summary>
    private static InstallResult Install(Joined joined, SetupCode? code, bool silent = false, params string[] tasks)
    {
        var test = joined.Test;
        if (code is not null)
        {
            code.Host.Expand = text => new SetupConstants(test.Places, test.Language(), joined.Line.Parameters) { AppFolder = test.AppFolder, GroupName = "Sample Notes" }.Expand(text);
            code.Host.SelectTasks = _ => { };
            code.Host.IsTaskSelected = task => tasks.Contains(task, StringComparer.OrdinalIgnoreCase);
        }

        return test.Install(test.Request(tasks) with { Code = code, Silent = silent, Log = joined.Log.Line });
    }

    /// <summary>The uninstaller's part, in the order the engine keeps: the code is told it starts, which can stop
    /// it; the installation is removed, with the code told of each step; the uninstaller's own files go last.</summary>
    private static (int Exit, UninstallResult? Result) Uninstall(Joined joined, string appFolder)
    {
        var record = UninstallRecord.Read(Path.Combine(appFolder, Installer.RecordName));
        Assert.True(record is not null, "The installation has no record.");

        var code = joined.Quiet(SetupStart.UninstallCode(record!, joined.Test.Places, joined.Line, Path.Combine(appFolder, Installer.UninstallerName),
            joined.Log, joined.Ask, joined.ShowsFailures ? joined.Shown.Add : null));
        if (code is not null && !code.InitializeUninstall()) return (UninstallExit.NotStarted, null);

        var result = Uninstaller.Run(record!, joined.Test.Places, progress: null, joined.Log.Line, code);
        if (result.StoppedByCode) return (UninstallExit.NotStarted, result);

        Uninstaller.Finish(record!);
        return (UninstallExit.Uninstalled, result);
    }

    private static string SampleFolder(TestInstallation test) => Path.Combine(test.Places.Place("userpf"), "Sample Notes Code");

    private const string Files = """

        [Files]
        Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion

        """;

    // The sample script

    [Fact]
    public void TheSample_IsReadAndChecked_AndHasEveryEventFunctionConstantAndType()
    {
        var script = ScriptReader.Read(Path.Combine(TestScript.Samples, "Code.iss")).Script!;
        var read = ScriptCode.Read(script);
        Assert.True(read.Program is not null, string.Join(Environment.NewLine, read.Errors));
        Assert.Equal(["RemoveNotes", "NotesStay"], read.CustomMessageUses.Select(use => use.Name));

        // A name added to the interpreter is one the sample uses, as a directive added to the reader is.
        var errors = new List<ScriptError>();
        var words = CodeLexer.Read(script.Code, errors).Where(token => token.Kind == TokenKind.Name).Select(token => token.Text)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var names = CodeSupport.Functions.Keys.Concat(CodeSupport.Constants.Keys).Concat(CodeSupport.Events.Keys).Concat(CodeSupport.Types.Keys);

        Assert.Equal([], names.Where(name => !words.Contains(name)).ToList());

        // An import, a loop left with Break, and a message box whose second button is the default.
        Assert.Contains(script.Code, line => line.Text.Contains("external 'OpenMutexW@kernel32.dll stdcall'"));
        Assert.Contains(script.Code, line => line.Text.Trim() == "Break;");
        Assert.Contains(script.Code, line => line.Text.Contains("MB_YESNO or MB_DEFBUTTON2"));
    }

    [Fact]
    public void ASilentInstallationOfTheSample_CallsEachEventInInnoSetupsOrder()
    {
        using var test = TestInstallation.Sample("Code");
        var joined = new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES /TIPS=yes", boxes: false);
        var app = SampleFolder(test);

        Assert.Equal(SetupExit.Installed, Silent(joined));

        Assert.Equal(
        [
            "Log: Switches: 3, the first /VERYSILENT",
            @"Log: Texts: NOTES notes 96 26 1 C:\Example_Works\Notes.txt",
            "Log: No earlier installation",
            "InitializeSetup gave True",
            "CurPageChanged(1)",
            "Log: Page: Welcome",
            "CurPageChanged(6)",
            "Log: Page: Select Destination Location",
            "CurPageChanged(8)",
            "Log: Page: Select Start Menu Folder",
            "CurPageChanged(9)",
            "Log: Page: Select Additional Tasks",
            "CurPageChanged(10)",
            "Log: Page: Ready to Install",
            "Log: Tasks: desktopicon not ticked, startup not ticked, tips ticked",
            "CurPageChanged(11)",
            "Log: Page: Preparing to Install",
            "CurPageChanged(12)",
            "Log: Page: Installing",
            "CurStepChanged(ssInstall)",
            "Check WasOpen gave False",
            "CurStepChanged(ssPostInstall)",
            "Exec ran cmd.exe /C exit 3: exit code 3",
            "Log: The command gave 3",
            "CurPageChanged(14)",
            "Log: Page: Finished",
            "CurStepChanged(ssDone)",
            "Log: Pages shown: 8",
            "DeinitializeSetup",
            "Log: The program was not open when setup started",
        ], joined.CodeLines(app).Select(line => line.Replace(Path.Combine(test.Places.Place("sys"), "cmd.exe"), "cmd.exe")));

        // What the code ticked is what was installed, and no program was started.
        using (var key = test.Key(@"Software\Example Works\Sample Notes Code")) Assert.Equal(["InstallFolder", "Tips"], key.GetValueNames().Order());
        Assert.True(File.Exists(Path.Combine(app, "Notes.txt")));
        Assert.Empty(test.Started);
        Assert.Equal(["cmd.exe /C exit 3"], joined.Executed);
        Assert.Empty(joined.Boxes);
    }

    [Fact]
    public void InitializeSetupGivingFalse_EndsSetupWithExitCode1_AndDeinitializeSetupIsStillCalled()
    {
        using var test = TestInstallation.Sample("Code");
        var joined = new Joined(test, "/VERYSILENT /REFUSE=yes");

        Assert.Equal(SetupExit.NotStarted, Silent(joined));

        var lines = joined.CodeLines(SampleFolder(test));
        Assert.Equal(["InitializeSetup gave False", "DeinitializeSetup", "Log: The program was not open when setup started"], lines[^3..]);
        Assert.Empty(test.Paths());

        // Nothing is shown for it, as nothing is by an installer Inno Setup made.
        Assert.Empty(joined.Shown);
    }

    [Fact]
    public void TheSamplesUninstaller_RunsItsEvents_AndAsksItsQuestionWithTheSecondButtonTheDefault()
    {
        using var test = TestInstallation.Sample("Code");
        var app = SampleFolder(test);
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false)));
        Directory.CreateDirectory(Path.Combine(app, "Written"));
        File.WriteAllText(Path.Combine(app, @"Written\Mine.txt"), "mine");

        // The record has the code, the script's own messages and the Start menu folder's name.
        var record = UninstallRecord.Read(Path.Combine(app, Installer.RecordName))!;
        Assert.Equal(test.Package.Script.Code, record.Code);
        Assert.Equal("Remove the notes you have written too?", record.Language.CustomMessages["RemoveNotes"]);
        Assert.Equal("Sample Notes Code", record.GroupName);

        // Answered No: the notes stay, and so does the folder they are in.
        var joined = new Joined(test, "") { Answer = 7 };
        Assert.Equal(UninstallExit.Uninstalled, Uninstall(joined, app).Exit);

        Assert.Equal(("Remove the notes you have written too?\r\n\r\nThey are in the folder Written, which stays if you answer No.", 0x104), Assert.Single(joined.Boxes));
        Assert.Equal(
        [
            "InitializeUninstall gave True",
            "CurUninstallStepChanged(usAppMutexCheck)",
            "CurUninstallStepChanged(usUninstall)",
            "MsgBox: Remove the notes you have written too? They are in the folder Written, which stays if you answer No.",
            "MsgBox answered with button 7",
            "CurUninstallStepChanged(usPostUninstall)",
            "Log: The notes have gone",
            "CurUninstallStepChanged(usDone)",
        ], joined.CodeLines(app));
        Assert.Equal(["Sample Notes Code", @"Sample Notes Code\Written", @"Sample Notes Code\Written\Mine.txt"],
            Directory.EnumerateFileSystemEntries(test.Places.Place("userpf"), "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(test.Places.Place("userpf"), path)).Order());
    }

    [Fact]
    public void TheSamplesUninstaller_RemovesTheNotes_WhenTheQuestionIsAnsweredYes_AndAsksNothingSilently()
    {
        using var test = TestInstallation.Sample("Code");
        var app = SampleFolder(test);

        // Silently: nothing is asked, and the notes stay.
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false)));
        Directory.CreateDirectory(Path.Combine(app, "Written"));
        var silent = new Joined(test, "/VERYSILENT");
        Assert.Equal(UninstallExit.Uninstalled, Uninstall(silent, app).Exit);
        Assert.Empty(silent.Boxes);
        Assert.Contains("Log: The notes in <app>\\Written stay", silent.CodeLines(app));
        Assert.True(Directory.Exists(Path.Combine(app, "Written")));

        // Answered Yes: they go, and the folder with them.
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false)));
        File.WriteAllText(Path.Combine(app, @"Written\Mine.txt"), "mine");
        var asked = new Joined(test, "");
        Assert.Equal(UninstallExit.Uninstalled, Uninstall(asked, app).Exit);
        Assert.Single(asked.Boxes);
        Assert.False(Directory.Exists(app));
        Assert.False(test.HasKey(@"Software\Example Works\Sample Notes Code"));
    }

    // The order while installing

    private const string Order = Files + """
        [Run]
        Filename: "{app}\First.exe"; Check: First
        Filename: "{app}\Last.exe"; Flags: postinstall; Check: Last
        Filename: "{app}\Skipped.exe"; Flags: skipifsilent; Check: Skipped
        Filename: "{app}\Second.exe"; Check: not Second
        Filename: "{app}\Left.exe"; Check: First and Second

        [Code]
        var
          Asked: Integer;

        function Answer(Name: String; Value: Boolean): Boolean;
        begin
          Asked := Asked + 1;
          Log(Name + ' asked, ' + IntToStr(Asked));
          Result := Value;
        end;

        function First: Boolean;
        begin
          Result := Answer('First', True);
        end;

        function Second: Boolean;
        begin
          Result := Answer('Second', False);
        end;

        function Last: Boolean;
        begin
          Result := Answer('Last', True);
        end;

        function Skipped: Boolean;
        begin
          Result := Answer('Skipped', True);
        end;

        procedure CurStepChanged(CurStep: TSetupStep);
        begin
          if (CurStep = ssInstall) and not FileExists(ExpandConstant('{app}\A.txt')) then Log('nothing installed yet');
          if (CurStep = ssPostInstall) and FileExists(ExpandConstant('{app}\A.txt')) and FileExists(ExpandConstant('{app}\unins000.exe')) then Log('everything installed');
        end;

        procedure CurPageChanged(CurPageID: Integer);
        begin
          Log('page ' + IntToStr(CurPageID));
        end;
        """;

    [Fact]
    public void WhileInstalling_TheStepsTheChecksAndThePrograms_ComeInInnoSetupsOrder()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Order, ("A.txt", "a"));
        var joined = new Joined(test, "");

        var result = Install(joined, joined.Setup());

        Assert.Equal(InstallOutcome.Installed, result.Outcome);
        Assert.Equal(
        [
            "[Code] CurStepChanged(ssInstall)",
            "[Code] Log: nothing installed yet",
            "[Code] Log: First asked, 1",
            "[Code] Check First gave True",
            @"Ran <app>\First.exe: exit code 0 ([Run])",
            "[Code] Log: Skipped asked, 2",
            "[Code] Check Skipped gave True",
            @"Ran <app>\Skipped.exe: exit code 0 ([Run])",
            "[Code] Log: Second asked, 3",
            "[Code] Check Second gave False",
            @"Ran <app>\Second.exe: exit code 0 ([Run])",
            "[Code] Log: First asked, 4",
            "[Code] Check First gave True",
            "[Code] Log: Second asked, 5",
            "[Code] Check Second gave False",
            @"Left out {app}\Left.exe: its Check gave False ([Run])",
            "[Code] CurStepChanged(ssPostInstall)",
            "[Code] Log: everything installed",
            "[Code] Log: Last asked, 6",
            "[Code] Check Last gave True",
            @"Kept for the last page: <app>\Last.exe ([Run], postinstall)",
        ], joined.Lines(test.AppFolder).Where(line => line.Contains("[Code]") || line.Contains("[Run]")));

        // The wizard shows the last page, so the installation doesn't tell the code of it.
        Assert.Equal(["First.exe", "Skipped.exe", "Second.exe"], test.Started.Select(program => Path.GetFileName(program.Filename)));
        Assert.Equal(["Last.exe"], result.AfterInstall.Select(program => Path.GetFileName(program.Filename)));
    }

    [Fact]
    public void ASilentInstallation_LeavesOutSkipIfSilentUnasked_AndRunsThePostInstallProgramsAfterThePagesEvent()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Order, ("A.txt", "a"));
        var joined = new Joined(test, "/VERYSILENT");

        Assert.Equal(SetupExit.Installed, Silent(joined));

        var lines = joined.Lines(test.AppFolder).Where(line => line.Contains("[Code]") || line.Contains("[Run]")).ToList();
        Assert.Equal(
        [
            "[Code] CurStepChanged(ssPostInstall)",
            "[Code] Log: everything installed",
            "[Code] Log: Last asked, 5",
            "[Code] Check Last gave True",
            "[Code] CurPageChanged(14)",
            "[Code] Log: page 14",
            @"Ran <app>\Last.exe: exit code 0 ([Run])",
            "[Code] CurStepChanged(ssDone)",
        ], lines[^8..]);
        Assert.Contains(@"Left out {app}\Skipped.exe: skipifsilent, in a silent installation ([Run])", lines);
        Assert.DoesNotContain(lines, line => line.Contains("Skipped asked"));

        // Only the pages a wizard would show: no Welcome page unless the script asks for one, none for a Start
        // menu folder the script puts nothing in, and none for tasks it doesn't have.
        Assert.Equal(["page 6", "page 10", "page 11", "page 12", "page 14"],
            lines.Where(line => line.StartsWith("[Code] Log: page")).Select(line => line[12..]));
        Assert.Equal(["First.exe", "Second.exe", "Last.exe"], test.Started.Select(program => Path.GetFileName(program.Filename)));
    }

    [Fact]
    public void AFolderThatCantBeUsed_EndsASilentInstallationOnItsPage_AndTheCodeIsToldOfNoLaterPage()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Order, ("A.txt", "a"));

        // A first installation: the folder's page is one a wizard shows, and setup ends as that page is left.
        var first = new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES /DIR=bad*name", boxes: false);
        Assert.Equal(SetupExit.NotStarted, Silent(first));
        var lines = first.Lines(test.AppFolder);
        Assert.Equal(["[Code] Log: page 6"], lines.Where(line => line.StartsWith("[Code] Log: page")));
        Assert.StartsWith("Setup can't go on: ", lines[^1]);
        Assert.Empty(test.Paths());

        // Over an installation a wizard shows no page for the folder, so the check is made before Ready is left.
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false)));
        var over = new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES /DIR=bad*name", boxes: false);
        Assert.Equal(SetupExit.NotStarted, Silent(over));
        Assert.Equal(["[Code] Log: page 10"], over.Lines(test.AppFolder).Where(line => line.StartsWith("[Code] Log: page")));
    }

    // Code that fails

    private static string Failing(string where) => Files + $$"""
        [Run]
        Filename: "{app}\Checked.exe"; Check: Checked
        Filename: "{app}\Other.exe"

        [Code]
        function Fails(Here: String): Boolean;
        var
          Zero: Integer;
        begin
          Result := True;
          if Here = '{{where}}' then
            Result := 10 div Zero > 0;
        end;

        function InitializeSetup: Boolean;
        begin
          Result := Fails('InitializeSetup');
        end;

        procedure DeinitializeSetup;
        begin
          Fails('DeinitializeSetup');
          Log('the end');
        end;

        procedure CurPageChanged(CurPageID: Integer);
        begin
          if CurPageID = wpReady then Fails('CurPageChanged');
        end;

        procedure CurStepChanged(CurStep: TSetupStep);
        begin
          if CurStep = ssInstall then Fails('ssInstall');
          if CurStep = ssPostInstall then Fails('ssPostInstall');
          if CurStep = ssDone then Fails('ssDone');
        end;

        function Checked: Boolean;
        begin
          Result := Fails('Check');
        end;

        function InitializeUninstall: Boolean;
        begin
          Result := Fails('InitializeUninstall');
        end;

        procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
        begin
          if CurUninstallStep = usUninstall then Fails('usUninstall');
          if CurUninstallStep = usPostUninstall then Fails('usPostUninstall');
        end;
        """;

    [Theory]
    [InlineData("InitializeSetup", 1, false, "")]
    [InlineData("CurPageChanged", 0, true, "Checked.exe,Other.exe")]
    [InlineData("ssInstall", 3, false, "")]
    [InlineData("Check", 0, true, "Other.exe")]
    [InlineData("ssPostInstall", 0, true, "Checked.exe,Other.exe")]
    [InlineData("ssDone", 0, true, "Checked.exe,Other.exe")]
    [InlineData("DeinitializeSetup", 0, true, "Checked.exe,Other.exe")]
    public void CodeThatFails_EndsSetupOnlyBeforeAnythingIsInstalled_AsInnoSetupsDoes(string where, int exit, bool installed, string started)
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Failing(where), ("A.txt", "a"));
        var joined = new Joined(test, "/VERYSILENT");

        Assert.Equal(exit, Silent(joined));

        // The failure is shown once and logged, with the line of the code it happened on.
        var shown = Assert.Single(joined.Shown);
        Assert.Equal("An error in the script's [Code], Sample.iss line 23: Division by zero.", shown);
        var lines = joined.Lines(test.AppFolder);
        Assert.Contains("[Code] " + shown, lines);

        Assert.Equal(installed, File.Exists(test.App("A.txt")));
        Assert.Equal(installed, File.Exists(test.App("unins000.mfi")));
        if (!installed) Assert.Empty(test.Paths());
        Assert.Equal(started.Split(',', StringSplitOptions.RemoveEmptyEntries), test.Started.Select(program => Path.GetFileName(program.Filename)));

        // DeinitializeSetup is called however setup ends.
        Assert.Contains("[Code] DeinitializeSetup", lines);
        if (where != "DeinitializeSetup") Assert.Contains("[Code] Log: the end", lines);
        if (where == "ssInstall") Assert.Contains("The script's code failed before anything was installed, so nothing is installed", lines);
        if (where == "Check") Assert.Contains(@"Left out {app}\Checked.exe: its Check gave False ([Run])", lines);
    }

    [Fact]
    public void AFailure_IsNotShown_WhenMessageBoxesAreNot()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Failing("ssInstall"), ("A.txt", "a"));
        var joined = new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false);

        Assert.Equal(SetupExit.FailedPreparing, Silent(joined));

        Assert.Empty(joined.Shown);
        Assert.Contains("[Code] An error in the script's [Code], Sample.iss line 23: Division by zero.", joined.Lines(test.AppFolder));
    }

    [Theory]
    [InlineData("InitializeUninstall", 1, true)]
    [InlineData("usUninstall", 1, true)]
    [InlineData("usPostUninstall", 0, false)]
    public void CodeThatFailsInTheUninstaller_StopsItOnlyBeforeAnythingIsRemoved(string where, int exit, bool stays)
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Failing(where), ("A.txt", "a"));
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT")));
        var before = test.Everything();
        var joined = new Joined(test, "/VERYSILENT");

        var (code, result) = Uninstall(joined, test.AppFolder);

        Assert.Equal(exit, code);
        Assert.Equal("An error in the script's [Code], Sample.iss line 23: Division by zero.", Assert.Single(joined.Shown));
        if (stays) Assert.Equal(before, test.Everything());
        else Assert.False(Directory.Exists(test.AppFolder));
        Assert.Equal(where == "usUninstall", result?.StoppedByCode ?? false);
    }

    [Fact]
    public void InitializeUninstallGivingFalse_RemovesNothing()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Code]
            function InitializeUninstall: Boolean;
            begin
              Result := not FileExists(ExpandConstant('{app}\Keep.txt'));
            end;
            """, ("A.txt", "a"));
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT")));
        File.WriteAllText(test.App("Keep.txt"), "keep");

        var joined = new Joined(test, "/VERYSILENT");
        Assert.Equal((UninstallExit.NotStarted, null), Uninstall(joined, test.AppFolder));

        Assert.True(File.Exists(test.App("A.txt")));
        Assert.Empty(joined.Shown);
        Assert.Equal(["InitializeUninstall gave False"], joined.CodeLines(test.AppFolder));
    }

    // What the code has of setup

    [Fact]
    public void BeforeTheWizardIsThere_TheTaskFunctionsAndTheInstallationFolderStopTheCode()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Tasks]
            Name: "tips"; Description: "Tips"

            [Code]
            function InitializeSetup: Boolean;
            begin
              Result := True;
              if ExpandConstant('{param:ASK|}') = 'task' then Result := WizardIsTaskSelected('tips');
              if ExpandConstant('{param:ASK|}') = 'folder' then Log(ExpandConstant('{app}'));
              Log(ExpandConstant('{autopf}|{param:ASK|none}|{cm:CreateDesktopIcon}'));
            end;
            """, ("A.txt", "a"));

        var task = new Joined(test, "/VERYSILENT /ASK=task");
        Assert.Equal(SetupExit.NotStarted, Silent(task));
        Assert.Contains("WizardIsTaskSelected can't be called yet", Assert.Single(task.Shown));

        var folder = new Joined(test, "/VERYSILENT /ASK=folder");
        Assert.Equal(SetupExit.NotStarted, Silent(folder));
        Assert.StartsWith("An error in the script's [Code], Sample.iss line 20: ExpandConstant could not give '{app}' its values.", Assert.Single(folder.Shown));

        // What needs no wizard is there from the start: the computer's folders, the command line, the messages.
        var neither = new Joined(test, "/VERYSILENT");
        Assert.Equal(SetupExit.Installed, Silent(neither));
        Assert.Contains($"Log: {test.Places.Place("userpf")}|none|Create a &desktop shortcut", neither.CodeLines(test.AppFolder));
    }

    [Fact]
    public void OnceTheWizardIsThere_TheCodeHasItsChoices()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Tasks]
            Name: "one"; Description: "One"
            Name: "two"; Description: "Two"; Flags: unchecked
            Name: "three"; Description: "Three"; Flags: unchecked

            [Code]
            procedure CurPageChanged(CurPageID: Integer);
            begin
              if CurPageID = wpSelectTasks then
                WizardSelectTasks(ExpandConstant('{param:SELECT|}'));
              if CurPageID = wpReady then
                Log(ExpandConstant('{app}|{group}'));
            end;
            """, ("A.txt", "a"));

        string Ticked(string switches)
        {
            using var places = new TestPlaces(test.Files.Path(Guid.NewGuid().ToString("N")));
            var line = Line(switches);
            var choices = new WizardChoices(test.Package.Script, new SetupConstants(places, test.Language(), line.Parameters), previous: null, line);
            var log = SetupLog.Kept();
            var code = SetupStart.Code(test.Package.Script, places, test.Language(), line, test.SetupProgram, log, (_, _) => 6, show: null)!;

            choices.GiveTo(code, places, test.Language(), line.Parameters);
            code.PageChanged(CodePages.SelectTasks);
            choices.AppFolder = @"C:\Chosen";
            choices.GroupName = "Chosen Group";
            code.PageChanged(CodePages.Ready);

            var saved = log.Save(Directory.CreateDirectory(test.Files.Path(Guid.NewGuid().ToString("N"))).FullName, SetupLog.Setup)!;
            log.Dispose();
            Assert.Contains(File.ReadAllLines(saved), each => each.EndsWith(@"[Code] Log: C:\Chosen|" + Path.Combine(places.Place("userprograms"), "Chosen Group")));
            return string.Join(",", choices.Tasks);
        }

        // It ticks the tasks it names, unticks one after '!', and leaves the others as they are.
        Assert.Equal("one", Ticked(""));
        Assert.Equal("one,two", Ticked("/SELECT=two"));
        Assert.Equal("two", Ticked("/SELECT=two,!one"));
        Assert.Equal("two,three", Ticked("/TASKS=three /SELECT=two"));
        Assert.Equal("one", Ticked("/SELECT=nosuch"));
        Assert.Equal("one,two,three", Ticked("/SELECT=THREE,Two"));
    }

    [Theory]
    [InlineData("one", true)]
    [InlineData("two", false)]
    [InlineData("ONE", true)]
    [InlineData("one and not two", true)]
    [InlineData("two or one", true)]
    [InlineData("one and two", false)]
    [InlineData("nosuch", false)]
    [InlineData("not nosuch", true)]
    [InlineData("", false)]
    [InlineData("one two", false)]
    public void WizardIsTaskSelected_TakesNamesWithNotAndAndOr(string tasks, bool expected)
    {
        var script = TestScript.Model(TestInstallation.Setup + "[Tasks]\r\nName: \"one\"; Description: \"One\"\r\nName: \"two\"; Description: \"Two\"; Flags: unchecked\r\n");
        var choices = new WizardChoices(script, new SetupConstants(new WizardTests.NamedPlaces(), TestRecord.Language()), previous: null, Line(""));

        Assert.Equal(expected, choices.IsTaskSelected(tasks));
    }

    [Fact]
    public void EachPageOfTheWizard_HasInnoSetupsNumber()
    {
        Assert.Equal([1L, 6, 8, 9, 10, 11, 12, 14], WizardPages.All.Select(WizardPages.CodeId));
        Assert.Equal(11, CodePages.Preparing);
    }

    [Fact]
    public void InTheUninstaller_TheCodeHasTheRecordsFolderGroupAndMessages_AndNoWizard()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [CustomMessages]
            Goodbye=Goodbye from %1

            [Code]
            function InitializeUninstall: Boolean;
            begin
              Log(ExpandConstant('{app}|{group}|{cm:Goodbye,Sample Notes}|{param:WHY|none}'));
              Log(IntToStr(ParamCount) + ' ' + ParamStr(0) + ' ' + ParamStr(1));
              Result := not UninstallSilent or (ExpandConstant('{param:WHY|none}') <> 'wizard') or WizardSilent;
            end;
            """, ("A.txt", "a"));
        Assert.Equal(SetupExit.Installed, Silent(new Joined(test, "/VERYSILENT")));

        // Setup's own functions stop the code there.
        var wizard = new Joined(test, "/VERYSILENT /WHY=wizard");
        Assert.Equal(UninstallExit.NotStarted, Uninstall(wizard, test.AppFolder).Exit);
        Assert.Contains("WizardSilent can't be called in the uninstaller", Assert.Single(wizard.Shown));
        Assert.True(File.Exists(test.App("A.txt")));

        // The switches an uninstaller gives its copy are not the script's to count.
        var joined = new Joined(test, @"/VERYSILENT /WHY=testing /COPYOF=C:\Temp\mfi-uninstall-1\unins000.exe /STARTEDBY=1234");
        Assert.Equal(UninstallExit.Uninstalled, Uninstall(joined, test.AppFolder).Exit);
        Assert.Equal(
        [
            $@"Log: <app>|{test.Group("").TrimEnd('\\')}|Goodbye from Sample Notes|testing",
            @"Log: 2 <app>\unins000.exe /VERYSILENT",
            "InitializeUninstall gave True",
        ], joined.CodeLines(test.AppFolder));
    }

    [Fact]
    public void AnInstallationWithoutCode_KeepsNoCodeAndNoMessagesInItsRecord()
    {
        using var test = TestInstallation.Sample();
        test.Installed();

        var record = UninstallRecord.Read(test.App(Installer.RecordName))!;

        Assert.Empty(record.Code);
        Assert.Empty(record.Language.CustomMessages);
        Assert.Equal("Sample Notes", record.GroupName);
        Assert.Null(SetupStart.UninstallCode(record, test.Places, Line(""), test.App("unins000.exe"), SetupLog.None(), (_, _) => 6, show: null));
    }

    [Fact]
    public void ARecord_ComesBackWithItsCodeItsMessagesAndItsGroup()
    {
        using var files = TestInstaller.Empty();
        var texts = TestRecord.Language();
        var language = new Language
        {
            Name = texts.Name,
            Options = texts.Options,
            Messages = texts.Messages,
            CustomMessages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Goodbye"] = "Goodbye from %1" },
        };
        var record = new UninstallRecord
        {
            AppId = "Sample", AppName = "Sample Notes", AppFolder = @"C:\Sample Notes", AllUsers = false, Language = language, GroupName = @"Example Works\Sample Notes",
            Items = [new(RecordKind.File, @"C:\Sample Notes\Notes.txt")],
            Code = [new SourceLine(new Origin("Sample.iss", 40), "function InitializeUninstall: Boolean;"), new SourceLine(new Origin(@"Include\Code.iss", 2), "begin Result := True; end;")],
        };

        record.Write(files.Path("unins000.mfi"));
        var read = UninstallRecord.Read(files.Path("unins000.mfi"))!;

        Assert.Equal(record.Code, read.Code);
        Assert.Equal(record.GroupName, read.GroupName);
        Assert.Equal("Goodbye from %1", read.Language.CustomMessages["goodbye"]);

        // A later installation's record has the later installation's code.
        var later = new UninstallRecord { AppId = "Sample", AppName = "Sample Notes", AppFolder = @"C:\Sample Notes", AllUsers = false, Language = language, Items = [] };
        Assert.Empty(later.After(read).Code);
        Assert.Equal(record.Code, read.After(later).Code);
    }

    [Fact]
    public void CodeThatCantBeRead_IsDamagedData_NotCodeToPassOver()
    {
        using var test = TestInstallation.Sample();
        var host = new SetupCodeHost(test.Places, test.SetupProgram, []) { Expand = text => text, MessageBox = (_, _) => 6, Log = _ => { }, MutexExists = _ => false };

        Assert.Null(SetupCode.From([], host, _ => { }, show: null));
        Assert.Null(SetupCode.From([new SourceLine(new Origin("Sample.iss", 1), "   ")], host, _ => { }, show: null));
        var error = Assert.Throws<InvalidDataException>(() => SetupCode.From([new SourceLine(new Origin("Sample.iss", 9), "procedure Go; begin Nothing; end;")], host, _ => { }, show: null));
        Assert.Contains("'Nothing' is not known", error.Message);
    }

    // The compiler

    [Fact]
    public void TheCompiler_GivesTheCodesErrors_WithTheScriptsLines_AndMakesNoInstaller()
    {
        using var test = TestInstaller.Empty();
        test.Write("A.txt", "a");
        var script = test.Write("Sample.iss", TestInstallation.Setup + Files + """
            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"
            Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

            [CustomMessages]
            en.Goodbye=Goodbye

            [Run]
            Filename: "{app}\A.txt"; Check: Wanted

            [Code]
            procedure CurStepChanged(CurStep: TSetupStep);
            begin
              Log(ExpandConstant('{cm:Goodbye}'));
              Nothing;
            end;
            """);

        var result = test.Compile(script);

        Assert.Null(result.Installer);
        var lines = File.ReadAllLines(script);
        var message = Array.FindIndex(lines, line => line.Contains("{cm:Goodbye}")) + 1;
        Assert.Equal(
        [
            $"MI611 {script}({message})",
            $"MI803 {script}({Array.IndexOf(lines, "  Nothing;") + 1})",
            $"MI809 {script}({Array.FindIndex(lines, line => line.Contains("Check: Wanted")) + 1})",
        ], result.Errors.Select(error => $"{error.Id} {error.Origin.File}({error.Origin.Line})").Order());

        // With the code put right, what is left is the message it asks for, which every language must have.
        File.WriteAllText(script, File.ReadAllText(script).Replace("  Nothing;", "").Replace("Check: Wanted", "Flags: nowait"));
        var missing = Assert.Single(test.Compile(script).Errors);
        Assert.Contains("Goodbye", missing.Message);
        Assert.Contains("nl", missing.Message);
        Assert.Equal(message, missing.Origin.Line);

        File.WriteAllText(script, File.ReadAllText(script).Replace("en.Goodbye", "Goodbye"));
        Assert.True(test.Compile(script).Succeeded);
    }

    // What the code has of the computer: files, the registry and programs

    [Fact]
    public void DelTree_DeletesWhatInnoSetupsDeletes_AndNeverGoesThroughALink()
    {
        using var files = TestInstaller.Empty();
        using var places = new TestPlaces(files.Folder);
        var host = new SetupCodeHost(places, "setup.exe", []) { Expand = text => text, MessageBox = (_, _) => 6, Log = _ => { }, MutexExists = _ => false };

        string Tree()
        {
            var tree = files.Path("Tree");
            if (Directory.Exists(tree)) Directory.Delete(tree, recursive: true);
            files.Write(@"Tree\A.txt", "a");
            files.Write(@"Tree\B.tmp", "b");
            files.Write(@"Tree\Inner\C.txt", "c");
            files.Write(@"Tree\Inner.tmp\D.txt", "d");
            return tree;
        }

        List<string> Left(string tree) => [.. Directory.EnumerateFileSystemEntries(tree, "*", SearchOption.AllDirectories).Select(path => Path.GetRelativePath(tree, path)).Order(StringComparer.Ordinal)];

        // A folder that isn't there; a folder with something in it and nothing to be deleted in it.
        Assert.False(host.DelTree(files.Path("None"), isFolder: true, files: true, folders: true));
        var tree = Tree();
        Assert.False(host.DelTree(tree, isFolder: true, files: false, folders: false));
        Assert.Equal(["A.txt", "B.tmp", "Inner", @"Inner.tmp", @"Inner.tmp\D.txt", @"Inner\C.txt"], Left(tree));

        // Its files alone: the folders in it stay, so it does.
        Assert.False(host.DelTree(tree, isFolder: true, files: true, folders: false));
        Assert.Equal(["Inner", "Inner.tmp", @"Inner.tmp\D.txt", @"Inner\C.txt"], Left(tree));

        // Everything.
        Assert.True(host.DelTree(Tree(), isFolder: true, files: true, folders: true));
        Assert.False(Directory.Exists(tree));

        // A folder with nothing in it goes with nothing asked for.
        Directory.CreateDirectory(files.Path("Empty"));
        Assert.True(host.DelTree(files.Path("Empty"), isFolder: true, files: false, folders: false));
        Assert.False(Directory.Exists(files.Path("Empty")));

        // Wildcards: the files that match, and the folders that match when they are asked for.
        tree = Tree();
        Assert.True(host.DelTree(Path.Combine(tree, "*.tmp"), isFolder: false, files: true, folders: false));
        Assert.Equal(["A.txt", "Inner", "Inner.tmp", @"Inner.tmp\D.txt", @"Inner\C.txt"], Left(tree));
        Assert.True(host.DelTree(Path.Combine(tree, "*.tmp"), isFolder: false, files: true, folders: true));
        Assert.Equal(["A.txt", "Inner", @"Inner\C.txt"], Left(tree));
        Assert.False(host.DelTree(Path.Combine(files.Path("None"), "*.tmp"), isFolder: false, files: true, folders: true));

        // A link to a folder elsewhere goes as a link, and what it points at stays.
        files.Write(@"Elsewhere\Kept.txt", "kept");
        tree = Tree();
        Directory.CreateSymbolicLink(Path.Combine(tree, "Link"), files.Path("Elsewhere"));
        Assert.True(host.DelTree(tree, isFolder: true, files: true, folders: true));
        Assert.False(Directory.Exists(tree));
        Assert.Equal("kept", File.ReadAllText(files.Path(@"Elsewhere\Kept.txt")));
    }

    [Fact]
    public void TheFileAndRegistryFunctions_AreWindowsOwn_InTheInstallationsPlaces()
    {
        using var files = TestInstaller.Empty();
        using var places = new TestPlaces(files.Folder);
        var host = new SetupCodeHost(places, "setup.exe", []) { Expand = text => text, MessageBox = (_, _) => 6, Log = _ => { }, MutexExists = _ => false };
        var file = files.Write(@"Folder\A.txt", "a");

        Assert.True(host.FileExists(file));
        Assert.False(host.FileExists(files.Path("Folder")));
        Assert.True(host.DirExists(files.Path("Folder")));
        Assert.True(host.DirExists(files.Path(@"Folder\")));
        Assert.False(host.DirExists(file));
        Assert.True(host.DeleteFile(file));
        Assert.False(host.DeleteFile(file));
        Assert.False(host.DeleteFile(files.Path("Folder")));

        using (var key = places.Root(RegistryRoot.Hkcu).CreateSubKey(@"Software\Sample"))
        {
            key.SetValue("Folder", @"C:\Notes");
            key.SetValue("Expands", @"%TEMP%\Notes", Microsoft.Win32.RegistryValueKind.ExpandString);
            key.SetValue("Number", 5);
        }

        using (var key = places.Root(RegistryRoot.Hklm).CreateSubKey(@"Software\Sample")) key.SetValue("Folder", @"C:\Everyone");

        Assert.True(host.QueryRegistryString(RegistryRoot.Hkcu, @"Software\Sample", "Folder", out var value));
        Assert.Equal(@"C:\Notes", value);
        Assert.True(host.QueryRegistryString(RegistryRoot.Hklm, @"\Software\Sample\", "FOLDER", out value));
        Assert.Equal(@"C:\Everyone", value);

        // A string with a variable's name in it comes back as it is kept.
        Assert.True(host.QueryRegistryString(RegistryRoot.Hkcu, @"Software\Sample", "Expands", out value));
        Assert.Equal(@"%TEMP%\Notes", value);

        Assert.False(host.QueryRegistryString(RegistryRoot.Hkcu, @"Software\Sample", "Number", out _));
        Assert.False(host.QueryRegistryString(RegistryRoot.Hkcu, @"Software\Sample", "None", out _));
        Assert.False(host.QueryRegistryString(RegistryRoot.Hkcu, @"Software\None", "Folder", out _));
    }

    [Fact]
    public void Exec_StartsAProgram_WaitsWhenAsked_AndGivesWindowsErrorForOneItCantStart()
    {
        using var files = TestInstaller.Empty();
        var command = Path.Combine(Environment.SystemDirectory, "cmd.exe");

        Assert.True(SetupCodeHost.Start(command, "/C exit 3", files.Folder, show: 0, wait: true, out var code));
        Assert.Equal(3, code);

        // In the folder it is given, and with its parameters as they are.
        Assert.True(SetupCodeHost.Start(command, "/C echo made> \"Made here.txt\"", files.Folder, show: 0, wait: true, out code));
        Assert.Equal(0, code);
        Assert.StartsWith("made", File.ReadAllText(files.Path("Made here.txt")));

        Assert.True(SetupCodeHost.Start(command, "/C exit 4", "", show: 0, wait: false, out code));
        Assert.Equal(0, code);

        // No such program, and a file that is no program.
        Assert.False(SetupCodeHost.Start(files.Path("None.exe"), "", "", show: 0, wait: true, out code));
        Assert.Equal(2, code);
        Assert.False(SetupCodeHost.Start(files.Write("Notes.txt", "notes"), "", "", show: 0, wait: true, out code));
        Assert.Equal(193, code);
    }

    [Fact]
    public void ExecAsOriginalUser_IsExecs_UnlessAnotherSetupStartedThisOne()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Code]
            function InitializeSetup: Boolean;
            var
              ExitCode: Integer;
            begin
              ExecAsOriginalUser('C:\Tools\Tool.exe', '/show', '', SW_HIDE, ewWaitUntilTerminated, ExitCode);
              Log('exit code ' + IntToStr(ExitCode));
              Exec('C:\Tools\Tool.exe', '/quiet', '', SW_HIDE, ewNoWait, ExitCode);
              Result := False;
            end;
            """, ("A.txt", "a"));

        // A setup nobody started with administrator rights: the program is started as Exec starts one.
        var alone = new Joined(test, "/VERYSILENT");
        Assert.Equal(SetupExit.NotStarted, Silent(alone));
        Assert.Equal(["Tool.exe /show", "Tool.exe /quiet"], alone.Executed);
        Assert.Equal(
        [
            @"ExecAsOriginalUser ran C:\Tools\Tool.exe /show: exit code 3",
            "Log: exit code 3",
            @"Exec started C:\Tools\Tool.exe /quiet, not waited for",
            "InitializeSetup gave False",
        ], alone.CodeLines(test.AppFolder));

        // One that was (TDD 5.4): the setup that started it is asked, and Exec's programs stay this one's.
        var second = new Joined(test, "/VERYSILENT");
        var asked = new List<string>();
        var code = second.Setup()!;
        code.Host.ExecAsOriginalUser = (string file, string parameters, string folder, int show, bool wait, out int exitCode) =>
        {
            asked.Add($"{file} {parameters} wait={wait}");
            exitCode = 7;
            return true;
        };

        Assert.False(code.InitializeSetup());
        code.DeinitializeSetup();

        Assert.Equal([@"C:\Tools\Tool.exe /show wait=True"], asked);
        Assert.Equal(["Tool.exe /quiet"], second.Executed);
        Assert.Equal(
        [
            @"ExecAsOriginalUser ran C:\Tools\Tool.exe /show: exit code 7",
            "Log: exit code 7",
            @"Exec started C:\Tools\Tool.exe /quiet, not waited for",
            "InitializeSetup gave False",
        ], second.CodeLines(test.AppFolder));
    }

    [Fact]
    public void TheCode_IsNotGivenTheSwitchASetupGivesItsCopy()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Code]
            function InitializeSetup: Boolean;
            var
              I: Integer;
            begin
              for I := 1 to ParamCount do Log(ParamStr(I));
              Result := False;
            end;
            """, ("A.txt", "a"));
        var joined = new Joined(test, "/VERYSILENT /ELEVATEDBY=multifariousInstaller-1f /Name=value");

        Assert.Equal(SetupExit.NotStarted, Silent(joined));

        Assert.Equal(["Log: /VERYSILENT", "Log: /Name=value", "InitializeSetup gave False"], joined.CodeLines(test.AppFolder));
    }

    [Fact]
    public void WhatTheCodeLogsAndStarts_IsInTheLog_OnOneLineEach()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + Files + """
            [Code]
            function InitializeSetup: Boolean;
            var
              ExitCode: Integer;
            begin
              Log('two' + #13#10 + 'lines');
              Exec('C:\Tools\Tool.exe', '/quiet', '', SW_HIDE, ewNoWait, ExitCode);
              Result := MsgBox('Go on?', mbConfirmation, MB_YESNO) = IDYES;
            end;
            """, ("A.txt", "a"));
        var joined = new Joined(test, "/VERYSILENT /SUPPRESSMSGBOXES", boxes: false) { Answer = 7 };

        // MsgBox is shown whatever the switches.
        Assert.Equal(SetupExit.NotStarted, Silent(joined));

        Assert.Equal(("Go on?", 4), Assert.Single(joined.Boxes));
        Assert.Equal(
        [
            "Log: two lines",
            @"Exec started C:\Tools\Tool.exe /quiet, not waited for",
            "MsgBox: Go on?",
            "MsgBox answered with button 7",
            "InitializeSetup gave False",
        ], joined.CodeLines(test.AppFolder));
    }
}
