using System.IO.Pipes;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Who an installation is for (TDD 5.4): the script's own way, the switches and the question that change it, the
/// earlier installation that settles it, and what the two setups of an installation for all users tell each other.
/// Nothing here asks Windows for administrator rights: that takes a person, and is checked by hand.
/// </summary>
public class InstallModeTests
{
    private static readonly DateTime Day = new(2026, 12, 31, 9, 30, 15, 250);

    private static ScriptModel Script(string directives) => TestScript.Model($"""
        [Setup]
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName=C:\Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        {directives.Replace("|", "\r\n")}
        """);

    private static SetupCommandLine Line(string switches) =>
        SetupCommandLine.Parse(switches.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    // The way chosen

    [Theory]
    // The script's own way: for everyone unless it has lowest.
    [InlineData("PrivilegesRequired=lowest", "", "", false, false, "Install mode: for the person running setup (the script's PrivilegesRequired)")]
    [InlineData("PrivilegesRequired=admin", "", "", true, false, "Install mode: for all users (the script's PrivilegesRequired)")]
    [InlineData("", "", "", true, false, "Install mode: for all users (the script's PrivilegesRequired)")]
    // A switch the script allows.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=commandline", "/ALLUSERS", "", true, false, "Install mode: for all users (/ALLUSERS)")]
    [InlineData("PrivilegesRequired=admin|PrivilegesRequiredOverridesAllowed=commandline", "/CURRENTUSER", "", false, false, "Install mode: for the person running setup (/CURRENTUSER)")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/ALLUSERS", "", true, false, "Install mode: for all users (/ALLUSERS)")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/CURRENTUSER /ALLUSERS", "", true, false, "Install mode: for all users (/ALLUSERS)")]
    // A switch wins over an earlier installation.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/CURRENTUSER", "all", false, false, "Install mode: for the person running setup (/CURRENTUSER)")]
    // The question, and the recommended choice in its place.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "", "", false, true, "Install mode: the script has the person asked, and recommends for the person running setup")]
    [InlineData("PrivilegesRequired=admin|PrivilegesRequiredOverridesAllowed=dialog", "/VERYSILENT", "", true, true, "Install mode: the script has the person asked, and recommends for all users")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/VERYSILENT /SUPPRESSMSGBOXES", "", false, false, "Install mode: for the person running setup, the recommended choice, as message boxes are not shown")]
    [InlineData("PrivilegesRequiredOverridesAllowed=commandline dialog", "/SILENT /SUPPRESSMSGBOXES", "", true, false, "Install mode: for all users, the recommended choice, as message boxes are not shown")]
    // /SUPPRESSMSGBOXES does nothing without a silent switch.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/SUPPRESSMSGBOXES", "", false, true, "Install mode: the script has the person asked, and recommends for the person running setup")]
    // An earlier installation, the script's own way first where there are two.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "", "all", true, false, "Install mode: for all users, as the earlier installation is")]
    [InlineData("PrivilegesRequired=admin|PrivilegesRequiredOverridesAllowed=dialog", "/SUPPRESSMSGBOXES", "one", false, false, "Install mode: for the person running setup, as the earlier installation is")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "", "all one", false, false, "Install mode: for the person running setup, as the earlier installation is")]
    [InlineData("PrivilegesRequired=admin|PrivilegesRequiredOverridesAllowed=dialog", "", "all one", true, false, "Install mode: for all users, as the earlier installation is")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog|UsePreviousPrivileges=no", "", "all", false, true, "Install mode: the script has the person asked, and recommends for the person running setup")]
    // Without the question an earlier installation changes nothing.
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=commandline", "", "all", false, false, "Install mode: for the person running setup (the script's PrivilegesRequired)")]
    [InlineData("PrivilegesRequired=lowest", "", "all", false, false, "Install mode: for the person running setup (the script's PrivilegesRequired)")]
    public void TheWayToInstall_IsASwitchs_AnEarlierInstallations_TheAnswers_OrTheScripts(
        string directives, string switches, string installed, bool allUsers, bool ask, string logged)
    {
        var earlier = installed.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        var choice = InstallMode.Choose(Script(directives), Line(switches), everyone => earlier.Contains(everyone ? "all" : "one"));

        Assert.Equal(allUsers, choice.AllUsers);
        Assert.Equal(ask, choice.Ask);
        Assert.Equal([logged], choice.Log);
    }

    [Theory]
    [InlineData("PrivilegesRequired=lowest", "/ALLUSERS", false, "/ALLUSERS")]
    [InlineData("PrivilegesRequired=admin", "/CURRENTUSER", true, "/CURRENTUSER")]
    [InlineData("", "/CURRENTUSER /ALLUSERS", true, "/ALLUSERS")]
    public void ASwitchTheScriptDoesntAllow_IsPassedOver_AndTheLogHasIt(string directives, string switches, bool allUsers, string named)
    {
        var choice = InstallMode.Choose(Script(directives), Line(switches), _ => false);

        Assert.Equal(allUsers, choice.AllUsers);
        Assert.False(choice.Ask);
        Assert.Equal(
        [
            $"{named} is passed over: the script doesn't allow it (PrivilegesRequiredOverridesAllowed)",
            $"Install mode: {InstallMode.Described(allUsers)} (the script's PrivilegesRequired)",
        ], choice.Log);
    }

    [Theory]
    [InlineData("PrivilegesRequired=lowest", "")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=commandline", "")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog", "/ALLUSERS")]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=dialog|UsePreviousPrivileges=no", "")]
    public void AnEarlierInstallation_IsLookedFor_OnlyWhereItSettlesTheWay(string directives, string switches)
    {
        var looked = 0;

        InstallMode.Choose(Script(directives), Line(switches), _ => ++looked > 0);

        Assert.Equal(0, looked);
    }

    [Theory]
    [InlineData("", true, false, false, true)]
    [InlineData("PrivilegesRequired=LOWEST", false, false, false, true)]
    [InlineData("PrivilegesRequired=admin|PrivilegesRequiredOverridesAllowed=commandline", true, false, true, true)]
    [InlineData("PrivilegesRequired=lowest|PrivilegesRequiredOverridesAllowed=Dialog|UsePreviousPrivileges=no", false, true, true, false)]
    [InlineData("PrivilegesRequiredOverridesAllowed=dialog commandline|UsePreviousPrivileges=yes", true, true, true, true)]
    public void WhatAScriptAllows_IsReadFromItsDirectives(string directives, bool own, bool question, bool switches, bool earlier)
    {
        var script = Script(directives);

        Assert.Equal(own, InstallMode.ScriptsOwn(script));
        Assert.Equal(question, InstallMode.AllowsQuestion(script));
        Assert.Equal(switches, InstallMode.AllowsSwitches(script));
        Assert.Equal(earlier, InstallMode.UsesEarlier(script));
    }

    [Fact]
    public void AnEarlierInstallation_IsReadUnderTheRootNamed_WhoeverThePlacesAreFor()
    {
        using var files = TestInstaller.Empty();
        using var places = new TestPlaces(files.Folder);
        const string Id = "SampleNotesEitherWay";
        using (var key = places.Root(RegistryRoot.Hklm).CreateSubKey(UninstallEntry.KeyPath(Id)))
        {
            key.SetValue("Inno Setup: App Path", @"C:\Program Files\Sample Notes");
            key.SetValue("Inno Setup: Language", "nl");
        }

        var everyones = UninstallEntry.Read(places, Id, allUsers: true);

        Assert.NotNull(everyones);
        Assert.Equal(@"C:\Program Files\Sample Notes", everyones.AppFolder);
        Assert.Equal("nl", everyones.Language);
        Assert.Null(UninstallEntry.Read(places, Id, allUsers: false));
        Assert.Null(UninstallEntry.Read(places, Id));
    }

    // The compiler

    [Theory]
    [InlineData("Sample Notes", false)]
    [InlineData("{{8F2B6C14-7A3D-4E59-9B0C-D1E5A7F3C926}", false)]
    [InlineData("{{8F2B6C14}{{", false)]
    [InlineData("", false)]
    [InlineData("{param:Id|SampleNotes}", true)]
    [InlineData("Sample{{Notes}{code:Edition}", true)]
    [InlineData("SampleNotes{", true)]
    public void ATextHasAConstant_UnlessItsBracesAreDoubled(string text, bool expected)
    {
        Assert.Equal(expected, Constants.HasConstant(text));
    }

    private const string ModeSetup = """
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName={autopf}\Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        [Files]
        Source: "Note.txt"; DestDir: "{app}"
        """;

    [Fact]
    public void AConstantInAppId_WithTheQuestion_NeedsUsePreviousPrivilegesNo()
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", "[Setup]\r\nPrivilegesRequired=lowest\r\nAppId={param:Id|SampleNotes}\r\nPrivilegesRequiredOverridesAllowed=dialog\r\n" + ModeSetup);

        var error = test.Error(script);

        Assert.Equal("MI718", error.Id);
        Assert.Equal(new Origin(script, 3), error.Origin);
        Assert.Contains("UsePreviousPrivileges=no", error.Message);
    }

