using System.Buffers.Binary;
using System.Diagnostics;
using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The published setup engine with an installer's data after it (TDD 7.2 and 9.2).  <c>MFI_ENGINE</c> names the
/// published engine, which takes a NativeAOT build to make; without the variable the test is skipped.  The engine is
/// run with <c>/CHECK</c>, which shows nothing: 0 for no data or good data read through to the end, 1 for data that
/// is cut short or changed.
/// </summary>
public class EngineTests
{
    private const string Variable = "MFI_ENGINE";

    [Fact]
    public void ThePublishedEngine_FindsItsData_ChecksIt_AndReadsItBack()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Sample();
        var result = test.Compile(change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;
        var bytes = File.ReadAllBytes(installer);

        // The engine alone, and the engine with its data.
        Assert.Equal(0, Check(engine!));
        Assert.Equal(0, Check(installer));

        // The script's version details and icon, on the real engine.
        Assert.Equal("Sample Notes Setup", FileVersionInfo.GetVersionInfo(installer).FileDescription);
        Assert.Equal(TestIcon.Picture(16), TestResources.Read(installer, TestResources.Icon, 1));

        // Cut short, and with one byte changed in the middle of the data.
        var engineLength = bytes.Length - DataLength(bytes);
        Assert.Equal(1, Check(test.WriteBytes("Cut.exe", bytes[..^1])));
        Assert.Equal(1, Check(test.WriteBytes("CutInHalf.exe", bytes[..((engineLength + bytes.Length) / 2)])));
        var changed = (byte[])bytes.Clone();
        changed[(engineLength + bytes.Length) / 2] ^= 0x01;
        Assert.Equal(1, Check(test.WriteBytes("Changed.exe", changed)));

        // Bytes after the data, as signing adds.
        Assert.Equal(0, Check(test.WriteBytes("Signed.exe", [.. bytes, .. new byte[(8 - bytes.Length % 8) % 8], .. new byte[9000]])));
    }

