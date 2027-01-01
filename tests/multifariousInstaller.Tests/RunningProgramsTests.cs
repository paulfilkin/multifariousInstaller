using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Running programs (TDD 6.3): what the script and the switches have setup do about them, the files looked at, the
/// closing before an installation and the starting again after it, a silent installation's fixed answers, and the
/// uninstaller's look for the application by its mutex.  A stand-in finds and closes the programs, so none is really
/// closed; the Restart Manager itself is only asked about a file nothing uses.
/// </summary>
public class RunningProgramsTests
{
    private const string Script = TestInstallation.Setup + """
        [Files]
        Source: "Notes.exe"; DestDir: "{app}"; Flags: ignoreversion
        Source: "Library.dll"; DestDir: "{app}\Parts"; Flags: ignoreversion
        Source: "Help.chm"; DestDir: "{app}"; Flags: ignoreversion
        Source: "Notes.txt"; DestDir: "{app}"; Flags: ignoreversion

        [InstallDelete]
        Type: files; Name: "{app}\Old*.dll"
        Type: files; Name: "{app}\Old.txt"
        Type: dirifempty; Name: "{app}\Drafts"

        [Run]
        Filename: "{app}\Notes.exe"; Flags: nowait
        Filename: "{app}\Notes.exe"; Description: "Start Sample Notes"; Flags: nowait postinstall

        """;

    private const string NotClosed =
        "Setup was unable to automatically close all applications. It is recommended that you close all applications using files that need to be updated by Setup before continuing.";

    private static TestInstallation Sample(string script = Script) => TestInstallation.Of(script,
        ("Notes.exe", "A program stands here."), ("Library.dll", "A library stands here."), ("Help.chm", "Help stands here."), ("Notes.txt", "Notes."));

    /// <summary>The sample with an earlier version in its folder: the files the installation replaces and deletes,
    /// and some it leaves alone.</summary>
    private static TestInstallation Upgrade(string script = Script)
    {
        var test = Sample(script);
        Directory.CreateDirectory(test.App("Parts"));
        foreach (var name in new[] { "Notes.exe", @"Parts\Library.dll", "Help.chm", "Notes.txt", "OldOne.dll", "OldTwo.DLL", "Old.txt", "Other.dll" })
            File.WriteAllText(test.App(name), "An earlier version.");
        return test;
    }

    /// <summary>Finds the programs a test names and closes them as the test has it.  Nothing is really closed.</summary>
    private sealed class Closer(List<string> did) : IProgramCloser
    {
        public List<string> Running { get; init; } = ["Sample Notes"];

        /// <summary>The files of each look.</summary>
        public List<IReadOnlyList<string>> Looked { get; } = [];

        /// <summary>How each try at closing goes, in order; when it runs out, the programs close.</summary>
        public Queue<bool> Closes { get; } = new();

        public bool Disposed { get; private set; }

        public IReadOnlyList<string> Find(IReadOnlyList<string> files, Action<string>? log)
        {
            Looked.Add([.. files]);
            return Running;
        }

        public bool Close(bool force)
        {
            did.Add(force ? "close, forced" : "close");
            return Closes.Count == 0 || Closes.Dequeue();
        }

        public bool Restart()
        {
            did.Add("restart");
            return true;
        }

        public void Dispose() => Disposed = true;
    }

    // What the script and the switches ask for

    /// <summary>As installers Inno Setup made do (checked 1 January 2027): a switch changes what the script has,
    /// and forcing closes nothing where nothing is closed.</summary>
    [Theory]
    [InlineData(null, null, null, null, true, false, true)]
    [InlineData("yes", null, null, null, true, false, true)]
    [InlineData("NO", null, null, null, false, false, true)]
    [InlineData("force", null, null, null, true, true, true)]
    [InlineData("no", true, null, null, true, false, true)]
    [InlineData("no", null, true, null, false, true, true)]
    [InlineData("yes", false, null, null, false, false, true)]
    [InlineData("force", false, null, null, false, true, true)]
    [InlineData("force", null, false, null, true, false, true)]
    [InlineData("yes", null, true, null, true, true, true)]
    [InlineData("yes", null, null, false, true, false, false)]
    [InlineData("yes", null, null, true, true, false, true)]
    public void TheScriptAndTheSwitches_DecideWhatIsDone(string? directive, bool? close, bool? force, bool? restart,
        bool looks, bool forces, bool restarts)
    {
        Assert.Equal(new ClosingChoice(looks, forces, restarts), RunningPrograms.Choice(directive, close, force, restart));
    }

