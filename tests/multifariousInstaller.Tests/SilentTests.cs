using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Silent installation (TDD 6): every switch as it is read, the folder, Start menu folder and tasks a command line
/// gives, a silent installation's checks, fixed answers and exit codes, <c>AppMutex</c>, and the log.  The
/// installations are the sample <c>Install.iss</c>, into folders and a registry key of the tests' own.
/// </summary>
public class SilentTests
{
    /// <summary>The first lines of a script a test writes.</summary>
    private const string Setup = """
        [Setup]
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName={autopf}\Sample Notes
        DefaultGroupName=Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        PrivilegesRequired=lowest

        """;

    private const string Tasks = """
        [Tasks]
        Name: "desktopicon"; Description: "Desktop shortcut"
        Name: "startup"; Description: "Start with Windows"; Flags: unchecked
        Name: "notes"; Description: "Open .note files"
        Name: "tips"; Description: "Show a tip each day"

        """;

    private static readonly DateTime Day = new(2026, 12, 31, 9, 30, 15, 250);

    private static SetupCommandLine Line(string switches) =>
        SetupCommandLine.Parse(switches.Split('|', StringSplitOptions.RemoveEmptyEntries));

    private static Language English(ScriptModel script)
    {
        var result = SetupLanguages.Load(script, TestLanguages.Bundled);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Languages![0];
    }

    private static WizardChoices Choices(string script, string switches, PreviousInstallation? previous = null)
    {
        var model = TestScript.Model(script);
        return new WizardChoices(model, new SetupConstants(new WizardTests.NamedPlaces(), English(model)), previous, Line(switches));
    }

    private static PreviousInstallation Earlier(string[]? ticked = null, string[]? unticked = null) =>
        new(@"C:\Earlier\Sample Notes", "Earlier Notes", ticked ?? [], unticked ?? [], Language: null, MadeByInnoSetup: false);

    // Every switch, as it is read (TDD 6.1)

    /// <summary>What a command line was read as: each thing it set, by name.</summary>
    private static string Read(string switches)
    {
        var line = Line(switches);
        var set = new List<string>();

        void Flag(bool on, string name)
        {
            if (on) set.Add(name);
        }

        void Value(object? value, string name)
        {
            if (value is not null) set.Add($"{name}={value}");
        }

        Flag(line.Help, "Help");
        Flag(line.NoStartupPrompt, "NoStartupPrompt");
        Flag(line.Silent, "Silent");
        Flag(line.VerySilent, "VerySilent");
        Flag(line.SuppressMessageBoxes, "SuppressMessageBoxes");
        Flag(line.AllUsers, "AllUsers");
        Flag(line.CurrentUser, "CurrentUser");
        Flag(line.Log, "Log");
        Value(line.LogFile, "LogFile");
        Flag(line.NoCancel, "NoCancel");
        Flag(line.NoRestart, "NoRestart");
        Value(line.RestartExitCode, "RestartExitCode");
        Value(line.CloseApplications, "CloseApplications");
        Value(line.ForceCloseApplications, "ForceCloseApplications");
        Flag(line.LogCloseApplications, "LogCloseApplications");
        Value(line.RestartApplications, "RestartApplications");
        Value(line.Language, "Language");
        Value(line.Dir, "Dir");
        Value(line.Group, "Group");
        Flag(line.NoIcons, "NoIcons");
        Value(line.Tasks is null ? null : string.Join(",", line.Tasks), "Tasks");
        Value(line.MergeTasks is null ? null : string.Join(",", line.MergeTasks), "MergeTasks");
        return string.Join(" ", set);
    }