    [Theory]
    // The braces of an id are doubled, and are no constant.
    [InlineData("AppId={{8F2B6C14-7A3D-4E59-9B0C-D1E5A7F3C926}\r\nPrivilegesRequiredOverridesAllowed=dialog")]
    [InlineData("AppId={param:Id|SampleNotes}\r\nPrivilegesRequiredOverridesAllowed=dialog\r\nUsePreviousPrivileges=no")]
    [InlineData("AppId={param:Id|SampleNotes}\r\nPrivilegesRequiredOverridesAllowed=commandline")]
    [InlineData("AppId={param:Id|SampleNotes}")]
    [InlineData("PrivilegesRequiredOverridesAllowed=dialog")]
    public void AnAppIdSetupCanLookFor_OrAScriptThatDoesntLook_Compiles(string directives)
    {
        using var test = TestInstaller.Empty();
        test.Write("Note.txt", "A note.");
        var script = test.Write("Sample.iss", "[Setup]\r\n" + directives + "\r\n" + ModeSetup);

        var result = test.Compile(script);

        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
    }

    [Theory]
    [InlineData("AllUsers", true, false)]
    [InlineData("InstallMode", false, true)]
    public void TheSamples_Compile_AndInstallAsTheirScriptsHaveIt(string name, bool allUsers, bool asks)
    {
        using var test = TestInstallation.Sample(name);

        var choice = InstallMode.Choose(test.Package.Script, Line(""), _ => false);

        Assert.Equal(allUsers, choice.AllUsers);
        Assert.Equal(asks, choice.Ask);
    }

