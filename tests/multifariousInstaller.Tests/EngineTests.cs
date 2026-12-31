using System.Buffers.Binary;
using System.Diagnostics;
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
        string[] pictures = ["00-language", "01-welcome", "02-selectdir", "03-selectprogramgroup", "04-selecttasks", "05-ready", "06-installing", "07-finished", "08-silent"];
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
            var copy = Assert.Single(Directory.GetDirectories(temporary, "mfi-uninstall-*"));
            Assert.Equal([Path.Combine(copy, "unins000.exe")], Directory.GetFiles(copy));

            // A second installation's uninstaller clears it, once it has ended.
            Assert.True(Deletable(Path.Combine(copy, "unins000.exe")), "The copy did not end.");
            Installation(test, engine!, id, keyPath, texts);
            Assert.Equal(0, Run(test.Path(@"App\unins000.exe"), "/VERYSILENT /SUPPRESSMSGBOXES", temporary));
            Assert.True(Gone(test.Path("App")), "The installation folder was not removed.");
            Assert.False(Directory.Exists(copy));
            Assert.True(Deletable(Path.Combine(Assert.Single(Directory.GetDirectories(temporary, "mfi-uninstall-*")), "unins000.exe")), "The copy did not end.");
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
            Assert.True(Deletable(Path.Combine(Assert.Single(Directory.GetDirectories(temporary, "mfi-uninstall-*")), "unins000.exe")), "The copy did not end.");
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