    [Theory]
    [InlineData("/NOCLOSEAPPLICATIONS", false, null, null)]
    [InlineData("/NOCLOSEAPPLICATIONS|/CLOSEAPPLICATIONS", true, null, null)]
    [InlineData("/CLOSEAPPLICATIONS|/NOCLOSEAPPLICATIONS", true, null, null)]
    [InlineData("/NOFORCECLOSEAPPLICATIONS", null, false, null)]
    [InlineData("/NOFORCECLOSEAPPLICATIONS|/FORCECLOSEAPPLICATIONS", null, true, null)]
    [InlineData("/FORCECLOSEAPPLICATIONS|/NOFORCECLOSEAPPLICATIONS", null, true, null)]
    [InlineData("/NORESTARTAPPLICATIONS", null, null, false)]
    [InlineData("/NORESTARTAPPLICATIONS|/RESTARTAPPLICATIONS", null, null, true)]
    [InlineData("/RESTARTAPPLICATIONS|/NORESTARTAPPLICATIONS", null, null, true)]
    public void OfTwoSwitchesForOneThing_TheOneThatTurnsItOnIsFollowed(string switches, bool? close, bool? force, bool? restart)
    {
        var line = SetupCommandLine.Parse(switches.Split('|'));

        Assert.Equal((close, force, restart), (line.CloseApplications, line.ForceCloseApplications, line.RestartApplications));
    }

    // The files looked at

    [Theory]
    [InlineData(@"C:\App\Notes.exe", true)]
    [InlineData(@"C:\App\Library.DLL", true)]
    [InlineData(@"C:\App\Help.chm", true)]
    [InlineData(@"C:\App\Notes.txt", false)]
    [InlineData(@"C:\App\Notes.exe.config", false)]
    [InlineData(@"C:\App\Notes", false)]
    public void ProgramsLibrariesAndHelpFiles_AreLookedAt(string path, bool looked)
    {
        Assert.Equal(looked, RunningPrograms.IsLookedAt(path));
    }

    [Fact]
    public void TheFilesLookedAt_AreTheOnesReplacedOrDeleted_ThatAreThere()
    {
        using var test = Upgrade();

        // Not the text files, not a file the script doesn't name, and not the folder of a dirifempty entry.
        Assert.Equal(
            new[] { "Help.chm", "Notes.exe", "OldOne.dll", "OldTwo.DLL", @"Parts\Library.dll" }.Select(test.App),
            RunningPrograms.Files(test.Request()).Order(StringComparer.OrdinalIgnoreCase));
    }

    [Fact]
    public void AFirstInstallation_HasNoFileToLookAt()
    {
        using var test = Sample();

        Assert.Empty(RunningPrograms.Files(test.Request()));
    }

    // The look

    [Fact]
    public void TheProgramsFound_AreTheInstallationsToClose()
    {
        using var test = Upgrade();
        var closer = new Closer([]) { Running = ["Sample Notes", "Sample Notes Helper"] };
        var log = new List<string>();

        var found = RunningPrograms.Look(test.Request(), new ClosingChoice(Look: true, Force: true, Restart: false), closer, listFiles: false, log.Add);

        Assert.NotNull(found);
        Assert.Equal((closer, true, false), (found.Closer, found.Force, found.Restart));
        Assert.Equal(["Sample Notes", "Sample Notes Helper"], found.Names);
        Assert.Equal(RunningPrograms.Files(test.Request()), Assert.Single(closer.Looked));
        Assert.Equal([
            "A running program uses a file that is replaced or deleted: Sample Notes",
            "A running program uses a file that is replaced or deleted: Sample Notes Helper",
        ], log);
    }