    /// <summary>
    /// An installer that can't start for its data writes a log, as one does that can't start for any other reason
    /// (TDD 6.5): a download that was cut short is a likely cause of a failed deployment, and a silent installation
    /// shows nothing.  The sample's installer cut short and with a byte changed, and the engine alone, which holds
    /// no data, are each run very silently: with <c>/LOG="file"</c>, without <c>/LOG</c>, which leaves a log in the
    /// temporary folder, and with a log that can't be made.  <c>/CHECK</c> and <c>/HELP</c> write none.  The
    /// temporary folder is the test's.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_WritesALog_WhenItsDataIsDamagedOrMissing()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Sample();
        var result = test.Compile(change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var bytes = File.ReadAllBytes(result.Installer!);
        var temporary = test.Path("Temp");
        Directory.CreateDirectory(temporary);
        const string Quiet = "/VERYSILENT /SUPPRESSMSGBOXES";
        const string Damaged = "The installer's data is damaged, so setup can't start";

        // A log's lines without their times.
        static List<string> Lines(string log) =>
            [.. File.ReadAllLines(log).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..])];

        // Cut short, with /LOG="file": the first lines, why setup can't start, and the exit code.
        var cut = test.WriteBytes("Cut.exe", bytes[..^1]);
        Assert.Equal(1, Run(cut, $"{Quiet} /LOG=\"{test.Path("cut.log")}\"", temporary));
        var lines = Lines(test.Path("cut.log"));
        Assert.Equal(6, lines.Count);
        Assert.Equal($"Setup started: {cut}", lines[0]);
        Assert.StartsWith("Command line: /VERYSILENT /SUPPRESSMSGBOXES /LOG=", lines[1]);
        Assert.StartsWith("Account: ", lines[2]);
        Assert.StartsWith("Windows: ", lines[3]);
        Assert.Equal([Damaged, "Exit code 1"], lines[4..]);
        Assert.Empty(Directory.GetFiles(temporary));

        // Without /LOG, a silent installation leaves its log in the temporary folder.
        Assert.Equal(1, Run(cut, Quiet, temporary));
        var kept = Assert.Single(Directory.GetFiles(temporary, "Setup Log *.txt"));
        Assert.Equal([Damaged, "Exit code 1"], Lines(kept)[^2..]);

        // A log that can't be made: exit code 1 still, and no other log in its place.
        Assert.Equal(1, Run(cut, $"{Quiet} /LOG=\"{test.Path(@"None\cut.log")}\"", temporary));
        Assert.False(Directory.Exists(test.Path("None")));
        Assert.Single(Directory.GetFiles(temporary));

        // /CHECK and /HELP are acted on before the data is judged, and write no log.
        Assert.Equal(1, Run(cut, $"/CHECK /LOG=\"{test.Path("check.log")}\"", temporary));
        Assert.Equal(0, Run(cut, $"/HELP {Quiet} /LOG=\"{test.Path("help.log")}\"", temporary));
        Assert.False(File.Exists(test.Path("check.log")));
        Assert.False(File.Exists(test.Path("help.log")));
        Assert.Single(Directory.GetFiles(temporary));

        // With one byte changed in the middle of the data.
        var changed = (byte[])bytes.Clone();
        changed[(bytes.Length - DataLength(bytes) + bytes.Length) / 2] ^= 0x01;
        Assert.Equal(1, Run(test.WriteBytes("Changed.exe", changed), $"{Quiet} /LOG=\"{test.Path("changed.log")}\"", temporary));
        Assert.Equal([Damaged, "Exit code 1"], Lines(test.Path("changed.log"))[^2..]);

        // The engine alone, which holds no installer's data.
        var alone = test.WriteBytes("Engine.exe", File.ReadAllBytes(engine!));
        Assert.Equal(1, Run(alone, $"{Quiet} /LOG=\"{test.Path("alone.log")}\"", temporary));
        lines = Lines(test.Path("alone.log"));
        Assert.Equal($"Setup started: {alone}", lines[0]);
        Assert.Equal(["This program holds no installer's data, so there is nothing to install", "Exit code 1"], lines[^2..]);
    }

    /// <summary>The number the C# compiler gives a project's icon in its program's resources.</summary>
    private const int EngineIcon = 32512;

    /// <summary>
    /// The published engine has the project's icon (TDD 7.1 and 8.1).  An installer from a script with no
    /// <c>SetupIconFile</c> keeps it, and has no other; one from a script with an icon of its own has that one, and
    /// nothing of the engine's.
    /// </summary>
    [Fact]
    public void AnInstaller_HasTheEnginesIcon_OrTheScripts_AndNeverBoth()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        // The engine: the icon's nine pictures, under the one group.
        var pictures = IconTests.Pictures();
        var group = TestResources.Read(engine!, TestResources.GroupIcon, EngineIcon);
        Assert.NotNull(group);
        Assert.Equal(pictures.Count, BitConverter.ToUInt16(group, 4));
        Assert.Null(TestResources.Read(engine!, TestResources.GroupIcon, 1));
        for (var i = 0; i < pictures.Count; i++) Assert.Equal(pictures[i].Picture, TestResources.Read(engine!, TestResources.Icon, i + 1));

        // A script that names no icon: the installer has the engine's, whole.
        using var plain = TestInstaller.Empty();
        plain.Write(@"Files\Notes.txt", "Notes\r\n");
        var script = plain.Write("Plain.iss", """
            [Setup]
            AppName=Sample Notes
            AppVersion=2.0.0
            DefaultDirName={autopf}\Sample Notes
            ArchitecturesInstallIn64BitMode=x64compatible

            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"

            [Files]
            Source: "Files\Notes.txt"; DestDir: "{app}"
            """);
        var kept = plain.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(kept.Succeeded, string.Join(Environment.NewLine, kept.Errors));
        Assert.Equal(group, TestResources.Read(kept.Installer!, TestResources.GroupIcon, EngineIcon));
        Assert.Null(TestResources.Read(kept.Installer!, TestResources.GroupIcon, 1));
        for (var i = 0; i < pictures.Count; i++) Assert.Equal(pictures[i].Picture, TestResources.Read(kept.Installer!, TestResources.Icon, i + 1));
        Assert.Equal(0, Check(kept.Installer!));

        // A script with an icon of two pictures: the installer has those two, and none of the engine's nine.
        using var own = TestInstaller.Sample();
        var replaced = own.Compile(change: request => request with { Engine = engine! });
        Assert.True(replaced.Succeeded, string.Join(Environment.NewLine, replaced.Errors));
        Assert.Null(TestResources.Read(replaced.Installer!, TestResources.GroupIcon, EngineIcon));
        var scripts = TestResources.Read(replaced.Installer!, TestResources.GroupIcon, 1);
        Assert.NotNull(scripts);
        Assert.Equal(2, BitConverter.ToUInt16(scripts, 4));
        Assert.Equal(TestIcon.Picture(16), TestResources.Read(replaced.Installer!, TestResources.Icon, 1));
        Assert.Equal(TestIcon.Picture(32), TestResources.Read(replaced.Installer!, TestResources.Icon, 2));
        Assert.Null(TestResources.Read(replaced.Installer!, TestResources.Icon, 3));
        Assert.Equal(0, Check(replaced.Installer!));
    }

    /// <summary>
    /// <c>/CHECKPAGES</c> (TDD 9.2): the published engine makes the language dialog and every page of the wizard from
    /// the sample <c>Wizard.iss</c>, saves a picture of each, and lists each page's controls in the order Tab takes.
    /// Nothing is installed.  <c>MFI_PAGES</c> names a folder to keep the pictures, the lists and the installer in,
    /// for looking at; without it they go with the test's folder.
    /// </summary>
    [Theory]
    [InlineData("en", 100, false)]
    [InlineData("en", 150, false)]
    [InlineData("nl", 100, false)]
    [InlineData("ar", 100, true)]
    [InlineData("ar", 150, true)]
    public void ThePublishedEngine_MakesEveryPage_AndNamesEveryControl(string language, int scale, bool rightToLeft)
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        // The sample has no icon, which a repository can't hold: one is made, and a copy of the script names it.
        using var test = TestInstaller.Empty();
        test.CopySample("Wizard");
        test.WriteBytes(@"Wizard\Notes.ico", TestIcon.File(16, 32, 48));
        var script = test.Write("WizardIcon.iss",
            File.ReadAllText(test.Path("Wizard.iss")).Replace("[Setup]", "[Setup]\r\nSetupIconFile=Wizard\\Notes.ico"));
        var result = test.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        var keep = Environment.GetEnvironmentVariable("MFI_PAGES");
        var folder = string.IsNullOrWhiteSpace(keep) ? test.Path("Pages") : Path.Combine(keep, $"{language}-{scale}");
        if (!string.IsNullOrWhiteSpace(keep))
        {
            Directory.CreateDirectory(keep);
            File.Copy(result.Installer!, Path.Combine(keep, Path.GetFileName(result.Installer!)), overwrite: true);
        }

        Assert.Equal(0, Run(result.Installer!, $"/CHECKPAGES=\"{folder}\" /LANG={language} /CHECKSCALE={scale}"));

        // A picture of the language dialog, of each page, and of a /SILENT installation's window, each as wide as
        // the wizard at that scale and its frame.
        string[] pictures = ["00-language", "01-welcome", "02-selectdir", "03-selectprogramgroup", "04-selecttasks", "05-ready", "06-preparing", "07-installing", "08-finished", "09-silent"];
        foreach (var picture in pictures)
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, picture + ".png"));
            Assert.Equal<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
            if (picture != "00-language") Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), 600 * scale / 100, 600 * scale / 100 + 60);
        }

        // Every control Tab stops at has a name for a screen reader.
        var list = File.ReadAllText(Path.Combine(folder, "pages.txt"));
        Assert.Contains("Controls a person can reach that have no name: 0", list);
        Assert.DoesNotContain("NO NAME", list);
        Assert.Contains($"Language: {language}" + (rightToLeft ? ", right to left" : ""), list);
        foreach (var picture in pictures) Assert.Contains($"== {picture}.png", list);

        // Each language is named in itself, whatever language the dialog is in.
        if (language != "en") return;

        // In English, the texts themselves: the header, a box named by the text before it, the tasks under their
        // groups, the Ready page's list, and the programs to start at the end.
        Assert.Contains("Window \"Setup - Sample Notes\"", list);
        Assert.Contains("Text          \"Select Destination Location\"", list);
        Assert.Contains("Box           \"To continue, click Next. If you would like to select a different folder, click Browse.\"  tab stop  holds \"", list);
        Assert.Contains("Button        \"Browse...\"  key R  tab stop", list);
        Assert.Contains("Tick box      \"Don't create a Start Menu folder\"  key D  not ticked  tab stop", list);
        Assert.Contains("Tick box      \"Create a desktop shortcut\"  key D  ticked  tab stop", list);
        Assert.Contains("Tick box      \"Start with Windows\"  key W  not ticked  tab stop", list);
        Assert.Contains("Button        \"Install\"  key I  tab stop", list);
        Assert.Contains("Text          \"Preparing to Install\"", list);
        Assert.Contains("Read-only box \"The following applications are using files that need to be updated by Setup. "
            + "It is recommended that you allow Setup to automatically close these applications. "
            + "After the installation has completed, Setup will attempt to restart the applications.\"  tab stop  holds \"Sample Notes\"", list);
        Assert.Contains("Choice        \"Automatically close the applications\"  key A  chosen  tab stop", list);
        Assert.Contains("Choice        \"Do not close the applications\"  key D  not chosen", list);
        Assert.DoesNotContain("not chosen  tab stop", list);
        Assert.Contains("Progress bar  \"", list);
        Assert.Contains("Tick box      \"Open the notes now\"  ticked  tab stop", list);
        Assert.Contains("Tick box      \"Run charmap.exe\"  ticked  tab stop", list);
        Assert.Contains("Button        \"Finish\"  key F  tab stop", list);
    }

    /// <summary>
    /// The published engine as an uninstaller (TDD 5.3): beside a record, with no installer's data.  The test makes
    /// the installation itself, in its own folder, with registry values under the tests' own key, and a record that
    /// lists them: the engine works on the computer's own registry, so nothing in the record is anybody else's.
    /// Run very silently it shows nothing, ends with exit code 0 when the installation is removed, and its copy in
    /// the temporary folder then removes the uninstaller and the folder.  The temporary folder is the test's too.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_Uninstalls_FromItsRecord_AndRemovesItsOwnFolder()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var keyPath = $@"Software\multifariousInstaller.Tests\{id}";
        var temporary = test.Path("Temp");
        Directory.CreateDirectory(temporary);
        try
        {
            var texts = Texts(test, "en");
            Installation(test, engine!, id, keyPath, texts);

            // A record with one byte changed is not acted on: exit code 1, and nothing removed.
            var bytes = File.ReadAllBytes(test.Path(@"App\unins000.mfi"));
            var changed = (byte[])bytes.Clone();
            changed[^40] ^= 0x01;
            File.WriteAllBytes(test.Path(@"App\unins000.mfi"), changed);
            Assert.Equal(1, Run(test.Path(@"App\unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES", temporary));
            Assert.True(File.Exists(test.Path(@"App\Notes.txt")));
            File.WriteAllBytes(test.Path(@"App\unins000.mfi"), bytes);

            // The whole of it.
            Assert.Equal(0, Run(test.Path(@"App\unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART", temporary));

            // What the record lists is gone by the time the exit code comes back, and what it doesn't list is not.
            Assert.False(File.Exists(test.Path(@"App\Notes.txt")));
            Assert.False(Directory.Exists(test.Path(@"App\Program")));
            Assert.False(File.Exists(test.Path(@"Shortcuts\Sample Notes.lnk")));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)!)
            {
                Assert.Equal(["Kept"], key.GetValueNames());
                Assert.Empty(key.GetSubKeyNames());
            }

            // The copy removes the uninstaller, the record and the folder once the uninstaller has ended.
            Assert.True(Gone(test.Path("App")), "The installation folder was not removed.");

            // The copy itself stays in the temporary folder, for a later uninstaller to clear.
            var copy = Assert.Single(Copies(temporary));
            Assert.Equal([Path.Combine(copy, "unins000.exe")], Directory.GetFiles(copy));

            // A second installation's uninstaller clears it, once it has ended.
            Assert.True(Deletable(Path.Combine(copy, "unins000.exe")), "The copy did not end.");
            Installation(test, engine!, id, keyPath, texts);
            Assert.Equal(0, Run(test.Path(@"App\unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES", temporary));
            Assert.True(Gone(test.Path("App")), "The installation folder was not removed.");
            Assert.False(Directory.Exists(copy));
            Assert.True(Deletable(Path.Combine(Assert.Single(Copies(temporary)), "unins000.exe")), "The copy did not end.");
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\multifariousInstaller.Tests", throwOnMissingSubKey: false);
            }
            catch (InvalidOperationException)
            {
                // Another test's key is still in it.
            }
        }
    }

    /// <summary>
    /// The question of who to install for (TDD 5.4), by <c>/CHECKPAGES</c>: the published engine makes it from the
    /// sample <c>InstallMode.iss</c>, after the language dialog and before the wizard's pages, with the script's
    /// own way first.  Nothing is installed, and Windows is asked for nothing.  With <c>MFI_PAGES</c> the pictures
    /// are kept in a folder named <c>installmode-</c>, the language and the scale.
    /// </summary>
    [Theory]
    [InlineData("en", 100, false)]
    [InlineData("en", 150, false)]
    [InlineData("nl", 100, false)]
    [InlineData("ar", 100, true)]
    [InlineData("ar", 150, true)]
    public void ThePublishedEngine_MakesTheInstallModeQuestion_AndNamesItsButtons(string language, int scale, bool rightToLeft)
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        test.CopySample("InstallMode");
        var result = test.Compile(test.Path("InstallMode.iss"), change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        var keep = Environment.GetEnvironmentVariable("MFI_PAGES");
        var folder = string.IsNullOrWhiteSpace(keep) ? test.Path("Pages") : Path.Combine(keep, $"installmode-{language}-{scale}");

        Assert.Equal(0, Run(result.Installer!, $"/CHECKPAGES=\"{folder}\" /LANG={language} /CHECKSCALE={scale}"));

        // The language dialog, the question, then the pages, numbered in that order.
        string[] pictures = ["00-language", "01-installmode", "02-welcome", "03-selectdir", "04-selectprogramgroup", "05-selecttasks", "06-ready", "07-preparing", "08-installing", "09-finished", "10-silent"];
        foreach (var picture in pictures)
        {
            var bytes = File.ReadAllBytes(Path.Combine(folder, picture + ".png"));
            Assert.Equal<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
        }

        var list = File.ReadAllText(Path.Combine(folder, "pages.txt"));
        Assert.Contains("Controls a person can reach that have no name: 0", list);
        Assert.DoesNotContain("NO NAME", list);
        Assert.Contains($"Language: {language}" + (rightToLeft ? ", right to left" : ""), list);
        foreach (var picture in pictures) Assert.Contains($"== {picture}.png", list);

        if (language != "en") return;

        // In English, the texts: the recommended way first, which is the script's own, then the other, then Cancel,
        // in the order Tab takes.
        Assert.Contains(string.Join(Environment.NewLine,
            "== 01-installmode.png",
            "Window \"Select Setup Install Mode\"",
            "  Text          \"Select install mode\"",
            "  Text          \"Sample Notes can be installed for you only, or for all users (requires administrative privileges).\"",
            "  Button        \"Install for me only (recommended)\"  key M  tab stop",
            "  Button        \"Install for all users\"  key A  tab stop",
            "  Button        \"Cancel\"  tab stop"), list);
    }

    /// <summary>
    /// A script that installs for all users (TDD 5.4), by <c>/CHECKPAGES</c>: the published engine makes the pages
    /// of the sample <c>AllUsers.iss</c> with everyone's folders, and no question.  <c>/CHECKPAGES</c> installs
    /// nothing and asks Windows for no rights; no test installs from this script, since that takes a person's
    /// answer to Windows.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_MakesAnAllUsersScriptsPages_WithEveryonesFolders()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        test.CopySample("AllUsers");
        var result = test.Compile(test.Path("AllUsers.iss"), change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));

        var keep = Environment.GetEnvironmentVariable("MFI_PAGES");
        var folder = string.IsNullOrWhiteSpace(keep) ? test.Path("Pages") : Path.Combine(keep, "allusers-en-100");

        Assert.Equal(0, Run(result.Installer!, $"/CHECKPAGES=\"{folder}\" /LANG=en /CHECKSCALE=100"));

        var list = File.ReadAllText(Path.Combine(folder, "pages.txt"));
        Assert.Contains("Controls a person can reach that have no name: 0", list);
        Assert.DoesNotContain("installmode", list);
        Assert.Contains("== 01-welcome.png", list);
        Assert.Contains($"holds \"{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Sample Notes All Users")}\"", list);
        Assert.Contains("\"Open Notepad\"", list);
    }

    /// <summary>
    /// The published engine installs silently (TDD 6): a script of the test's own, with no shortcuts and no
    /// programs to run, into the test's folder with <c>/DIR</c>, with its registry values under the tests' own key.
    /// This one is a real installation: its uninstall entry is in the registry of whoever runs the test, under an
    /// id made for this run, and is removed by the installation's uninstaller and then by the test, whatever
    /// happens.  The temporary folder is the test's.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_InstallsSilently_ByItsSwitches_AndUninstalls()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var keyPath = $@"Software\multifariousInstaller.Tests\{id}";
        var entryPath = UninstallEntry.KeyPath(id);
        var temporary = test.Path("Temp");
        var app = test.Path("App");
        Directory.CreateDirectory(temporary);

        test.Write("Notes.txt", "notes");
        var script = test.Write("Silent.iss", $$"""
            [Setup]
            AppId={{id}}
            AppName=Sample Notes Silent
            AppVersion=1.2.3
            DefaultDirName={autopf}\{{id}}
            DefaultGroupName=Sample Notes Silent
            ArchitecturesInstallIn64BitMode=x64compatible
            PrivilegesRequired=lowest
            AppMutex={{id}}.Running
            OutputDir=Output
            OutputBaseFilename=SampleNotesSilent

            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"
            Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

            [Tasks]
            Name: "tips"; Description: "Show a tip each day"; Flags: unchecked
            Name: "notes"; Description: "Open .note files"

            [Files]
            Source: "Notes.txt"; DestDir: "{app}"; Flags: ignoreversion

            [Registry]
            Root: HKCU; Subkey: "{{keyPath}}"; ValueType: string; ValueName: "InstallFolder"; ValueData: "{app}"; Flags: uninsdeletekey
            Root: HKCU; Subkey: "{{keyPath}}"; ValueType: string; ValueName: "Tips"; ValueData: "yes"; Tasks: tips
            Root: HKCU; Subkey: "{{keyPath}}"; ValueType: string; ValueName: "NoteFiles"; ValueData: "yes"; Tasks: notes
            """);
        var result = test.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;
        const string Quiet = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-";

        try
        {
            // The switches, listed, with nothing shown.
            Assert.Equal(0, Run(installer, "/HELP " + Quiet, temporary));

            // While the program runs, which its mutex shows, nothing is installed: exit code 1.
            using (new Mutex(initiallyOwned: false, id + ".Running"))
            {
                Assert.Equal(1, Run(installer, $"{Quiet} /DIR=\"{app}\" /LOG=\"{test.Path("running.log")}\"", temporary));
                Assert.False(Directory.Exists(app));
                Assert.Contains(File.ReadAllLines(test.Path("running.log")), line => line.EndsWith($"The application is running: its mutex {id}.Running is there (AppMutex)"));
                Assert.EndsWith("   Exit code 1", File.ReadAllLines(test.Path("running.log"))[^1]);
            }

            // A log that can't be made, and a folder that can't be used: exit code 1, and nothing installed.
            Assert.Equal(1, Run(installer, $"{Quiet} /DIR=\"{app}\" /LOG=\"{test.Path(@"None\setup.log")}\"", temporary));
            Assert.Equal(1, Run(installer, $"{Quiet} /DIR=\"{test.Path("bad*name")}\"", temporary));
            Assert.False(Directory.Exists(app));
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)) Assert.Null(entry);

            // The failed run without /LOG left a log in the temporary folder all the same.
            var kept = Assert.Single(Directory.GetFiles(temporary, "Setup Log *.txt"));
            Assert.Contains(File.ReadAllLines(kept), line => line.Contains("   Setup can't go on: "));

            // The installation, with every choice from the command line.
            Assert.Equal(0, Run(installer, $"{Quiet} /DIR=\"{app}\" /NOICONS /TASKS=\"tips\" /LANG=nl /LOG=\"{test.Path("setup.log")}\"", temporary));

            Assert.Equal("notes", File.ReadAllText(Path.Combine(app, "Notes.txt")));
            Assert.True(File.Exists(Path.Combine(app, "unins000.exe")));
            Assert.True(File.Exists(Path.Combine(app, "unins000.mfi")));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)!)
            {
                Assert.Equal(app, key.GetValue("InstallFolder"));
                Assert.Equal(["InstallFolder", "Tips"], key.GetValueNames().Order());
            }

            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)!)
            {
                Assert.Equal(app, ((string)entry.GetValue("Inno Setup: App Path")!).TrimEnd('\\'));
                Assert.Equal("nl", entry.GetValue("Inno Setup: Language"));
                Assert.Equal("tips", entry.GetValue("Inno Setup: Selected Tasks"));
            }

            var log = File.ReadAllLines(test.Path("setup.log"));
            Assert.EndsWith("   Setup started: " + installer, log[0]);
            Assert.Contains(log, line => line.EndsWith("   Language: nl"));
            Assert.Contains(log, line => line.EndsWith("   Installing into " + app));
            Assert.Contains(log, line => line.EndsWith("   Wrote " + Path.Combine(app, "Notes.txt")));
            Assert.EndsWith("   Exit code 0", log[^1]);

            // Over it with no choice given, and with the progress window: the folder, the language and the tasks
            // are the earlier installation's, and the log is a new file in the temporary folder.
            File.Delete(Path.Combine(app, "Notes.txt"));
            Assert.Equal(0, Run(installer, "/SILENT /SUPPRESSMSGBOXES /NOCANCEL /LOG", temporary));

            Assert.True(File.Exists(Path.Combine(app, "Notes.txt")));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)!) Assert.Equal(["InstallFolder", "Tips"], key.GetValueNames().Order());
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)!) Assert.Equal("nl", entry.GetValue("Inno Setup: Language"));
            var logs = Directory.GetFiles(temporary, "Setup Log *.txt").Order().ToArray();
            Assert.Equal(2, logs.Length);
            Assert.EndsWith("#002.txt", logs[1]);
            Assert.Contains(File.ReadAllLines(logs[1]), line => line.EndsWith("   A silent installation: the progress window alone"));

            // The uninstaller, silently, with a log of its own.
            Assert.Equal(0, Run(Path.Combine(app, "unins000.exe"), $"/VERYSILENT /SUPPRESSMSGBOXES /LOG=\"{test.Path("uninstall.log")}\"", temporary));

            Assert.True(Gone(app), "The installation folder was not removed.");
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)) Assert.Null(key);
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)) Assert.Null(entry);
            var removed = File.ReadAllLines(test.Path("uninstall.log"));
            Assert.Contains("   Uninstall started: ", removed[0]);
            Assert.Contains(removed, line => line.EndsWith("   Deleted " + Path.Combine(app, "Notes.txt")));
            Assert.EndsWith("   Exit code 0", removed[^1]);
            Assert.True(Deletable(Path.Combine(Assert.Single(Copies(temporary)), "unins000.exe")), "The copy did not end.");
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(entryPath, throwOnMissingSubKey: false);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\multifariousInstaller.Tests", throwOnMissingSubKey: false);
            }
            catch (InvalidOperationException)
            {
                // Another test's key is still in it.
            }
        }
    }

    /// <summary>
    /// The published engine with a signed uninstaller (TDD 5.3): installed silently into the test's folder from an
    /// installer that is signed too, it is the file that was signed, byte for byte, and so is the copy it runs
    /// from the temporary folder when it uninstalls.  The signatures are stand-ins, so this shows the bytes and not
    /// that Windows trusts them.  It is a real installation, as the silent one above is: its uninstall entry is in
    /// the registry of whoever runs the test, and the test removes it whatever happens.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_InstallsASignedUninstaller_WhichUninstalls()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var temporary = Directory.CreateDirectory(test.Path("Temp")).FullName;
        var app = test.Path("App");
        test.Write("Notes.txt", "notes");
        var script = test.Write("Signed.iss", $$"""
            [Setup]
            AppId={{id}}
            AppName=Sample Notes Signed
            AppVersion=1.2.3
            DefaultDirName={autopf}\{{id}}
            ArchitecturesInstallIn64BitMode=x64compatible
            PrivilegesRequired=lowest
            OutputBaseFilename=SampleNotesSigned

            [Files]
            Source: "Notes.txt"; DestDir: "{app}"; Flags: ignoreversion
            """);

        var written = test.Compile(script, change: request => request with { Engine = engine!, WriteUninstaller = test.Path("unins000.exe") });
        Assert.True(written.Succeeded, string.Join(Environment.NewLine, written.Errors));
        var signed = File.ReadAllBytes(TestSignature.SignFile(written.Uninstaller!));
        var result = test.Compile(script, change: request => request with { Engine = engine!, SignedUninstaller = written.Uninstaller });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = TestSignature.SignFile(result.Installer!);

        try
        {
            Assert.Equal(0, Check(installer));
            Assert.Equal(0, Run(installer, $"/VERYSILENT /SUPPRESSMSGBOXES /DIR=\"{app}\" /LOG=\"{test.Path("setup.log")}\"", temporary));
            Assert.Equal(signed, File.ReadAllBytes(Path.Combine(app, "unins000.exe")));

            Assert.Equal(0, Run(Path.Combine(app, "unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES", temporary));
            Assert.True(Gone(app), "The installation folder was not removed.");
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallEntry.KeyPath(id))) Assert.Null(entry);

            var copy = Path.Combine(Assert.Single(Copies(temporary)), "unins000.exe");
            Assert.True(Deletable(copy), "The copy did not end.");
            Assert.Equal(signed, File.ReadAllBytes(copy));
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(UninstallEntry.KeyPath(id), throwOnMissingSubKey: false);
        }
    }

    /// <summary>The Windows libraries the published engine and Windows' own code under it load, or may load, in setup
    /// and the uninstaller, without those Windows never looks for beside a program.  Listed from runs on Windows 11
    /// (2 January 2027).  A library the engine comes to use is added here.</summary>
    private static readonly string[] Libraries =
    [
        "apphelp", "bcrypt", "cfgmgr32", "comctl32", "coremessaging", "coreuicomponents", "cryptbase", "cryptsp", "cscapi",
        "dbghelp", "dpapi", "dui70", "duser", "dwmapi", "dwrite", "edputil", "explorerframe", "iconcodecservice", "icu", "icuuc",
        "iertutil", "iphlpapi", "kernel.appcore", "linkinfo", "mpr", "ncrypt", "netutils", "ntmarta", "ntshrui", "oleacc",
        "profapi", "propsys", "rsaenh", "rstrtmgr", "secur32", "srvcli", "sspicli", "sxs", "textinputframework", "textshaping",
        "urlmon", "userenv", "uxtheme", "version", "virtdisk", "windows.fileexplorer.common", "windows.storage", "windowscodecs",
        "winmm", "winsta", "wintypes", "wtsapi32",
    ];

    /// <summary>
    /// The published engine beside libraries that aren't Windows' own (TDD 5.4).  A library that ends
    /// the program loading it stands beside the installer under each name in <see cref="Libraries"/>, so an engine that
    /// took one, for itself or through Windows' own code, would end with an error.  It is run with
    /// <c>/CHECK</c>, <c>/CHECKPAGES</c>, silently, silently over that installation, and as the uninstaller with the
    /// same libraries beside it.  It is a real installation, as the silent ones above are: its uninstall entry is in
    /// the registry of whoever runs the test, and the test removes it whatever happens.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_LoadsNoLibrary_FromTheFolderItIsRunFrom()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var temporary = Directory.CreateDirectory(test.Path("Temp")).FullName;
        var app = test.Path("App");
        test.Write("Notes.txt", "notes");
        var script = test.Write("Libraries.iss", $$"""
            [Setup]
            AppId={{id}}
            AppName=Sample Notes Libraries
            AppVersion=1.2.3
            DefaultDirName={autopf}\{{id}}
            DefaultGroupName=Sample Notes Libraries
            ArchitecturesInstallIn64BitMode=x64compatible
            PrivilegesRequired=lowest
            OutputDir=Output
            OutputBaseFilename=SampleNotesLibraries

            [Files]
            Source: "Notes.txt"; DestDir: "{app}"; Flags: ignoreversion

            [Icons]
            Name: "{app}\Sample Notes"; Filename: "{app}\Notes.txt"
            """);
        var result = test.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;

        // An engine that took one of them would have Windows show a message box and wait: the mode, which a program
        // started from here takes too, has it end with the error instead.
        var mode = SetErrorMode(FailCriticalErrors | NoOpenFileErrorBox | NoFaultErrorBox);
        try
        {
            Plant(Path.GetDirectoryName(installer)!);
            Assert.Equal(0, Check(installer));
            Assert.Equal(0, Run(installer, $"/CHECKPAGES=\"{test.Path("Pages")}\"", temporary));
            Assert.Equal(0, Run(installer, $"/SILENT /SUPPRESSMSGBOXES /DIR=\"{app}\"", temporary));
            Assert.Equal(0, Run(installer, $"/SILENT /SUPPRESSMSGBOXES /DIR=\"{app}\"", temporary));
            Assert.True(File.Exists(Path.Combine(app, "Sample Notes.lnk")));

            Plant(app);
            Assert.Equal(0, Run(Path.Combine(app, "unins000.exe"), "/SILENT /SUPPRESSMSGBOXES", temporary));
            Assert.False(File.Exists(Path.Combine(app, "Notes.txt")));
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UninstallEntry.KeyPath(id))) Assert.Null(entry);
            Assert.True(Deletable(Path.Combine(Assert.Single(Copies(temporary)), "unins000.exe")), "The copy did not end.");
        }
        finally
        {
            SetErrorMode(mode);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(UninstallEntry.KeyPath(id), throwOnMissingSubKey: false);
        }

        static void Plant(string folder)
        {
            var library = EndingLibrary();
            foreach (var name in Libraries) File.WriteAllBytes(Path.Combine(folder, name + ".dll"), library);
        }
    }

    /// <summary>A small Windows library, changed so that its first instruction ends the program loading it.  One with
    /// nothing in it would not do: where Windows' own code loads a library that is no use, it can go on without it.</summary>
    private static byte[] EndingLibrary()
    {
        var bytes = File.ReadAllBytes(Path.Combine(Environment.SystemDirectory, "msimg32.dll"));
        using var reader = new PEReader(new MemoryStream(bytes));
        var start = reader.PEHeaders.PEHeader!.AddressOfEntryPoint;
        var section = reader.PEHeaders.SectionHeaders[reader.PEHeaders.GetContainingSectionIndex(start)];

        // mov ecx, 7; int 29h: Windows ends the program at once, and no code in it can catch that.
        byte[] end = [0xB9, 0x07, 0x00, 0x00, 0x00, 0xCD, 0x29];
        end.CopyTo(bytes, start - section.VirtualAddress + section.PointerToRawData);
        return bytes;
    }

    private const uint FailCriticalErrors = 0x0001, NoFaultErrorBox = 0x0002, NoOpenFileErrorBox = 0x8000;

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    /// <summary>
    /// The published engine with a script's code (TDD 4.6): the sample <c>Code.iss</c>, given an id, a registry key
    /// and a mutex made for this run, installed very silently into the test's folder with <c>/DIR</c> and
    /// uninstalled, with the events read from the two logs.  So the interpreter, its imports from Windows'
    /// libraries and the uninstaller's record are run as NativeAOT compiled them.  It is a real installation, as
    /// the silent one above is: its uninstall entry is in the registry of whoever runs the test, and the test
    /// removes it whatever happens.  The temporary folder is the test's.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_RunsAScriptsCode_InSetupAndInTheUninstaller()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        test.CopySample("Code");
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var keyPath = $@"Software\multifariousInstaller.Tests\{id}";
        var entryPath = UninstallEntry.KeyPath(id);
        var mutex = id + ".Running";
        var temporary = test.Path("Temp");
        var app = test.Path("App");
        Directory.CreateDirectory(temporary);

        var defines = new Dictionary<string, string> { ["AppId"] = id, ["SettingsKey"] = keyPath, ["RunningMutex"] = mutex };
        var result = test.Compile(test.Path("Code.iss"), change: request => request with { Engine = engine!, Defines = defines });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;
        const string Quiet = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-";

        // The lines the code's events and the code itself wrote in a log, with the installation folder as <app>.
        List<string> Code(string log) =>
            [.. File.ReadAllLines(test.Path(log)).Where(line => line.Contains("   [Code] ")).Select(line => line[(line.IndexOf("   [Code] ", StringComparison.Ordinal) + 10)..].Replace(app, "<app>"))];

        try
        {
            // The installer's data is good, its code included.
            Assert.Equal(0, Check(installer));

            // InitializeSetup gives False: exit code 1, nothing installed, and the code is still told setup ends.
            Assert.Equal(1, Run(installer, $"{Quiet} /DIR=\"{app}\" /REFUSE=yes /LOG=\"{test.Path("refused.log")}\"", temporary));
            Assert.False(Directory.Exists(app));
            Assert.Equal(["InitializeSetup gave False", "DeinitializeSetup", "Log: The program was not open when setup started"], Code("refused.log")[^3..]);

            // While the program runs: the code is asked first and finds the mutex through Windows, then setup
            // finds it and ends.
            using (new Mutex(initiallyOwned: false, mutex))
            {
                Assert.Equal(1, Run(installer, $"{Quiet} /DIR=\"{app}\" /LOG=\"{test.Path("running.log")}\"", temporary));
                Assert.False(Directory.Exists(app));
                var running = File.ReadAllLines(test.Path("running.log")).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..]).ToList();
                Assert.Equal(
                [
                    "[Code] InitializeSetup gave True",
                    $"The application is running: its mutex {mutex} is there (AppMutex)",
                    "Nothing is asked, so setup ends",
                    "[Code] DeinitializeSetup",
                    "[Code] Log: The program was open when setup started",
                    "Exit code 1",
                ], running[^6..]);
            }

            // The installation: every event in order, with the command the code runs really run.
            Assert.Equal(0, Run(installer, $"{Quiet} /DIR=\"{app}\" /NOICONS /TIPS=yes /LOG=\"{test.Path("setup.log")}\"", temporary));

            Assert.Equal(
            [
                "Log: Switches: 8, the first /VERYSILENT",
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
                $"Exec ran {Path.Combine(Environment.SystemDirectory, "cmd.exe")} /C exit 3: exit code 3",
                "Log: The command gave 3",
                "CurPageChanged(14)",
                "Log: Page: Finished",
                "CurStepChanged(ssDone)",
                "Log: Pages shown: 8",
                "DeinitializeSetup",
                "Log: The program was not open when setup started",
            ], Code("setup.log"), StringComparer.OrdinalIgnoreCase);

            Assert.True(File.Exists(Path.Combine(app, "Notes.txt")));
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)!)
            {
                Assert.Equal(app, key.GetValue("InstallFolder"));
                Assert.Equal(["InstallFolder", "Tips"], key.GetValueNames().Order());
            }

            // Over it: the code finds the earlier installation in the registry.
            Assert.Equal(0, Run(installer, $"{Quiet} /LOG=\"{test.Path("again.log")}\"", temporary));
            Assert.Contains("Log: An earlier installation is in <app>", Code("again.log"));

            // Notes the person wrote, which the uninstaller's code leaves when it is silent.
            test.Write(@"App\Written\Mine.txt", "mine");
            var uninstaller = Path.Combine(app, "unins000.exe");

            // While the program runs, InitializeUninstall gives False once it has waited: exit code 1, nothing removed.
            using (new Mutex(initiallyOwned: false, mutex))
            {
                Assert.Equal(1, Run(uninstaller, $"/VERYSILENT /SUPPRESSMSGBOXES /LOG=\"{test.Path("open.log")}\"", temporary));
                Assert.Equal(["Log: The program is still open", "InitializeUninstall gave False"], Code("open.log"));
                Assert.EndsWith("   Exit code 1", File.ReadAllLines(test.Path("open.log"))[^1]);
                Assert.True(File.Exists(Path.Combine(app, "Notes.txt")));
                using var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath);
                Assert.NotNull(entry);
            }

            // The uninstallation: each event, the files still there at usUninstall and gone at usPostUninstall.
            Assert.Equal(0, Run(uninstaller, $"/VERYSILENT /SUPPRESSMSGBOXES /LOG=\"{test.Path("uninstall.log")}\"", temporary));

            Assert.True(Ended(test.Path("uninstall.log")), "The uninstaller's log has no last line.");
            Assert.Equal(
            [
                "InitializeUninstall gave True",
                "CurUninstallStepChanged(usAppMutexCheck)",
                "CurUninstallStepChanged(usUninstall)",
                @"Log: The notes in <app>\Written stay",
                "CurUninstallStepChanged(usPostUninstall)",
                "Log: The notes have gone",
                "CurUninstallStepChanged(usDone)",
            ], Code("uninstall.log"));

            // What the person wrote is all that is left, and the registry is as it was before.
            Assert.Equal([Path.Combine(app, "Written"), Path.Combine(app, @"Written\Mine.txt")], Directory.EnumerateFileSystemEntries(app, "*", SearchOption.AllDirectories).Order());
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(keyPath)) Assert.Null(key);
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)) Assert.Null(entry);

            // Each copy has ended, so the test's folder can go.
            foreach (var copy in Copies(temporary))
                Assert.True(Deletable(Path.Combine(copy, "unins000.exe")), "A copy did not end.");
        }
        finally
        {
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(entryPath, throwOnMissingSubKey: false);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            try
            {
                Microsoft.Win32.Registry.CurrentUser.DeleteSubKey(@"Software\multifariousInstaller.Tests", throwOnMissingSubKey: false);
            }
            catch (InvalidOperationException)
            {
                // Another test's key is still in it.
            }
        }
    }

    /// <summary>
    /// The published engine closes a running program and starts it again (TDD 6.3), through Windows' Restart
    /// Manager with nothing standing in for it.  The program is the engine itself: a copy of it is one of the files
    /// a script of the test's own installs, and the test starts it from the installation folder with
    /// <c>/CHECKRUNNING</c>, which has it stay open, ask Windows to start it again, and write in a file when it
    /// starts and when it ends (TDD 9.2).  So the only program closed is the test's own, found because it runs from
    /// a file the second installation replaces.  It is a real installation, as the silent one above is: its
    /// uninstall entry is in the registry of whoever runs the test, and the test removes it whatever happens.  The
    /// temporary folder is the test's.
    /// </summary>
    [Fact]
    public void ThePublishedEngine_ClosesARunningProgram_AndStartsItAgain()
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var entryPath = UninstallEntry.KeyPath(id);
        var temporary = test.Path("Temp");
        var app = test.Path("App");
        var program = Path.Combine(app, "Notes.exe");
        var mark = test.Path("running.txt");
        Directory.CreateDirectory(temporary);

        File.Copy(engine!, test.Path("Notes.exe"));
        test.Write("Notes.txt", "notes");
        var script = test.Write("Running.iss", $$"""
            [Setup]
            AppId={{id}}
            AppName=Sample Notes Running
            AppVersion=1.2.3
            DefaultDirName={autopf}\{{id}}
            DefaultGroupName=Sample Notes Running
            ArchitecturesInstallIn64BitMode=x64compatible
            PrivilegesRequired=lowest
            OutputDir=Output
            OutputBaseFilename=SampleNotesRunning

            [Languages]
            Name: "en"; MessagesFile: "compiler:Default.isl"

            [Files]
            Source: "Notes.exe"; DestDir: "{app}"; Flags: ignoreversion
            Source: "Notes.txt"; DestDir: "{app}"; Flags: ignoreversion
            """);
        var result = test.Compile(script, change: request => request with { Engine = engine! });
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        var installer = result.Installer!;
        const string Quiet = "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /NOICONS";

        // A log's lines without their times.
        List<string> Lines(string log) =>
            [.. File.ReadAllLines(test.Path(log)).Select(line => line[(line.IndexOf("   ", StringComparison.Ordinal) + 3)..])];

        // What the program has written once it has this many lines, or what it has after ten seconds.
        string[] Marks(int count)
        {
            string[] lines = [];
            for (var tries = 0; tries < 100; tries++)
            {
                try
                {
                    lines = File.ReadAllLines(mark);
                }
                catch (IOException)
                {
                    // Not there yet, or being written.
                }

                if (lines.Length >= count) break;
                Thread.Sleep(100);
            }

            return lines;
        }

        try
        {
            // A first installation replaces nothing, so it looks for no program.
            Assert.Equal(0, Run(installer, $"{Quiet} /DIR=\"{app}\" /LOG=\"{test.Path("first.log")}\"", temporary));
            Assert.Contains("No file that is there already is replaced or deleted, so no running program is looked for", Lines("first.log"));

            // The program, run from the installation folder.  Its line is written once Windows has been asked to
            // start it again.
            var start = new ProcessStartInfo(program) { UseShellExecute = false };
            start.ArgumentList.Add($"/CHECKRUNNING={mark}");
            start.Environment["TEMP"] = start.Environment["TMP"] = temporary;
            using var first = Process.Start(start)!;
            Assert.Equal([$"started {first.Id}"], Marks(1));

            // Over it: the program is found, closed before its file is replaced, and started again.
            Assert.Equal(0, Run(installer, $"{Quiet} /DIR=\"{app}\" /LOG=\"{test.Path("second.log")}\"", temporary));
            Assert.True(first.WaitForExit(TimeSpan.FromSeconds(10)), "The program was not closed.");

            var second = Lines("second.log");
            var found = second.FindIndex(line => line.StartsWith("A running program uses a file that is replaced or deleted: "));
            Assert.True(found >= 0, "The running program was not found.");
            var closing = second.IndexOf("Closing the running programs");
            Assert.True(closing > found);
            Assert.Equal("Closed", second[closing + 1]);
            Assert.True(second.IndexOf("Started the closed programs again that had asked Windows for it") > closing);
            Assert.Equal("Exit code 0", second[^1]);

            var marks = Marks(3);
            Assert.Equal(3, marks.Length);
            Assert.Equal($"closed {first.Id}", marks[1]);
            Assert.StartsWith("started ", marks[2]);
            var again = marks[2]["started ".Length..];
            Assert.NotEqual(first.Id.ToString(), again);

            // Over it again with /NORESTARTAPPLICATIONS: the one Windows started is closed, and none is started.
            Assert.Equal(0, Run(installer, $"{Quiet} /NORESTARTAPPLICATIONS /DIR=\"{app}\" /LOG=\"{test.Path("third.log")}\"", temporary));
            var third = Lines("third.log");
            Assert.Contains("Closed", third);
            Assert.DoesNotContain("Started the closed programs again that had asked Windows for it", third);
            Assert.Equal($"closed {again}", Marks(4)[^1]);
            Thread.Sleep(1000);
            Assert.Equal(4, Marks(4).Length);

            // Nothing runs from the folder, so the uninstaller takes all of it away.
            Assert.Equal(0, Run(Path.Combine(app, "unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES", temporary));
            Assert.True(Gone(app));
            using (var entry = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(entryPath)) Assert.Null(entry);
            foreach (var copy in Copies(temporary))
                Assert.True(Deletable(Path.Combine(copy, "unins000.exe")), "A copy did not end.");
        }
        finally
        {
            // The program ends when its file has gone, and after two minutes whatever happens.
            try
            {
                File.Delete(mark);
            }
            catch (IOException)
            {
                // Being written at this moment: the two minutes end the program.
            }

            if (File.Exists(program)) Deletable(program);
            Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(entryPath, throwOnMissingSubKey: false);
        }
    }

    /// <summary>Whether a log gets its last line, the exit code, within a few seconds: an uninstaller's copy writes
    /// it after the uninstaller that started it has given its exit code.</summary>
    private static bool Ended(string log)
    {
        for (var tries = 0; tries < 150; tries++)
        {
            try
            {
                using var stream = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                if (reader.ReadToEnd().TrimEnd().Split('\n')[^1].Contains("   Exit code ")) return true;
            }
            catch (IOException)
            {
                // Not there yet.
            }

            Thread.Sleep(100);
        }

        return false;
    }

    /// <summary>
    /// <c>/CHECKPAGES</c> given to an uninstaller (TDD 9.2): a picture of its window, and its controls, in the
    /// language of the record.  Nothing is removed.  With <c>MFI_PAGES</c> the picture and the list are kept.
    /// </summary>
    [Theory]
    [InlineData("en", 100, false)]
    [InlineData("en", 150, false)]
    [InlineData("ar", 100, true)]
    [InlineData("ar", 150, true)]
    public void ThePublishedEngine_MakesTheUninstallersWindow(string language, int scale, bool rightToLeft)
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        Installation(test, engine!, id, $@"Software\multifariousInstaller.Tests\{id}", Texts(test, language), registry: false);

        var keep = Environment.GetEnvironmentVariable("MFI_PAGES");
        var folder = string.IsNullOrWhiteSpace(keep) ? test.Path("Pages") : Path.Combine(keep, $"uninstall-{language}-{scale}");
        Assert.Equal(0, Run(test.Path(@"App\unins000.exe"), $"/CHECKPAGES=\"{folder}\" /CHECKSCALE={scale}"));

        var bytes = File.ReadAllBytes(Path.Combine(folder, "00-uninstalling.png"));
        Assert.Equal<byte>([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], bytes[..8]);
        Assert.InRange(BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16)), 600 * scale / 100, 600 * scale / 100 + 60);

        var list = File.ReadAllText(Path.Combine(folder, "pages.txt"));
        Assert.Contains("Controls a person can reach that have no name: 0", list);
        Assert.Contains($"Language: {language}" + (rightToLeft ? ", right to left" : ""), list);
        Assert.Contains("Progress bar  \"", list);
        Assert.DoesNotContain("Progress bar  \"\"", list);

        // Nothing was removed.
        Assert.True(File.Exists(test.Path(@"App\Notes.txt")));
        Assert.True(File.Exists(test.Path(@"App\unins000.mfi")));

        if (language != "en") return;

        Assert.Contains("Window \"Sample Notes Uninstall\"", list);
        Assert.Contains("Text          \"Uninstall Status\"", list);
        Assert.Contains("Text          \"Please wait while Sample Notes is removed from your computer.\"", list);
        Assert.Contains("Progress bar  \"Uninstalling Sample Notes...\"", list);
    }

    /// <summary>
    /// <c>/HELP</c> and <c>/?</c> given to an uninstaller (TDD 6.7): it lists its switches and removes nothing.  With
    /// a silent switch and <c>/SUPPRESSMSGBOXES</c> it shows nothing, so the test can run it.  It ends before a copy
    /// is made, so the temporary folder, which is the test's, stays empty.
    /// </summary>
    [Theory]
    [InlineData("/HELP /VERYSILENT /SUPPRESSMSGBOXES")]
    [InlineData("/? /VERYSILENT /SUPPRESSMSGBOXES")]
    [InlineData("/SILENT /SUPPRESSMSGBOXES /NORESTART /help")]
    public void ThePublishedEngine_AsAnUninstaller_AnswersHelp_AndRemovesNothing(string switches)
    {
        var engine = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(engine), $"{Variable} is not set.");
        Assert.True(File.Exists(engine), $"{Variable} names '{engine}', which is not there.");

        using var test = TestInstaller.Empty();
        var id = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        var temporary = test.Path("Temp");
        Directory.CreateDirectory(temporary);
        Installation(test, engine!, id, $@"Software\multifariousInstaller.Tests\{id}", Texts(test, "en"), registry: false);

        Assert.Equal(0, Run(test.Path(@"App\unins000.exe"), switches, temporary));

        // Everything the record lists is still there, with the uninstaller and the record.
        Assert.True(File.Exists(test.Path(@"App\Notes.txt")));
        Assert.True(File.Exists(test.Path(@"App\Program\Help\Index.txt")));
        Assert.True(File.Exists(test.Path(@"Shortcuts\Sample Notes.lnk")));
        Assert.True(File.Exists(test.Path(@"App\unins000.exe")));
        Assert.True(File.Exists(test.Path(@"App\unins000.mfi")));

        // No copy was made, and no log.
        Assert.Empty(Directory.GetFileSystemEntries(temporary));
    }

    /// <summary>
    /// An installation made by the test in its folder <c>App</c>: two files, a folder, a shortcut's file elsewhere,
    /// the engine as its uninstaller, and the record that lists them.
    /// </summary>
    private static void Installation(TestInstaller test, string engine, string id, string keyPath, Language texts, bool registry = true)
    {
        var app = test.Path("App");
        test.Write(@"App\Notes.txt", "notes");
        test.Write(@"App\Program\Help\Index.txt", "help");
        test.Write(@"Shortcuts\Sample Notes.lnk", "a shortcut stands here");
        File.Copy(engine, test.Path(@"App\unins000.exe"), overwrite: true);

        var items = new List<RecordItem>
        {
            new(RecordKind.File, test.Path(@"App\Notes.txt")),
            new(RecordKind.File, test.Path(@"App\Program\Help\Index.txt")),
            new(RecordKind.File, test.Path(@"Shortcuts\Sample Notes.lnk")),
            new(RecordKind.Folder, app),
            new(RecordKind.Folder, test.Path(@"App\Program")),
            new(RecordKind.Folder, test.Path(@"App\Program\Help")),
        };
        if (registry)
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(keyPath);
            key.SetValue("Kept", "not in the record");
            key.SetValue("Folder", app);
            using (var inner = key.CreateSubKey("Settings")) inner.SetValue("Colour", "teal");
            items.Add(new RecordItem(RecordKind.RegistryValue, keyPath, RegistryRoot.Hkcu, "Folder"));
            items.Add(new RecordItem(RecordKind.RegistryKey, keyPath + @"\Settings", RegistryRoot.Hkcu));
        }

        new UninstallRecord { AppId = id, AppName = "Sample Notes", AppFolder = app, AllUsers = false, Language = texts, Items = items }
            .Write(test.Path(@"App\unins000.mfi"));
    }

    /// <summary>The uninstaller's texts in one of the languages of the sample <c>Wizard.iss</c>, as an installation
    /// in that language saves them.</summary>
    private static Language Texts(TestInstaller test, string language)
    {
        test.CopySample("Wizard");
        Assert.Equal(PackageState.Good, InstallerPackage.Open(test.Compiled(test.Path("Wizard.iss")), out var package));
        using (package) return Uninstaller.Texts(package!.Languages.Single(each => each.Name == language));
    }

    /// <summary>Whether a folder goes within a few seconds: the uninstaller's copy removes it after the uninstaller
    /// has ended.  A folder that stays fails the test with what is in it.</summary>
    private static bool Gone(string folder)
    {
        for (var tries = 0; tries < 100 && Directory.Exists(folder); tries++) Thread.Sleep(100);
        Assert.True(!Directory.Exists(folder), "Still there: " + string.Join(", ", Directory.Exists(folder)
            ? Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories).Select(Path.GetFileName)
            : []));
        return true;
    }

    /// <summary>The folders of the copies uninstallers left (TDD 5.3): in the temporary folder they were run with, or
    /// in Windows' own when the tests, and so the uninstallers, have administrator rights.</summary>
    private static string[] Copies(string temporary) =>
        Directory.GetDirectories(TemporaryFolders.ForThisProgram.Restricted ? TemporaryFolders.ForThisProgram.Parent : temporary, Uninstaller.CopyPrefix + "*");

    /// <summary>Whether a program's file can be opened for writing within a few seconds, which it can't while the
    /// program runs.</summary>
    private static bool Deletable(string program)
    {
        for (var tries = 0; tries < 100; tries++)
        {
            try
            {
                using (new FileStream(program, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }

        return false;
    }

    /// <summary>The length of the data at the end of an installer: the heading has it, and the heading starts with
    /// its mark.</summary>
    private static int DataLength(byte[] installer)
    {
        var mark = installer.AsSpan().LastIndexOf("MFISETUP"u8);
        Assert.True(mark > 0);
        return (int)BitConverter.ToInt64(installer, mark + 16);
    }

    /// <summary>Runs a program with <c>/CHECK</c> and gives its exit code.</summary>
    private static int Check(string program) => Run(program, "/CHECK");

    /// <summary>Runs a program with switches that show nothing, and gives its exit code.</summary>
    /// <param name="temporary">A folder to be the program's temporary folder; left out, the computer's own.</param>
    private static int Run(string program, string switches, string? temporary = null)
    {
        var start = new ProcessStartInfo(program, switches) { UseShellExecute = false };
        if (temporary is not null) start.Environment["TEMP"] = start.Environment["TMP"] = temporary;

        using var process = Process.Start(start)!;
        Assert.True(process.WaitForExit(TimeSpan.FromSeconds(60)), $"'{program} {switches}' did not end.");
        return process.ExitCode;
    }
}