    [Theory]
    [InlineData("/HELP", "Help")]
    [InlineData("/?", "Help")]
    [InlineData("/SP-", "NoStartupPrompt")]
    [InlineData("/SILENT", "Silent")]
    [InlineData("/verysilent", "Silent VerySilent")]
    [InlineData("/SILENT|/SUPPRESSMSGBOXES", "Silent SuppressMessageBoxes")]
    [InlineData("/SuppressMsgBoxes|/VERYSILENT", "Silent VerySilent SuppressMessageBoxes")]
    [InlineData("/ALLUSERS", "AllUsers")]
    [InlineData("/CURRENTUSER", "CurrentUser")]
    [InlineData("/LOG", "Log")]
    [InlineData("/LOG=", "Log")]
    [InlineData("/Log=\"C:\\Logs\\Sample Notes setup.txt\"", @"Log LogFile=C:\Logs\Sample Notes setup.txt")]
    [InlineData("/NOCANCEL", "NoCancel")]
    [InlineData("/NORESTART", "NoRestart")]
    [InlineData("/RESTARTEXITCODE=3010", "RestartExitCode=3010")]
    [InlineData("/CLOSEAPPLICATIONS", "CloseApplications=True")]
    [InlineData("/NOCLOSEAPPLICATIONS", "CloseApplications=False")]
    [InlineData("/FORCECLOSEAPPLICATIONS", "ForceCloseApplications=True")]
    [InlineData("/NOFORCECLOSEAPPLICATIONS", "ForceCloseApplications=False")]
    [InlineData("/LOGCLOSEAPPLICATIONS", "LogCloseApplications")]
    [InlineData("/RESTARTAPPLICATIONS", "RestartApplications=True")]
    [InlineData("/NORESTARTAPPLICATIONS", "RestartApplications=False")]
    [InlineData("/LANG=nl", "Language=nl")]
    [InlineData("/DIR=\"C:\\Tools\\Sample Notes\"", @"Dir=C:\Tools\Sample Notes")]
    [InlineData("/dir=expand:{autopf}\\Notes", @"Dir=expand:{autopf}\Notes")]
    [InlineData("/GROUP=\"Example Works\\Notes\"", @"Group=Example Works\Notes")]
    [InlineData("/NOICONS", "NoIcons")]
    [InlineData("/TASKS=\"desktopicon, notes\"", "Tasks=desktopicon,notes")]
    [InlineData("/TASKS=", "Tasks=")]
    [InlineData("/MERGETASKS=\"startup,!tips\"", "MergeTasks=startup,!tips")]
    public void ASwitch_IsRead_WhateverItsCase(string switches, string read)
    {
        Assert.Equal(read, Read(switches));
    }

    [Theory]
    [InlineData("/SUPPRESSMSGBOXES")]
    [InlineData("/RESTARTEXITCODE=soon")]
    [InlineData("/RESTARTEXITCODE")]
    [InlineData("/DIR=")]
    [InlineData("/DIR")]
    [InlineData("/GROUP=")]
    [InlineData("/LANG=")]
    [InlineData("/TASKS")]
    [InlineData("/MERGETASKS")]
    [InlineData("/NOSUCHSWITCH")]
    [InlineData("/NoSuchSwitch=7")]
    [InlineData("SILENT")]
    [InlineData("-VERYSILENT")]
    public void ASwitchThatCantBeUsed_OrIsNotOne_IsPassedOver(string argument)
    {
        Assert.Equal("", Read(argument));
    }

    [Fact]
    public void TheSwitchesThatAreAcceptedAndDoNothing_ChangeNothing()
    {
        Assert.Equal(["LOADINF", "SAVEINF", "TYPE", "COMPONENTS", "PASSWORD", "NOSTYLE", "REDIRECTIONGUARD", "NOREDIRECTIONGUARD"],
            SetupCommandLine.Ignored);
        foreach (var name in SetupCommandLine.Ignored)
        {
            Assert.Equal("", Read("/" + name));
            Assert.Equal("", Read("/" + name + "=value"));
        }

        // What a deployment tool passes, all at once.
        Assert.Equal("NoStartupPrompt Silent VerySilent SuppressMessageBoxes Log NoRestart CloseApplications=True",
            Read("/SP-|/VERYSILENT|/SUPPRESSMSGBOXES|/NORESTART|/CLOSEAPPLICATIONS|/LOG|/NOSTYLE|/TYPE=full"));
    }

    // The folder, the Start menu folder and the tasks from a command line