    [Fact]
    public void WithNothingFound_ThereIsNothingToClose()
    {
        using var test = Upgrade();
        var closer = new Closer([]) { Running = [] };
        var log = new List<string>();

        Assert.Null(RunningPrograms.Look(test.Request(), new ClosingChoice(true, false, true), closer, listFiles: false, log.Add));

        Assert.Single(closer.Looked);
        Assert.Equal(["No running program uses a file that is replaced or deleted (CloseApplications)"], log);
    }

    [Fact]
    public void NothingIsLookedFor_WhereTheScriptOrASwitchHasItSo_OrNoFileIsThere()
    {
        var closer = new Closer([]);
        var log = new List<string>();

        using (var test = Upgrade())
        {
            Assert.Null(RunningPrograms.Look(test.Request(), new ClosingChoice(Look: false, false, true), closer, listFiles: true, log.Add));
            Assert.Null(RunningPrograms.Look(test.Request(), new ClosingChoice(true, false, true), closer: null, listFiles: false, log.Add));
        }

        using (var first = Sample())
            Assert.Null(RunningPrograms.Look(first.Request(), new ClosingChoice(true, false, true), closer, listFiles: false, log.Add));

        Assert.Empty(closer.Looked);
        Assert.Equal([
            "Running programs are not looked for (CloseApplications)",
            "No file that is there already is replaced or deleted, so no running program is looked for",
        ], log);
    }

    [Fact]
    public void LogCloseApplications_ListsEachFileLookedAt()
    {
        using var test = Upgrade();
        var log = new List<string>();

        RunningPrograms.Look(test.Request(), new ClosingChoice(true, false, true), new Closer([]) { Running = [] }, listFiles: true, log.Add);

        Assert.Equal(RunningPrograms.Files(test.Request()).Select(file => "Looked at for a program using it: " + file), log.SkipLast(1));
    }

    // The installation: closed first, started again after [Run]

    /// <summary>An installation of the sample over its earlier version, with the programs to close, that notes in
    /// one list what is closed, written, run and started again.</summary>
    private static (InstallRequest Request, Closer Closer, List<string> Did, List<string> Log) Closing(TestInstallation test, bool force = false,
        bool restart = true)
    {
        var did = new List<string>();
        var log = new List<string>();
        var closer = new Closer(did);
        test.Events.OnWriting = path => did.Add("write " + Path.GetFileName(path));
        var request = test.Request() with
        {
            Close = new ProgramsToClose(closer, closer.Running, force, restart),
            Log = log.Add,
            Start = _ =>
            {
                did.Add("run");
                return new ProgramStart(true);
            },
        };
        return (request, closer, did, log);
    }

    [Fact]
    public void ThePrograms_AreClosedBeforeAnythingIsWritten_AndStartedAgainAfterRun()
    {
        using var test = Upgrade();
        var (request, _, did, log) = Closing(test);

        var result = test.Install(request);

        // The program offered on the last page is not run by a wizard's installation, so one is run.
        Assert.Equal(InstallOutcome.Installed, result.Outcome);
        Assert.Equal(["close", "write Notes.exe", "write Library.dll", "write Help.chm", "write Notes.txt", "run", "restart"], did);
        Assert.Equal("Closing applications...", test.Events.Statuses[0]);
        Assert.Equal("Restarting applications...", test.Events.Statuses[^1]);
        Assert.Empty(test.Events.Problems);
        Assert.Contains("Closing the running programs", log);
        Assert.Contains("Closed", log);
        Assert.Contains("Started the closed programs again that had asked Windows for it", log);
    }

    [Fact]
    public void Forced_TheProgramsAreClosedWithoutWaiting_AndWithNoRestartNoneIsStartedAgain()
    {
        using var test = Upgrade();
        var (request, _, did, log) = Closing(test, force: true, restart: false);

        Assert.Equal(InstallOutcome.Installed, test.Install(request).Outcome);

        Assert.Equal("close, forced", did[0]);
        Assert.DoesNotContain("restart", did);
        Assert.DoesNotContain("Restarting applications...", test.Events.Statuses);
        Assert.Contains("Closing the running programs, without waiting for one that doesn't close", log);
    }