    // The command line

    [Fact]
    public void TheSwitchASetupGivesItsCopy_IsRead_AndKeptFromTheScriptsCode()
    {
        Assert.Equal("multifariousInstaller-1f", Line("/VERYSILENT /ELEVATEDBY=multifariousInstaller-1f").ElevatedBy);
        Assert.Equal("4812", Line("/elevatedby=4812").ElevatedBy);
        Assert.Null(Line("/VERYSILENT").ElevatedBy);
        Assert.Null(Line("/ELEVATEDBY=").ElevatedBy);

        Assert.Equal(["/SILENT", "/Name=value", "/ELEVATED"],
            SetupCommandLine.WithoutOwn(["/SILENT", "/ELEVATEDBY=pipe", @"/copyof=C:\Notes\unins000.exe", "/STARTEDBY=4812", "/Name=value", "/ELEVATED"]));
    }

    // One log for two setups

    private static string[] Lines(string file) =>
        [.. File.ReadAllLines(file).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..])];

    [Fact]
    public void ALogWithAFile_IsHandedOver_AndTheNextSetupAddsToIt()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using var first = SetupLog.Open(files.Path("setup.log"), files.Folder, SetupLog.Setup, () => Day);
        first.Line("One");
        var handed = first.HandOver();

        Assert.Equal(files.Path("setup.log"), handed.File);
        Assert.Empty(handed.Kept);
        Assert.False(handed.Keeps);
        Assert.Same(handed, first.HandOver());

        // The first writes nothing more, and saves no file of its own.
        first.Line("Lost");
        Assert.Equal(files.Path("setup.log"), first.Save(files.Folder, SetupLog.Setup));

        using (var second = SetupLog.Continue(handed, () => Day))
        {
            Assert.Equal(files.Path("setup.log"), second.Path);
            second.Line("Two");
            second.Line("Exit code 0");
        }

        first.Line("Exit code 0");
        Assert.Equal(["One", "Two", "Exit code 0"], Lines(files.Path("setup.log")));
        Assert.Equal([files.Path("setup.log")], Directory.GetFiles(files.Folder));
    }

    [Fact]
    public void ALogHandedOverAndNotGoneOnWith_IsTakenBack()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using (var log = SetupLog.Open(null, files.Folder, SetupLog.Setup, () => Day))
        {
            log.Line("One");
            log.HandOver();
            log.Line("Lost");
            log.TakeBack();
            log.TakeBack();
            log.Line("Two");
        }

        Assert.Equal(["One", "Two"], Lines(files.Path("Setup Log 2026-12-31 #001.txt")));

        // A log that keeps its lines keeps them again.
        string? saved;
        using (var kept = SetupLog.Kept(() => Day))
        {
            kept.Line("One");
            kept.HandOver();
            kept.Line("Lost");
            kept.TakeBack();
            kept.Line("Two");
            saved = kept.Save(files.Folder, SetupLog.Setup);
        }

        Assert.Equal(files.Path("Setup Log 2026-12-31 #002.txt"), saved);
        Assert.Equal(["One", "Two"], Lines(saved!));
    }

    [Fact]
    public void ALogThatKeepsItsLines_HandsThemOver_AndTheNextSetupWritesThemIfItFails()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using var first = SetupLog.Kept(() => Day);
        first.Line("One");
        var handed = first.HandOver();

        Assert.Null(handed.File);
        Assert.True(handed.Keeps);
        Assert.Equal(["2026-12-31 09:30:15.250   One"], handed.Kept);
        Assert.Null(first.Save(files.Folder, SetupLog.Setup));

        string? saved;
        using (var second = SetupLog.Continue(handed, () => Day))
        {
            second.Line("Two");
            Assert.Null(second.Path);
            saved = second.Save(files.Folder, SetupLog.Setup);
            second.Line("Three");
        }

        Assert.Equal(files.Path("Setup Log 2026-12-31 #001.txt"), saved);
        Assert.Equal(["One", "Two", "Three"], Lines(saved!));
    }

    [Fact]
    public void ALogThatKeepsItsLines_WritesNoneOfTheFirstSetups_WhenThatOneFailsAfterHandingOver()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using var first = SetupLog.Kept(() => Day);
        first.Line("One");
        first.HandOver();
        first.Line("Lost");

        Assert.Null(first.Save(files.Folder, SetupLog.Setup));
        Assert.Empty(Directory.GetFiles(files.Folder));
    }

    [Fact]
    public void ALogThatWritesNothing_StaysOne_AndAFileThatCantBeOpenedIsAnError()
    {
        using var files = TestInstaller.Empty();
        Directory.CreateDirectory(files.Folder);

        using var none = SetupLog.None();
        var handed = none.HandOver();
        Assert.Equal((null, false), (handed.File, handed.Keeps));

        using var second = SetupLog.Continue(handed);
        second.Line("One");
        Assert.Null(second.Save(files.Folder, SetupLog.Setup));
        Assert.Empty(Directory.GetFiles(files.Folder));

        Assert.Throws<IOException>(() => SetupLog.Continue(new LogHandOver(files.Path(@"None\setup.log"), [], false)));
        Assert.Throws<IOException>(() => SetupLog.Continue(new LogHandOver(files.Path("set*up.log"), [], false)));
    }

    // What the two setups tell each other

    /// <summary>The two ends of a pipe in one process: the first setup's, served on a thread of its own as the
    /// engine serves it, and the second setup's.</summary>
    private sealed class TwoSetups : IDisposable
    {
        private readonly NamedPipeServerStream server;
        private readonly Task serving;

        public TwoSetups(SetupHandOver handOver)
        {
            var name = "multifariousInstaller.Tests-" + Guid.NewGuid().ToString("N");
            server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            serving = Task.Run(() =>
            {
                server.WaitForConnection();
                ElevatedSetup.Serve(server, handOver, Run, Exec);
            }, TestContext.Current.CancellationToken);

            var client = new NamedPipeClientStream(".", name, PipeDirection.InOut);
            client.Connect(TimeSpan.FromSeconds(10));
            Second = new OriginalSetup(client);
        }

        /// <summary>The second setup's end.</summary>
        public OriginalSetup Second { get; }

        /// <summary>What the first setup was asked to start, one a line.</summary>
        public List<string> Asked { get; } = [];

        private ProgramStart Run(ProgramToRun program)
        {
            lock (Asked) Asked.Add($"run {program.Filename} nowait={program.NoWait}");
            return program.Filename.EndsWith("None.exe", StringComparison.Ordinal) ? new ProgramStart(false)
                : new ProgramStart(true, program.NoWait ? null : 5);
        }

        private bool Exec(string file, string parameters, string folder, int show, bool wait, out int code)
        {
            lock (Asked) Asked.Add($"exec {file} [{parameters}] in [{folder}] show={show} wait={wait}");
            var there = !file.EndsWith("None.exe", StringComparison.Ordinal);
            code = there ? 7 : 2;
            return there;
        }

        /// <summary>Whether the first setup stopped serving, which it does when the pipe is closed.</summary>
        public bool Ended() => serving.Wait(TimeSpan.FromSeconds(10));

        /// <summary>The first setup's end goes, as when that setup is ended.</summary>
        public void EndFirst() => server.Dispose();

        public void Dispose()
        {
            Second.Dispose();
            server.Dispose();
        }
    }

    [Theory]
    [InlineData(@"C:\Logs\setup.log", false)]
    [InlineData(null, true)]
    [InlineData(null, false)]
    public void TheSecondSetup_IsToldTheLanguage_AndHandedTheLog(string? file, bool keeps)
    {
        string[] kept = keeps ? ["2026-12-31 09:30:15.250   Setup started", "2026-12-31 09:30:15.250   Language: ar, العربية"] : [];

        using var two = new TwoSetups(new SetupHandOver("ar", new LogHandOver(file, kept, keeps)));

        Assert.Equal("ar", two.Second.HandOver.Language);
        Assert.Equal(file, two.Second.HandOver.Log.File);
        Assert.Equal(keeps, two.Second.HandOver.Log.Keeps);
        Assert.Equal(kept, two.Second.HandOver.Log.Kept);
    }

    [Fact]
    public void TheSecondSetup_HasTheFirstStartPrograms_AndIsToldHowEachWent()
    {
        using var two = new TwoSetups(new SetupHandOver("en", new LogHandOver(null, [], false)));

        Assert.Equal(new ProgramStart(true), two.Second.Start(new ProgramToRun(@"C:\Notes\Notes.exe", "Launch Sample Notes", NoWait: true) { AsOriginalUser = true }));
        Assert.Equal(new ProgramStart(true, 5), two.Second.Start(new ProgramToRun(@"C:\Notes\Readme.exe", "", NoWait: false)));
        Assert.Equal(new ProgramStart(false), two.Second.Start(new ProgramToRun(@"C:\Notes\None.exe", "", NoWait: false)));

        Assert.True(two.Second.Exec(@"C:\Tools\Tool.exe", "/show \"a b\"", @"C:\Tools", 5, true, out var code));
        Assert.Equal(7, code);
        Assert.False(two.Second.Exec(@"C:\Tools\None.exe", "", "", 0, false, out code));
        Assert.Equal(2, code);

        Assert.Equal(
        [
            @"run C:\Notes\Notes.exe nowait=True",
            @"run C:\Notes\Readme.exe nowait=False",
            @"run C:\Notes\None.exe nowait=False",
            @"exec C:\Tools\Tool.exe [/show ""a b""] in [C:\Tools] show=5 wait=True",
            @"exec C:\Tools\None.exe [] in [] show=0 wait=False",
        ], two.Asked);

        // The second setup ends, and the first stops serving.
        two.Second.Dispose();
        Assert.True(two.Ended(), "The first setup went on serving a pipe that was closed.");
    }

    [Fact]
    public void WhenTheFirstSetupHasGone_NoProgramIsStarted()
    {
        using var two = new TwoSetups(new SetupHandOver("en", new LogHandOver(null, [], false)));
        two.EndFirst();
        Assert.True(two.Ended(), "The first setup went on serving a pipe that was closed.");

        Assert.Equal(new ProgramStart(false), two.Second.Start(new ProgramToRun(@"C:\Notes\Notes.exe", "", NoWait: true)));
        Assert.False(two.Second.Exec(@"C:\Tools\Tool.exe", "", "", 0, true, out var code));
        Assert.Equal(0, code);
        Assert.Empty(two.Asked);
    }

    [Fact]
    public void WhatIsNotAFirstSetupsWord_IsRefused()
    {
        // Another layout's number, nothing at all, and a count that can't be one.
        Assert.Throws<InvalidDataException>(() => new OriginalSetup(new MemoryStream(BitConverter.GetBytes(ElevatedSetup.Layout + 1))));
        Assert.ThrowsAny<IOException>(() => new OriginalSetup(new MemoryStream()));

        var bytes = new MemoryStream();
        using (var writer = new BinaryWriter(bytes, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(ElevatedSetup.Layout);
            writer.Write("en");
            writer.Write(false);
            writer.Write("");
            writer.Write(true);
            writer.Write(-1);
        }

        Assert.Throws<InvalidDataException>(() => new OriginalSetup(new MemoryStream(bytes.ToArray())));
    }
}