    [Fact]
    public void Dir_IsTheFolder_OverTheScriptsAndAnEarlierInstallations()
    {
        Assert.Equal(@"C:\Places\userpf\Sample Notes", Choices(Setup, "").AppFolder);
        Assert.Equal(@"C:\Tools\Notes", Choices(Setup, @"/DIR=C:\Tools\Notes\").AppFolder);
        Assert.Equal(@"C:\Earlier\Sample Notes", Choices(Setup, "", Earlier()).AppFolder);
        Assert.Equal(@"C:\Tools\Notes", Choices(Setup, @"/DIR=C:\Tools\Notes", Earlier()).AppFolder);
    }

    [Fact]
    public void Dir_CanHaveConstants_AfterExpand()
    {
        Assert.Equal(@"C:\Places\userpf\Notes", Choices(Setup, @"/DIR=expand:{autopf}\Notes").AppFolder);
        Assert.Equal(@"C:\Places\userappdata\Sample Notes", Choices(Setup, @"/DIR=Expand:{userappdata}\Sample Notes").AppFolder);

        // Without it they are not constants, and a constant that has no value yet is passed over with the switch.
        Assert.Equal(Path.GetFullPath(@"{autopf}\Notes"), Choices(Setup, @"/DIR={autopf}\Notes").AppFolder);
        Assert.Equal(@"C:\Places\userpf\Sample Notes", Choices(Setup, @"/DIR=expand:{app}\Notes").AppFolder);
    }

    [Fact]
    public void Dir_ThatIsNotAFullPath_IsTakenFromTheFolderSetupWasStartedIn()
    {
        Assert.Equal(Path.Combine(Environment.CurrentDirectory, @"relative\folder"), Choices(Setup, @"/DIR=relative\folder").AppFolder);
    }

    [Fact]
    public void Group_IsTheStartMenuFoldersName_UnlessTheScriptHidesItsPage()
    {
        Assert.Equal("Sample Notes", Choices(Setup, "").GroupName);
        Assert.Equal(@"Example Works\Notes", Choices(Setup, @"/GROUP=Example Works\Notes").GroupName);
        Assert.Equal(@"Example Works\Notes", Choices(Setup, @"/GROUP=Example Works\Notes", Earlier()).GroupName);
        Assert.Equal(@"Example Works\Notes", Choices(Setup + "[CustomMessages]\r\nMaker=Example Works\r\n", @"/GROUP=expand:{cm:Maker}\Notes").GroupName);
        Assert.Equal("Sample Notes", Choices(Setup.Replace("[Setup]", "[Setup]\r\nDisableProgramGroupPage=yes"), "/GROUP=Other").GroupName);
    }

    [Fact]
    public void NoIcons_IsTaken_OnlyWhereTheScriptOffersTheChoice()
    {
        Assert.True(Choices(Setup.Replace("[Setup]", "[Setup]\r\nAllowNoIcons=yes"), "/NOICONS").NoIcons);
        Assert.False(Choices(Setup.Replace("[Setup]", "[Setup]\r\nAllowNoIcons=yes"), "").NoIcons);
        Assert.False(Choices(Setup, "/NOICONS").NoIcons);
    }

    [Theory]
    [InlineData("", "desktopicon,notes,tips")]
    [InlineData("/TASKS=startup", "startup")]
    [InlineData("/TASKS=TIPS,StartUp", "startup,tips")]
    [InlineData("/TASKS=", "")]
    [InlineData("/TASKS=nosuchtask", "")]
    [InlineData("/TASKS=nosuchtask,notes", "notes")]
    [InlineData("/TASKS=*notes,!tips", "notes")]
    [InlineData("/MERGETASKS=startup", "desktopicon,startup,notes,tips")]
    [InlineData("/MERGETASKS=startup,!tips,!nosuchtask", "desktopicon,startup,notes")]
    [InlineData("/MERGETASKS=", "desktopicon,notes,tips")]
    [InlineData("/TASKS=notes|/MERGETASKS=tips", "notes,tips")]
    public void TasksAndMergeTasks_TickTheTasks(string switches, string ticked)
    {
        Assert.Equal(ticked, string.Join(",", Choices(Setup + Tasks, switches).Tasks));
    }

    /// <summary>As an installer Inno Setup made has them over an installation with one task ticked and one not
    /// (checked 31 December 2026): a task the earlier installation knew nothing of starts as the script has it.</summary>
    [Theory]
    [InlineData("", "startup,tips")]
    [InlineData("/TASKS=notes", "notes")]
    [InlineData("/TASKS=", "")]
    [InlineData("/MERGETASKS=desktopicon", "desktopicon,startup,tips")]
    [InlineData("/MERGETASKS=!startup", "tips")]
    public void OverAnEarlierInstallation_TheSwitchesStartFromItsTasks(string switches, string ticked)
    {
        var earlier = Earlier(ticked: ["startup"], unticked: ["desktopicon", "notes"]);

        Assert.Equal(ticked, string.Join(",", Choices(Setup + Tasks, switches, earlier).Tasks));
    }

    // A silent installation (TDD 6.2)

    /// <summary>What a silent installation shows and asks, as a test has it: nothing is shown, the installation
    /// runs where it stands, and a question gets the answer the test set.</summary>
    private sealed class Ui : ISilentUi
    {
        public List<(string Text, bool Error)> Told { get; } = [];

        public List<(string Text, string Title)> Asked { get; } = [];

        public bool Answer { get; set; } = true;

        public TestEvents Events { get; } = new();

        public void Tell(string text, bool error) => Told.Add((text, error));

        public bool Ask(string text, string title)
        {
            Asked.Add((text, title));
            return Answer;
        }

        public InstallResult Install(Func<IInstallEvents, CancellationToken, InstallResult> installation) =>
            installation(Events, TestContext.Current.CancellationToken);
    }

    /// <summary>Runs the sample's installer silently with a command line, in the test's places.  No program is
    /// really started.</summary>
    private static int Run(TestInstallation test, Ui ui, string switches, SetupLog? log = null, Func<string, long?>? free = null)
    {
        var line = Line(switches);
        var language = test.Language();
        var appId = UninstallEntry.AppId(test.Package.Script, new SetupConstants(test.Places, language, line.Parameters));
        var what = new SilentInstallation(test.Package, test.Places, language, UninstallEntry.Read(test.Places, appId), line, test.SetupProgram)
        {
            Free = free,
            Change = request => request with
            {
                RetryDelay = TimeSpan.Zero,
                Start = program =>
                {
                    test.Started.Add(program);
                    return test.Starts(program) ? new ProgramStart(true, program.NoWait ? null : 0) : new ProgramStart(false);
                },
            },
        };

        return SilentSetup.Run(what, ui, log ?? SetupLog.None());
    }

    [Fact]
    public void ASilentInstallation_InstallsWhatNextOnEveryPageWouldGive()
    {
        using var test = TestInstallation.Sample();
        var ui = new Ui();

        Assert.Equal(SetupExit.Installed, Run(test, ui, "/VERYSILENT"));

        // The script's folder, its Start menu folder, and the tasks it ticks.
        Assert.True(File.Exists(test.App("Notes.txt")));
        Assert.True(File.Exists(test.App("unins000.exe")));
        Assert.True(File.Exists(test.Group("Sample Notes.lnk")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));
        Assert.False(File.Exists(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")));
        Assert.True(test.HasKey(@"Software\Classes\SampleNotes.note"));

        // The programs: the one offered on the last page is run, and the one marked skipifsilent is not.
        Assert.Equal(["Run SampleNotes.txt", "Run Setup.txt", "Run Readme.txt"], test.Started.Select(program => program.Description));
        Assert.Empty(ui.Told);
        Assert.Empty(ui.Asked);
    }

    [Fact]
    public void TheSwitches_ChooseTheFolderTheShortcutsAndTheTasks_AndTheNextRunKeepsThem()
    {
        using var test = TestInstallation.Sample();
        var folder = test.Files.Path(@"Chosen\Sample Notes");

        Assert.Equal(SetupExit.Installed, Run(test, new Ui(), $"/SILENT|/SUPPRESSMSGBOXES|/DIR={folder}|/NOICONS|/TASKS=startup"));

        Assert.True(File.Exists(Path.Combine(folder, "Notes.txt")));
        Assert.False(Directory.Exists(test.AppFolder));
        Assert.False(Directory.Exists(test.Group("")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")));
        Assert.False(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));
        Assert.False(test.HasKey(@"Software\Classes\SampleNotes.note"));

        // With no switch for them, the folder and the tasks are the earlier installation's.
        File.Delete(Path.Combine(folder, "Notes.txt"));
        Assert.Equal(SetupExit.Installed, Run(test, new Ui(), "/VERYSILENT"));

        Assert.True(File.Exists(Path.Combine(folder, "Notes.txt")));
        Assert.False(Directory.Exists(test.AppFolder));
        Assert.False(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));

        // And /MERGETASKS adds to them.
        Assert.Equal(SetupExit.Installed, Run(test, new Ui(), "/VERYSILENT|/MERGETASKS=desktopicon"));

        Assert.True(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")));
    }

    [Theory]
    [InlineData("/VERYSILENT", true)]
    [InlineData("/VERYSILENT|/SUPPRESSMSGBOXES", false)]
    public void AFolderThatCantBeUsed_EndsSetupWithExitCode1_AndIsReportedUnlessBoxesAreNotShown(string switches, bool told)
    {
        using var test = TestInstallation.Sample();
        var ui = new Ui();
        using var log = SetupLog.Kept();

        Assert.Equal(SetupExit.NotStarted, Run(test, ui, switches + "|/DIR=bad*name", log));

        Assert.Empty(test.Paths());
        Assert.Empty(ui.Asked);
        if (told) Assert.Equal(("Folder names cannot include any of the following characters:\r\n\r\n/ : * ? \" < > |", true), Assert.Single(ui.Told));
        else Assert.Empty(ui.Told);
    }

    [Fact]
    public void AStartMenuFoldersNameThatCantBeUsed_EndsSetupWithExitCode1_UnlessNoFolderIsMade()
    {
        using var test = TestInstallation.Sample();
        var ui = new Ui();

        Assert.Equal(SetupExit.NotStarted, Run(test, ui, "/VERYSILENT|/GROUP=Notes?"));
        Assert.True(Assert.Single(ui.Told).Error);
        Assert.Empty(test.Paths());

        Assert.Equal(SetupExit.Installed, Run(test, new Ui(), "/VERYSILENT|/GROUP=Notes?|/NOICONS"));
    }

    /// <summary>The wizard asks before it installs into a folder that is there.  A silent installation doesn't, with
    /// message boxes shown or not, as an installer Inno Setup made doesn't (checked 31 December 2026).</summary>
    [Fact]
    public void AFolderThatIsThereAlready_IsUsedWithoutAQuestion()
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Mine.txt"), "somebody's own");
        var ui = new Ui();

        Assert.Equal(SetupExit.Installed, Run(test, ui, "/SILENT"));

        Assert.Empty(ui.Asked);
        Assert.Empty(ui.Told);
        Assert.True(File.Exists(test.App("Notes.txt")));
        Assert.Equal("somebody's own", File.ReadAllText(test.App("Mine.txt")));
    }

    [Theory]
    [InlineData("/VERYSILENT", false, SetupExit.CancelledBefore, 1)]
    [InlineData("/VERYSILENT", true, SetupExit.Installed, 1)]
    [InlineData("/VERYSILENT|/SUPPRESSMSGBOXES", false, SetupExit.Installed, 0)]
    public void TooLittleRoom_IsAskedAbout_AndTheFixedAnswerIsYes(string switches, bool answer, int exitCode, int asked)
    {
        using var test = TestInstallation.Sample();
        var ui = new Ui { Answer = answer };

        Assert.Equal(exitCode, Run(test, ui, switches, free: _ => 10));

        Assert.Equal(asked, ui.Asked.Count);
        if (asked > 0)
        {
            Assert.StartsWith("Setup requires at least ", ui.Asked[0].Text);
            Assert.Equal("Not Enough Disk Space", ui.Asked[0].Title);
        }

        Assert.Equal(exitCode == SetupExit.Installed, File.Exists(test.App("Notes.txt")));
    }

    [Fact]
    public void AFileThatCantBeWritten_StopsTheInstallation_WhenBoxesAreNotShown()
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Notes.txt"), "open in another program");
        var ui = new Ui();
        ui.Events.Answer = _ => FileAnswer.Skip;
        using var log = SetupLog.Kept();
        var before = test.Everything();
        int exitCode;
        using (new FileStream(test.App("Notes.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            exitCode = Run(test, ui, "/VERYSILENT|/SUPPRESSMSGBOXES", log);

        // The fixed answer is to stop: everything is put back, nobody is asked, and the exit code is 5.
        Assert.Equal(SetupExit.CancelledInstalling, exitCode);
        Assert.Empty(ui.Events.Problems);
        Assert.Empty(ui.Told);
        Assert.Equal(before, test.Everything());
        Assert.Contains(Lines(log, test), line => line.EndsWith("Fixed answer, as message boxes are not shown: stop the installation"));
    }

    [Fact]
    public void AFileThatCantBeWritten_IsAskedAbout_WhenBoxesAreShown()
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Notes.txt"), "open in another program");
        var ui = new Ui();
        ui.Events.Answer = _ => FileAnswer.Skip;
        int exitCode;
        using (new FileStream(test.App("Notes.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
            exitCode = Run(test, ui, "/VERYSILENT");

        Assert.Equal(SetupExit.Installed, exitCode);
        Assert.Equal(test.App("Notes.txt"), Assert.Single(ui.Events.Problems).Path);
        Assert.Equal("open in another program", File.ReadAllText(test.App("Notes.txt")));
        Assert.True(File.Exists(test.App(@"Program\SampleNotes.txt")));
    }

    [Theory]
    [InlineData("/VERYSILENT", true)]
    [InlineData("/SILENT|/SUPPRESSMSGBOXES", false)]
    public void AnInstallationThatFails_EndsWithExitCode4_AndIsReportedUnlessBoxesAreNotShown(string switches, bool told)
    {
        using var test = TestInstallation.Sample();

        // The record can't be written: a folder has its name.
        Directory.CreateDirectory(test.App("unins000.mfi"));
        var ui = new Ui();
        using var log = SetupLog.Kept();

        Assert.Equal(SetupExit.FailedInstalling, Run(test, ui, switches, log));

        Assert.False(File.Exists(test.App("Notes.txt")));
        if (told)
        {
            var (text, error) = Assert.Single(ui.Told);
            Assert.True(error);
            Assert.EndsWith("Setup was not completed.\r\n\r\nPlease correct the problem and run Setup again.", text);
        }
        else
        {
            Assert.Empty(ui.Told);
        }

        var lines = Lines(log, test);
        Assert.Contains(lines, line => line.StartsWith("Failed: "));
        Assert.Contains("Undoing what was done", lines);
    }

    [Theory]
    [InlineData("/VERYSILENT", 1)]
    [InlineData("/VERYSILENT|/SUPPRESSMSGBOXES", 0)]
    public void AProgramThatCantBeStarted_IsReportedUnlessBoxesAreNotShown_AndTheInstallationStands(string switches, int notices)
    {
        using var test = TestInstallation.Sample();
        test.Starts = program => program.Description != "Run Setup.txt";
        var ui = new Ui();
        using var log = SetupLog.Kept();

        Assert.Equal(SetupExit.Installed, Run(test, ui, switches, log));

        Assert.Equal(notices, ui.Events.Notices.Count);
        Assert.Contains(Lines(log, test), line => line.EndsWith(@"Could not start <app>\Program\Setup.txt ([Run])"));
    }

    [Fact]
    public void AScriptWithCode_AndNothingToRunIt_EndsWithExitCode1()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """
            [Files]
            Source: "A.txt"; DestDir: "{app}"

            [Code]
            function Ready: Boolean;
            begin
              Result := True;
            end;
            """, ("A.txt", "a"));
        var ui = new Ui();

        Assert.Equal(SetupExit.NotStarted, Run(test, ui, "/VERYSILENT"));

        Assert.Empty(test.Paths());
        Assert.Empty(ui.Told);
    }

    // AppMutex (TDD 6.3)

    private static (ScriptModel Script, WizardTexts Texts) WithMutex(string? names)
    {
        var script = TestScript.Model(names is null ? Setup : Setup.Replace("[Setup]", "[Setup]\r\nAppMutex=" + names));
        var language = English(script);
        return (script, new WizardTexts(script, language, new SetupConstants(new WizardTests.NamedPlaces(), language)));
    }

    [Fact]
    public void AppMutex_CanNameSeveralMutexes()
    {
        Assert.Equal(["SampleNotesRunning", @"Global\SampleNotesRunning"], SetupStart.Mutexes(WithMutex(@"SampleNotesRunning, Global\SampleNotesRunning").Script));
        Assert.Empty(SetupStart.Mutexes(WithMutex(null).Script));
    }

    [Fact]
    public void AMutex_IsThere_WhileAProgramHoldsIt()
    {
        var name = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");

        Assert.False(SetupStart.MutexExists(name));
        using (new Mutex(initiallyOwned: false, name)) Assert.True(SetupStart.MutexExists(name));
        Assert.False(SetupStart.MutexExists(name));
    }

    [Fact]
    public void WithNoCopyRunning_NothingIsAsked()
    {
        var (script, texts) = WithMutex("SampleNotesRunning");
        var asked = 0;

        Assert.True(SetupStart.NoCopyRuns(script, texts, (_, _) => ++asked > 0, SetupLog.None(), exists: _ => false));
        Assert.True(SetupStart.NoCopyRuns(WithMutex(null).Script, texts, (_, _) => ++asked > 0, SetupLog.None(), exists: _ => true));
        Assert.Equal(0, asked);
    }

    [Fact]
    public void ARunningCopy_IsAskedAbout_AndOkLooksAgain()
    {
        var name = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var (script, texts) = WithMutex("SampleNotesNeverRunning," + name);
        var asked = new List<(string Text, string Title)>();
        using var log = SetupLog.Kept(() => Day);
        var running = new Mutex(initiallyOwned: false, name);
        try
        {
            // OK twice: the second time the program has been closed.
            var free = SetupStart.NoCopyRuns(script, texts, (text, title) =>
            {
                asked.Add((text, title));
                if (asked.Count == 2) running.Dispose();
                return true;
            }, log);

            Assert.True(free);
        }
        finally
        {
            running.Dispose();
        }

        Assert.Equal(2, asked.Count);
        Assert.Equal(("Setup has detected that Sample Notes is currently running.\r\n\r\nPlease close all instances of it now, then click OK to continue, or Cancel to exit.", "Setup"), asked[0]);
    }

    [Fact]
    public void ARunningCopy_EndsSetup_OnCancel_AndAtOnceWhenNothingIsAsked()
    {
        var (script, texts) = WithMutex("SampleNotesRunning");
        var asked = 0;
        using var log = SetupLog.Kept(() => Day);

        Assert.False(SetupStart.NoCopyRuns(script, texts, (_, _) => ++asked < 0, log, exists: _ => true));
        Assert.Equal(1, asked);

        Assert.False(SetupStart.NoCopyRuns(script, texts, ask: null, log, exists: _ => true));

        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);
        Assert.Equal([
            "The application is running: its mutex SampleNotesRunning is there (AppMutex)",
            "Answered: Cancel",
            "The application is running: its mutex SampleNotesRunning is there (AppMutex)",
            "Nothing is asked, so setup ends",
        ], Saved(log, files.Folder));
    }

    // The log (TDD 6.5)

    /// <summary>A kept log's lines without their times, and with the test's installation folder as &lt;app&gt;.</summary>
    private static List<string> Lines(SetupLog log, TestInstallation test) =>
        [.. Saved(log, test.Files.Folder).Select(line => line.Replace(test.AppFolder, "<app>"))];

    /// <summary>Writes a kept log to a file in a folder, and gives its lines without their times.</summary>
    private static List<string> Saved(SetupLog log, string folder)
    {
        var path = log.Save(folder, SetupLog.Setup);
        Assert.NotNull(path);
        log.Dispose();
        return [.. File.ReadAllLines(path).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..])];
    }

    [Fact]
    public void ALogInTheTemporaryFolder_IsNamedForTheDay_AndReplacesNone()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using (var first = SetupLog.Open(null, files.Folder, SetupLog.Setup, () => Day))
        {
            first.Line("One");
            first.Line("Two\r\nlines");
            Assert.Equal(files.Path("Setup Log 2026-12-31 #001.txt"), first.Path);
        }

        using (var second = SetupLog.Open(null, files.Folder, SetupLog.Setup, () => Day)) second.Line("Three");
        using (var uninstall = SetupLog.Open(null, files.Folder, SetupLog.Uninstall, () => Day)) uninstall.Line("Four");

        Assert.Equal(["2026-12-31 09:30:15.250   One", "2026-12-31 09:30:15.250   Two lines"], File.ReadAllLines(files.Path("Setup Log 2026-12-31 #001.txt")));
        Assert.Equal(["2026-12-31 09:30:15.250   Three"], File.ReadAllLines(files.Path("Setup Log 2026-12-31 #002.txt")));
        Assert.Equal(["2026-12-31 09:30:15.250   Four"], File.ReadAllLines(files.Path("Uninstall Log 2026-12-31 #001.txt")));
    }

    [Fact]
    public void ANamedLog_ReplacesTheFileThere_AndOneThatCantBeMadeIsAnError()
    {
        using var files = TestInstaller.Empty();
        var path = files.Write("setup.log", "An earlier log,\r\nof two lines.\r\n");

        using (var log = SetupLog.Open(path, files.Folder, SetupLog.Setup, () => Day)) log.Line("New");

        Assert.Equal(["2026-12-31 09:30:15.250   New"], File.ReadAllLines(path));
        Assert.Empty(Directory.GetFiles(files.Folder, "Setup Log*"));

        // In a folder that isn't there, with a name Windows can't use, and where a folder has the name.
        Assert.Throws<IOException>(() => SetupLog.Open(files.Path(@"None\setup.log"), files.Folder, SetupLog.Setup));
        Assert.Throws<IOException>(() => SetupLog.Open(files.Path("set*up.log"), files.Folder, SetupLog.Setup));
        Assert.Throws<IOException>(() => SetupLog.Open(files.Folder, files.Folder, SetupLog.Setup));
    }

    [Theory]
    [InlineData("/VERYSILENT", SetupExit.Installed, false)]
    [InlineData("/VERYSILENT", SetupExit.NotStarted, true)]
    [InlineData("/SILENT|/SUPPRESSMSGBOXES", SetupExit.CancelledInstalling, true)]
    [InlineData("", SetupExit.FailedInstalling, false)]
    [InlineData("/NORESTART", SetupExit.CancelledBefore, false)]
    public void WithoutLog_ASilentInstallationThatFails_LeavesALog_AndNothingElseDoes(string switches, int exitCode, bool left)
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);
        var line = Line(switches);

        using (var log = SetupStart.OpenLog(line, files.Folder, SetupLog.Setup))
        {
            SetupStart.Begin(log, SetupLog.Setup, @"C:\Downloads\SampleNotesSetup.exe", line);
            Assert.Null(log.Path);
            Assert.Equal(exitCode, SetupStart.End(log, line, exitCode, files.Folder));
        }

        var logs = Directory.GetFiles(files.Folder);
        if (!left)
        {
            Assert.Empty(logs);
            return;
        }

        var lines = File.ReadAllLines(Assert.Single(logs));
        Assert.StartsWith("Setup Log ", Path.GetFileName(logs[0]));
        Assert.EndsWith(@"   Setup started: C:\Downloads\SampleNotesSetup.exe", lines[0]);
        Assert.EndsWith($"   Exit code {exitCode}", lines[^1]);
    }