    [Fact]
    public void WithNoProgramToClose_NothingIsClosedOrStarted()
    {
        using var test = Upgrade();

        Assert.Equal(InstallOutcome.Installed, test.Install().Outcome);

        Assert.DoesNotContain("Closing applications...", test.Events.Statuses);
        Assert.DoesNotContain("Restarting applications...", test.Events.Statuses);
    }

    /// <summary>As an installer Inno Setup made asks (checked 1 January 2027): the text, with the three answers a
    /// file that can't be written has.</summary>
    [Fact]
    public void AProgramThatDoesntClose_IsAskedAbout_AndTryingAgainClosesAgain()
    {
        using var test = Upgrade();
        var (request, closer, did, log) = Closing(test);
        closer.Closes.Enqueue(false);
        closer.Closes.Enqueue(false);
        test.Events.Answer = _ => FileAnswer.TryAgain;

        Assert.Equal(InstallOutcome.Installed, test.Install(request).Outcome);

        Assert.Equal(["close", "close", "close"], did.Take(3));
        Assert.Equal(2, test.Events.Problems.Count);
        Assert.Equal(new FileProblem(FileProblemKind.NotClosed, "", NotClosed), test.Events.Problems[0]);
        Assert.Equal(2, log.Count(line => line == "Not every program could be closed"));
    }

    [Fact]
    public void LeftRunning_TheInstallationGoesOn_AndTheOnesThatClosedAreStartedAgain()
    {
        using var test = Upgrade();
        var (request, closer, did, log) = Closing(test);
        closer.Closes.Enqueue(false);
        test.Events.Answer = _ => FileAnswer.Skip;

        Assert.Equal(InstallOutcome.Installed, test.Install(request).Outcome);

        Assert.Equal(1, did.Count(each => each == "close"));
        Assert.Equal("restart", did[^1]);
        Assert.Contains("Going on with them running", log);
        Assert.Equal("Notes.", File.ReadAllText(test.App("Notes.txt")));
    }

    [Fact]
    public void Stopped_NothingIsChanged_AndTheOnesThatClosedAreStartedAgain()
    {
        using var test = Upgrade();
        var (request, closer, did, _) = Closing(test);
        closer.Closes.Enqueue(false);
        var before = test.Everything();

        var result = test.Install(request);

        // The answer a test's events give unless it sets another is to stop.
        Assert.Equal(InstallOutcome.Cancelled, result.Outcome);
        Assert.Equal(["close", "restart"], did);
        Assert.Equal(before, test.Everything());
        Assert.Equal(["Closing applications...", "Rolling back changes...", "Restarting applications..."], test.Events.Statuses);
    }

    // A silent installation (TDD 6.2)

    private sealed class Quiet : ISilentUi
    {
        public List<string> Told { get; } = [];

        public TestEvents Events { get; } = new();

        public void Tell(string text, bool error) => Told.Add(text);

        public bool Ask(string text, string title) => true;

        public InstallResult Install(Func<IInstallEvents, CancellationToken, InstallResult> installation) =>
            installation(Events, TestContext.Current.CancellationToken);
    }

    private static int Silent(TestInstallation test, Closer? closer, string switches, Quiet? ui = null, SetupLog? log = null)
    {
        var line = SetupCommandLine.Parse(switches.Split('|'));
        var what = new SilentInstallation(test.Package, test.Places, test.Language(), Previous: null, line, test.SetupProgram)
        {
            Programs = closer,
            Change = request => request with { RetryDelay = TimeSpan.Zero, Start = _ => new ProgramStart(true) },
        };
        return SilentSetup.Run(what, ui ?? new Quiet(), log ?? SetupLog.None());
    }

    private static List<string> Lines(SetupLog log, TestInstallation test)
    {
        var path = log.Save(test.Files.Folder, SetupLog.Setup);
        Assert.NotNull(path);
        log.Dispose();
        return [.. File.ReadAllLines(path).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..])];
    }

    /// <summary>As installers Inno Setup made do (checked 1 January 2027).</summary>
    [Theory]
    [InlineData(null, "/VERYSILENT", "close, restart")]
    [InlineData(null, "/SILENT|/SUPPRESSMSGBOXES", "close, restart")]
    [InlineData(null, "/VERYSILENT|/NOCLOSEAPPLICATIONS", "")]
    [InlineData(null, "/VERYSILENT|/NOCLOSEAPPLICATIONS|/CLOSEAPPLICATIONS", "close, restart")]
    [InlineData(null, "/VERYSILENT|/FORCECLOSEAPPLICATIONS", "close, forced, restart")]
    [InlineData(null, "/VERYSILENT|/NORESTARTAPPLICATIONS", "close")]
    [InlineData("no", "/VERYSILENT", "")]
    [InlineData("no", "/VERYSILENT|/FORCECLOSEAPPLICATIONS", "")]
    [InlineData("no", "/VERYSILENT|/CLOSEAPPLICATIONS", "close, restart")]
    [InlineData("force", "/VERYSILENT", "close, forced, restart")]
    [InlineData("force", "/VERYSILENT|/NOFORCECLOSEAPPLICATIONS", "close, restart")]
    [InlineData("force", "/VERYSILENT|/NOCLOSEAPPLICATIONS", "")]
    public void ASilentInstallation_ClosesAndStartsAgainWithoutAQuestion_UnlessTheSwitchesChangeThat(string? directive, string switches, string done)
    {
        using var test = Upgrade(directive is null ? Script : Script.Replace("[Setup]", "[Setup]\r\nCloseApplications=" + directive));
        var did = new List<string>();
        var closer = new Closer(did);
        var ui = new Quiet();

        Assert.Equal(SetupExit.Installed, Silent(test, closer, switches, ui));

        Assert.Equal(done, string.Join(", ", did));
        Assert.Equal(done.Length > 0 ? 1 : 0, closer.Looked.Count);
        Assert.Empty(ui.Events.Problems);
        Assert.Empty(ui.Told);
        Assert.Equal("A program stands here.", File.ReadAllText(test.App("Notes.exe")));
    }

    [Fact]
    public void ASilentInstallation_WithNothingRunning_ClosesNothing()
    {
        using var test = Upgrade();
        var did = new List<string>();

        Assert.Equal(SetupExit.Installed, Silent(test, new Closer(did) { Running = [] }, "/VERYSILENT"));
        Assert.Equal(SetupExit.Installed, Silent(test, closer: null, "/VERYSILENT"));

        Assert.Empty(did);
    }

    [Fact]
    public void AProgramThatDoesntClose_StopsASilentInstallationThatShowsNoBoxes_WithExitCode5()
    {
        using var test = Upgrade();
        var did = new List<string>();
        var closer = new Closer(did);
        closer.Closes.Enqueue(false);
        var ui = new Quiet();
        using var log = SetupLog.Kept();
        var before = test.Everything();

        Assert.Equal(SetupExit.CancelledInstalling, Silent(test, closer, "/VERYSILENT|/SUPPRESSMSGBOXES", ui, log));

        Assert.Empty(ui.Events.Problems);
        Assert.Equal(before, test.Everything());
        var lines = Lines(log, test);
        Assert.Equal([
            "A running program uses a file that is replaced or deleted: Sample Notes",
            "Installing into " + test.AppFolder,
        ], lines.Where(line => line.StartsWith("A running program", StringComparison.Ordinal) || line.StartsWith("Installing into", StringComparison.Ordinal)));
        Assert.Equal([
            "Closing the running programs",
            "Not every program could be closed",
            "Fixed answer, as message boxes are not shown: stop the installation",
            "Cancelled",
        ], lines.SkipWhile(line => line != "Closing the running programs").Take(4));
    }

    [Fact]
    public void AProgramThatDoesntClose_IsAskedAboutInASilentInstallationThatShowsBoxes()
    {
        using var test = Upgrade();
        var closer = new Closer([]);
        closer.Closes.Enqueue(false);
        var ui = new Quiet();
        ui.Events.Answer = _ => FileAnswer.Skip;

        Assert.Equal(SetupExit.Installed, Silent(test, closer, "/VERYSILENT", ui));

        Assert.Equal(new FileProblem(FileProblemKind.NotClosed, "", NotClosed), Assert.Single(ui.Events.Problems));
    }

    // The uninstaller's look for the application (TDD 5.3)

    [Fact]
    public void TheRecord_KeepsTheMutexesAndTheTextTheUninstallerAsksWith()
    {
        using var test = Sample(Script.Replace("[Setup]", "[Setup]\r\nAppMutex=SampleNotesRunning, Global\\SampleNotesRunning"));
        test.Installed();

        var record = UninstallRecord.Read(test.App(Installer.RecordName))!;

        Assert.Equal(["SampleNotesRunning", @"Global\SampleNotesRunning"], record.Mutexes);
        Assert.Equal(
            "Uninstall has detected that Sample Notes is currently running.\r\n\r\nPlease close all instances of it now, then click OK to continue, or Cancel to exit.",
            record.Text("UninstallAppRunningError"));
    }

    [Fact]
    public void ARecordOfAScriptWithoutAppMutex_NamesNone_AndAnUpgradesAreTheLaterVersions()
    {
        using var test = Sample();
        test.Installed();
        var earlier = UninstallRecord.Read(test.App(Installer.RecordName))!;
        Assert.Empty(earlier.Mutexes);

        var later = new UninstallRecord
        {
            AppId = earlier.AppId, AppName = earlier.AppName, AppFolder = earlier.AppFolder, AllUsers = false, Language = earlier.Language, Items = [],
            Mutexes = ["SampleNotesRunning"],
        };

        Assert.Equal(["SampleNotesRunning"], later.After(earlier).Mutexes);
        Assert.Empty(earlier.After(later).Mutexes);
    }

    /// <summary>As an uninstaller Inno Setup made does (checked 1 January 2027): Cancel, or nothing to ask, ends it
    /// with nothing removed.</summary>
    [Fact]
    public void TheUninstaller_AsksWhileTheApplicationRuns_AndEndsOnCancelOrWithNothingToAsk()
    {
        using var test = Sample();
        string[] mutexes = ["SampleNotesRunning"];
        var asked = new List<(string Text, string Title)>();
        var log = SetupLog.Kept();

        // OK once, and the second look finds it gone.
        var there = true;
        Assert.True(SetupStart.NoCopyRuns(mutexes, "Close it.", "Sample Notes Uninstall", "the uninstaller", (text, title) =>
        {
            asked.Add((text, title));
            there = false;
            return true;
        }, log, exists: _ => there));
        Assert.Equal(("Close it.", "Sample Notes Uninstall"), Assert.Single(asked));

        Assert.False(SetupStart.NoCopyRuns(mutexes, "Close it.", "Sample Notes Uninstall", "the uninstaller", (_, _) => false, log, exists: _ => true));
        Assert.False(SetupStart.NoCopyRuns(mutexes, "Close it.", "Sample Notes Uninstall", "the uninstaller", ask: null, log, exists: _ => true));

        // A record that names no mutex asks nothing.
        Assert.True(SetupStart.NoCopyRuns([], "Close it.", "Sample Notes Uninstall", "the uninstaller", ask: null, log, exists: _ => true));

        Assert.Equal([
            "The application is running: its mutex SampleNotesRunning is there (AppMutex)",
            "Answered: OK, so the uninstaller looks again",
            "The application is running: its mutex SampleNotesRunning is there (AppMutex)",
            "Answered: Cancel",
            "The application is running: its mutex SampleNotesRunning is there (AppMutex)",
            "Nothing is asked, so the uninstaller ends",
        ], Lines(log, test));
    }

    // The Restart Manager itself

    [Fact]
    public void TheRestartManager_FindsNoProgram_UsingAFileNothingUses()
    {
        using var files = TestInstaller.Empty();
        var file = files.Write("Unused.dll", "Nothing uses this.");
        var log = new List<string>();
        using var manager = new RestartManager();

        Assert.Empty(manager.Find([file], log.Add));
        Assert.Empty(manager.Find([], log.Add));

        // With nothing found there is nothing to close or start.
        Assert.False(manager.Close(force: false));
        Assert.False(manager.Restart());
        Assert.Empty(log);
    }
}