    [Fact]
    public void WithLog_TheLogIsWritten_HoweverSetupEnds_AndAnUninstallersIsNamedForIt()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        var line = Line("/LOG");
        using (var log = SetupStart.OpenLog(line, files.Folder, SetupLog.Setup)) SetupStart.End(log, line, SetupExit.Installed, files.Folder);
        using (SetupStart.OpenLog(line, files.Folder, SetupLog.Uninstall))
        {
        }

        var named = Line("/VERYSILENT|/LOG=" + files.Path("named.log"));
        using (var log = SetupStart.OpenLog(named, files.Folder, SetupLog.Setup)) SetupStart.End(log, named, SetupExit.FailedInstalling, files.Folder);

        // An uninstaller without /LOG keeps nothing, silent or not.
        var silent = Line("/VERYSILENT");
        using (var log = SetupStart.OpenLog(silent, files.Folder, SetupLog.Uninstall))
        {
            log.Line("Not kept");
            Assert.Null(log.Save(files.Folder, SetupLog.Uninstall));
        }

        Assert.Equal(["Setup Log", "Uninstall Log", "named.log"],
            Directory.GetFiles(files.Folder).Select(Path.GetFileName).Select(name => name!.Split(" 2")[0]).Order(StringComparer.Ordinal));
        Assert.EndsWith("   Exit code 4", File.ReadAllLines(files.Path("named.log"))[^1]);
    }

    [Fact]
    public void TheLogsFirstLines_HaveTheProgramTheSwitchesAndTheAccount_AndNoPassword()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);
        var line = Line(@"/VERYSILENT|/DIR=C:\Tools\Sample Notes|/PASSWORD=not for a log|/Password=");
        using var log = SetupLog.Kept(() => Day);

        SetupStart.Begin(log, SetupLog.Setup, @"C:\Downloads\SampleNotesSetup.exe", line);

        var lines = Saved(log, files.Folder);
        Assert.Equal(@"Setup started: C:\Downloads\SampleNotesSetup.exe", lines[0]);
        Assert.Equal("Command line: /VERYSILENT \"/DIR=C:\\Tools\\Sample Notes\" /PASSWORD=*** /Password=***", lines[1]);
        Assert.Equal($"Account: {Environment.UserName}, {(Environment.IsPrivilegedProcess ? "elevated" : "not elevated")}", lines[2]);
        Assert.StartsWith("Windows: ", lines[3]);
        Assert.Equal(4, lines.Count);
    }

    [Fact]
    public void ASilentInstallationsLog_HasWhatWasDecidedAndWhatWasDone()
    {
        using var test = TestInstallation.Sample();
        using var log = SetupLog.Kept(() => Day);

        Assert.Equal(SetupExit.Installed, Run(test, new Ui(), "/VERYSILENT|/SUPPRESSMSGBOXES|/NOICONS|/TASKS=startup", log));

        var lines = Lines(log, test);
        Assert.Equal([
            "A very silent installation: no window",
            "Message boxes are not shown, and take their fixed answers",
            "Installing into <app>",
            "No Start menu folder",
            "Tasks: startup",
        ], lines[..5]);
        Assert.Contains(@"Wrote <app>\Notes.txt", lines);
        Assert.Contains(@"Saved the uninstaller <app>\unins000.exe", lines);
        Assert.Contains(@"Saved the installation's record <app>\unins000.mfi", lines);
        Assert.Contains(lines, line => line.StartsWith(@"Wrote the uninstall entry HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\"));
        Assert.Contains(lines, line => line.StartsWith("Made the shortcut ") && line.EndsWith(@"userstartup\Sample Notes.lnk"));
        Assert.Contains(lines, line => line.StartsWith("Left out the shortcut ") && line.Contains("no Start menu folder"));
        Assert.Contains(lines, line => line.StartsWith(@"Set the registry value HKEY_CURRENT_USER\Software\Example Works\Sample Notes [InstallFolder]"));
        Assert.Contains(@"Started <app>\Program\SampleNotes.txt, not waited for ([Run])", lines);
        Assert.Contains(@"Ran <app>\Program\Setup.txt: exit code 0 ([Run])", lines);
        Assert.Contains(@"Left out {app}\Program\SampleNotes.txt: skipifsilent, in a silent installation ([Run])", lines);
        Assert.Contains(@"Ran <app>\Program\Readme.txt: exit code 0 ([Run])", lines);
        Assert.Equal("Installed", lines[^1]);
    }

    [Fact]
    public void AnUninstallationsLog_HasWhatWasRemoved()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon");
        var record = UninstallRecord.Read(test.App(Installer.RecordName));
        Assert.NotNull(record);
        var lines = new List<string>();

        var result = Uninstaller.Run(record, test.Places, progress: null, line => lines.Add(line.Replace(test.AppFolder, "<app>")));

        Assert.Empty(result.LeftBehind);
        Assert.Equal("Uninstalling Sample Notes from <app>", lines[0]);
        Assert.Contains(@"Deleted <app>\Notes.txt", lines);
        Assert.Contains(lines, line => line.StartsWith("Deleted ") && line.EndsWith(@"userdesktop\Sample Notes.lnk"));
        Assert.Contains(@"Removed the folder <app>\Program", lines);
        Assert.Contains(@"Removed the registry key HKEY_CURRENT_USER\Software\Example Works\Sample Notes", lines);
        Assert.Contains(lines, line => line.StartsWith(@"Removed the uninstall entry HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Uninstall\"));
        Assert.Equal("Everything the record lists is removed", lines[^1]);
    }
}
