using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;
using Native = MultifariousInstaller.Setup.Install.Native;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Installing from an installer's data (TDD 5.2): the sample script <c>Install.iss</c> installed into folders and a
/// registry key of the tests' own, with the real code writing the files, the shortcuts and the registry.
/// </summary>
public class InstallTests
{
    private const string EntryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}_is1";

    private static readonly string[] SampleFiles =
    [
        "Notes.txt", @"Program\SampleNotes.txt", @"Program\Setup.txt", @"Program\Readme.txt", @"Program\Help\Index.txt",
        @"Templates\Letter.note", @"Templates\List.note",
    ];

    // The files

    [Fact]
    public void TheSample_InstallsItsFiles_ByteForByte_WithTheirDates()
    {
        using var test = TestInstallation.Sample();

        test.Installed();

        foreach (var file in SampleFiles)
        {
            Assert.Equal(File.ReadAllBytes(test.Source(file)), File.ReadAllBytes(test.App(file)));
            Assert.Equal(File.GetLastWriteTimeUtc(test.Source(file)), File.GetLastWriteTimeUtc(test.App(file)));
        }

        // The folder with nothing in it, which createallsubdirs asks for.
        Assert.True(Directory.Exists(test.App(@"Program\Data")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(test.App(@"Program\Data")));

        // Nothing of setup's own working files is left: in the folder, or beside it.
        Assert.Equal(SampleFiles.Append(Installer.UninstallerName).Append(Installer.RecordName).Order(),
            Directory.EnumerateFiles(test.AppFolder, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(test.AppFolder, file)).Order());
        Assert.Equal([test.AppFolder], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(test.AppFolder)!));
    }

    [Fact]
    public void AnInstallation_TellsWhatItIsDoing_AndHowFarItHasGot()
    {
        using var test = TestInstallation.Sample();

        test.Installed();

        Assert.Equal(["Creating directories...", "Extracting files...", "Creating shortcuts...", "Creating registry entries...",
            "Saving uninstall information...", "Finishing installation..."], test.Events.Statuses);
        Assert.Equal(SampleFiles.Select(test.App).Order(), test.Events.Written.Order());

        var total = SampleFiles.Sum(file => new FileInfo(test.Source(file)).Length);
        Assert.Equal(new InstallProgress(0, total), test.Events.Reports[0]);
        Assert.Equal(new InstallProgress(total, total), test.Events.Reports[^1]);
        Assert.Equal(test.Events.Reports.OrderBy(report => report.Done), test.Events.Reports);
        Assert.Equal(1, test.Events.Reports[^1].Fraction);
    }

    [Fact]
    public void TheStatuses_AreInSetupsLanguage()
    {
        using var test = TestInstallation.Sample();

        var result = test.Install(test.Request("notes") with { Language = test.Language("nl") });

        Assert.Equal(InstallOutcome.Installed, result.Outcome);
        Assert.Contains("Bestanden uitpakken...", test.Events.Statuses);
        using var entry = test.Key(EntryKey);
        Assert.Equal("nl", entry.GetValue("Inno Setup: Language"));
        Assert.Equal("Sample Notes versie 1.2.3", entry.GetValue("DisplayName"));
        using var type = test.Key(@"Software\Classes\SampleNotes.note");
        Assert.Equal("Sample Notes-notitie", type.GetValue(""));
    }

    // Shortcuts

    [Fact]
    public void TheSamplesShortcuts_AreRealOnes_WithWhatTheScriptGives()
    {
        using var test = TestInstallation.Sample();

        test.Installed("desktopicon", "startup");

        Assert.Equal(new Shortcut(test.App(@"Program\SampleNotes.txt"), "--open \"last note\"", test.AppFolder, "Take notes", test.App("Notes.txt"), 0),
            ShellLink.Read(test.Group("Sample Notes.lnk")));

        // With no WorkingDir the program starts in its own folder.
        var desktop = ShellLink.Read(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk"));
        Assert.Equal(test.App(@"Program\SampleNotes.txt"), desktop.Target);
        Assert.Equal(test.App("Program"), desktop.WorkingFolder);
        Assert.Equal("", desktop.Arguments);

        Assert.Equal("--tray", ShellLink.Read(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")).Arguments);
        Assert.Equal(test.App(Installer.UninstallerName), ShellLink.Read(test.Group("Uninstall Sample Notes.lnk")).Target);

        // A shortcut to an address is an internet shortcut.
        Assert.Equal("[InternetShortcut]\r\nURL=https://example.com/notes\r\n", File.ReadAllText(test.Group("Sample Notes on the web.url")));
        Assert.False(File.Exists(test.Group("Sample Notes on the web.lnk")));
    }

    [Fact]
    public void AShortcutWithATask_IsMadeOnlyWhenTheTaskIsTicked()
    {
        using var test = TestInstallation.Sample();

        test.Installed("startup");

        Assert.True(File.Exists(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")));
        Assert.False(Directory.Exists(test.Places.Place("userdesktop")));
        Assert.True(File.Exists(test.Group("Sample Notes.lnk")));
    }

    [Fact]
    public void WithNoStartMenuFolder_ItsShortcutsWithoutATaskAreLeftOut()
    {
        using var test = TestInstallation.Sample();

        var result = test.Install(test.Request("desktopicon") with { NoIcons = true });

        Assert.Equal(InstallOutcome.Installed, result.Outcome);
        Assert.False(Directory.Exists(test.Group("")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));
    }

    // The registry

    [Fact]
    public void TheSamplesRegistryEntries_AreWritten_AndThoseWithATaskOnlyWhenItIsTicked()
    {
        using var with = TestInstallation.Sample();
        with.Installed("notes");

        using (var key = with.Key(@"Software\Example Works\Sample Notes"))
        {
            Assert.Equal(with.AppFolder, key.GetValue("InstallFolder"));
            Assert.Equal(RegistryValueKind.String, key.GetValueKind("InstallFolder"));
        }

        // With no ValueName, or an empty one, the value is the key's default value.
        using (var type = with.Key(@"Software\Classes\SampleNotes.note"))
            Assert.Equal("Sample Notes note", type.GetValue(""));
        using (var command = with.Key(@"Software\Classes\SampleNotes.note\shell\open\command"))
            Assert.Equal($"\"{with.App(@"Program\SampleNotes.txt")}\" \"%1\"", command.GetValue(""));
        using (var opens = with.Key(@"Software\Classes\.note\OpenWithProgids"))
            Assert.Equal("", opens.GetValue("SampleNotes.note"));

        using var without = TestInstallation.Sample();
        without.Installed();

        Assert.True(without.HasKey(@"Software\Example Works\Sample Notes"));
        Assert.False(without.HasKey(@"Software\Classes"));
    }

    // The uninstall entry, the uninstaller and its record

    [Fact]
    public void TheUninstallEntry_HasTheValuesInnoSetupsHas()
    {
        using var test = TestInstallation.Sample();

        test.Installed("desktopicon", "notes");

        using var entry = test.Key(EntryKey);
        var uninstaller = "\"" + test.App("unins000.exe") + "\"";
        var expected = new Dictionary<string, object>
        {
            ["Inno Setup: App Path"] = test.AppFolder,
            ["InstallLocation"] = test.AppFolder + "\\",
            ["Inno Setup: Icon Group"] = "Sample Notes",
            ["Inno Setup: User"] = Environment.UserName,
            ["Inno Setup: Selected Tasks"] = "desktopicon,notes",
            ["Inno Setup: Deselected Tasks"] = "startup",
            ["Inno Setup: Language"] = "en",
            ["Inno Setup: Setup Version"] = "6.5.4",
            ["DisplayName"] = "Sample Notes version 1.2.3",
            ["DisplayIcon"] = test.App("Notes.txt"),
            ["UninstallString"] = uninstaller,
            ["QuietUninstallString"] = uninstaller + " /SILENT",
            ["DisplayVersion"] = "1.2.3",
            ["Publisher"] = "Example Works",
            ["URLInfoAbout"] = "https://example.com/",
            ["HelpLink"] = "https://example.com/support",
            ["Comments"] = "Notes, kept simple.",
            ["NoModify"] = 1,
            ["NoRepair"] = 1,
            ["InstallDate"] = DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture),
            ["MajorVersion"] = 1,
            ["MinorVersion"] = 2,
            ["VersionMajor"] = 1,
            ["VersionMinor"] = 2,
            ["EstimatedSize"] = 0,
        };

        // The script has no AppUpdatesURL, so the entry has no URLUpdateInfo.
        Assert.Equal(expected.Keys.Order(), entry.GetValueNames().Order());
        foreach (var (name, value) in expected)
        {
            Assert.True(value.Equals(entry.GetValue(name)), $"{name}: {entry.GetValue(name)}");
            Assert.Equal(value is int ? RegistryValueKind.DWord : RegistryValueKind.String, entry.GetValueKind(name));
        }
    }

    [Theory]
    [InlineData("", "Sample Notes version 1.2.3")]
    [InlineData("AppVerName=Sample Notes 1.2", "Sample Notes 1.2")]
    [InlineData("AppVerName=Sample Notes 1.2\r\nUninstallDisplayName=Notes by {cm:Maker}", "Notes by Example Works")]
    public void TheNameWindowsLists_IsTheScripts_OrTheNameAndVersion(string directives, string expected)
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + directives + """

            [CustomMessages]
            Maker=Example Works

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion
            """, ("A.txt", "a"));

        test.Installed();

        using var entry = test.Key(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\SampleNotesForTests_is1");
        Assert.Equal(expected, entry.GetValue("DisplayName"));

        // What the script doesn't give, the entry doesn't have.
        Assert.DoesNotContain("Publisher", entry.GetValueNames());
        Assert.DoesNotContain("DisplayIcon", entry.GetValueNames());
    }

    [Fact]
    public void TheUninstaller_IsTheSetupProgram_WithoutTheInstallersData()
    {
        using var test = TestInstallation.Sample();

        test.Installed();

        using var setup = File.OpenRead(test.SetupProgram);
        var image = new byte[PeImage.End(setup)!.Value];
        setup.Position = 0;
        setup.ReadExactly(image);

        Assert.Equal(image, File.ReadAllBytes(test.App("unins000.exe")));
        Assert.Equal(PackageState.None, InstallerPackage.Open(test.App("unins000.exe"), out _));
    }

    [Fact]
    public void ACopiedImage_HasNoPointerToASignature()
    {
        using var files = TestInstaller.Empty();
        var program = File.ReadAllBytes(TestInstaller.StandInEngine);

        // The fifth entry of the list of tables, in a 64-bit program 144 bytes into the optional heading.
        var entry = BinaryPrimitives.ReadInt32LittleEndian(program.AsSpan(0x3C)) + 24 + 112 + 4 * 8;
        var signed = (byte[])program.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(entry), (uint)program.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(signed.AsSpan(entry + 4), 0x1800);

        using var copy = new MemoryStream();
        Assert.True(PeImage.CopyImage(new MemoryStream([.. signed, .. new byte[0x1800]]), copy));

        var end = (int)PeImage.End(new MemoryStream(program))!.Value;
        var expected = program[..end];
        expected.AsSpan(entry, 8).Clear();
        Assert.Equal(expected, copy.ToArray());

        Assert.False(PeImage.CopyImage(new MemoryStream("Not a program."u8.ToArray()), new MemoryStream()));
    }

    [Fact]
    public void TheRecord_HasWhatTheUninstallerIsToRemove()
    {
        using var test = TestInstallation.Sample();

        test.Installed("desktopicon", "notes");

        var record = UninstallRecord.Read(test.App("unins000.mfi"))!;
        Assert.Equal("{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}", record.AppId);
        Assert.Equal(test.AppFolder, record.AppFolder);
        Assert.False(record.AllUsers);

        RecordItem[] expected =
        [
            .. SampleFiles.Select(file => new RecordItem(RecordKind.File, test.App(file))),
            new(RecordKind.File, test.Group("Sample Notes.lnk")),
            new(RecordKind.File, Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")),
            new(RecordKind.File, test.Group("Sample Notes on the web.url")),
            new(RecordKind.File, test.Group("Uninstall Sample Notes.lnk")),
            new(RecordKind.RegistryKey, @"Software\Example Works\Sample Notes", RegistryRoot.Hkcu),
            new(RecordKind.RegistryKeyIfEmpty, @"Software\Example Works", RegistryRoot.Hkcu),
            new(RecordKind.RegistryKey, @"Software\Classes\SampleNotes.note", RegistryRoot.Hkcu),
            new(RecordKind.RegistryValue, @"Software\Classes\.note\OpenWithProgids", RegistryRoot.Hkcu, "SampleNotes.note"),
            new(RecordKind.DeleteFiles, test.App("*.log")),
            new(RecordKind.DeleteFilesAndFolders, test.App("Cache")),
            new(RecordKind.DeleteFolderIfEmpty, test.AppFolder),
            new(RecordKind.Folder, test.AppFolder),
            new(RecordKind.Folder, test.App("Program")),
            new(RecordKind.Folder, test.App(@"Program\Data")),
            new(RecordKind.Folder, test.App(@"Program\Help")),
            new(RecordKind.Folder, test.App("Templates")),
            new(RecordKind.Folder, test.Group("").TrimEnd('\\')),
        ];
        foreach (var item in expected) Assert.Contains(item, record.Items);

        // The uninstaller and the record are the uninstaller's own business, and a task not ticked left nothing.
        Assert.DoesNotContain(record.Items, item => item.Path.EndsWith("unins000.exe", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(record.Items, item => item.Path.Contains("userstartup", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void AnUpgradesRecord_StillHasWhatTheEarlierInstallationMade()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon");
        var first = UninstallRecord.Read(test.App("unins000.mfi"))!;

        test.Installed("notes");

        var second = UninstallRecord.Read(test.App("unins000.mfi"))!;
        Assert.Equal(first.Items, second.Items.Take(first.Items.Count));
        Assert.Contains(new RecordItem(RecordKind.File, Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")), second.Items);
        Assert.Contains(new RecordItem(RecordKind.RegistryKey, @"Software\Classes\SampleNotes.note", RegistryRoot.Hkcu), second.Items);
        Assert.Equal(second.Items.Count, second.Items.Distinct().Count());
    }

    [Fact]
    public void ARecord_ComesBackAsItWent_AndADamagedOneNotAtAll()
    {
        using var files = TestInstaller.Empty();
        var path = files.Path("unins000.mfi");
        var record = new UninstallRecord
        {
            AppId = "Sample",
            AppName = "Sample Notes",
            AppFolder = @"C:\Sample Notes",
            AllUsers = true,
            ChangesAssociations = true,
            Language = TestRecord.Language(rightToLeft: true),
            Items =
            [
                new(RecordKind.File, @"C:\Sample Notes\Notes.txt"),
                new(RecordKind.RegistryValue, @"Software\Sample", RegistryRoot.Hklm, ""),
                new(RecordKind.RegistryKeyIfEmpty, @"Software\Sample", RegistryRoot.Hkcu),
                new(RecordKind.DeleteFolderIfEmpty, @"C:\Sample Notes\Données"),
            ],
            Mutexes = ["SampleNotesRunning", @"Global\SampleNotesRunning"],
        };

        record.Write(path);
        var read = UninstallRecord.Read(path)!;

        Assert.Equal((record.AppId, record.AppName, record.AppFolder, record.AllUsers, record.ChangesAssociations),
            (read.AppId, read.AppName, read.AppFolder, read.AllUsers, read.ChangesAssociations));
        Assert.Equal(record.Items, read.Items);
        Assert.Equal(record.Mutexes, read.Mutexes);

        // The language, with the uninstaller's texts.
        Assert.Equal(record.Language.Name, read.Language.Name);
        Assert.Equal((record.Language.Options.Name, record.Language.Options.Id, record.Language.Options.CodePage, true),
            (read.Language.Options.Name, read.Language.Options.Id, read.Language.Options.CodePage, read.Language.Options.RightToLeft));
        Assert.Equal(record.Language.Options.Fonts.OrderBy(each => each.Key), read.Language.Options.Fonts.OrderBy(each => each.Key));
        Assert.Equal(record.Language.Messages.OrderBy(each => each.Key), read.Language.Messages.OrderBy(each => each.Key));
        Assert.Equal("Remove Sample Notes?", read.Text("confirmuninstall"));
        Assert.Equal("", read.Text("NotOneOfThem"));

        // The same record always makes the same bytes.
        var bytes = File.ReadAllBytes(path);
        record.Write(path);
        Assert.Equal(bytes, File.ReadAllBytes(path));

        Assert.Null(UninstallRecord.Read(files.Path("None.mfi")));
        Assert.Null(UninstallRecord.Read(files.WriteBytes("Cut.mfi", bytes[..^1])));
        Assert.Null(UninstallRecord.Read(files.WriteBytes("Short.mfi", bytes[..12])));
        Assert.Null(UninstallRecord.Read(files.WriteBytes("Other.mfi", [.. "MFISETUP"u8, .. bytes[8..]])));
        bytes[20] ^= 1;
        Assert.Null(UninstallRecord.Read(files.WriteBytes("Changed.mfi", bytes)));
    }

    [Fact]
    public void ARecordOfAnotherLayout_IsNoRecord()
    {
        using var files = TestInstaller.Empty();
        var path = files.Path("unins000.mfi");
        new UninstallRecord { AppId = "Sample", AppName = "Sample Notes", AppFolder = @"C:\Sample Notes", AllUsers = false, Language = TestRecord.Language(), Items = [] }
            .Write(path);

        // The layout's number comes after the mark, and the SHA-256 of everything before it is at the end.
        var bytes = File.ReadAllBytes(path);
        Assert.Equal(4, BitConverter.ToInt32(bytes, 8));
        foreach (var layout in new[] { 1, 2, 3, 5 })
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), layout);
            System.Security.Cryptography.SHA256.HashData(bytes.AsSpan(0, bytes.Length - 32)).CopyTo(bytes.AsSpan(bytes.Length - 32));
            Assert.Null(UninstallRecord.Read(files.WriteBytes($"Layout{layout}.mfi", bytes)));
        }
    }

    [Fact]
    public void ALaterRecord_AddsToAnEarlierOne_EachThingOnce()
    {
        var earlier = new UninstallRecord
        {
            AppId = "Sample", AppName = "Sample Notes", AppFolder = @"C:\Old", AllUsers = false, ChangesAssociations = true, Language = TestRecord.Language(),
            Items = [new(RecordKind.File, @"C:\Old\A.txt"), new(RecordKind.RegistryValue, "Software\\Sample", RegistryRoot.Hkcu, "Name")],
        };
        var later = new UninstallRecord
        {
            AppId = "Sample", AppName = "Sample Notes 2", AppFolder = @"C:\New", AllUsers = false, Language = TestRecord.Language(rightToLeft: true),
            Items = [new(RecordKind.File, @"c:\old\a.TXT"), new(RecordKind.File, @"C:\New\B.txt"), new(RecordKind.RegistryValue, "software\\sample", RegistryRoot.Hkcu, "NAME")],
        };

        var both = later.After(earlier);

        // The later installation's name, folder and language; an association either made is still one to tell
        // Windows about.
        Assert.Equal(@"C:\New", both.AppFolder);
        Assert.Equal("Sample Notes 2", both.AppName);
        Assert.Same(later.Language, both.Language);
        Assert.True(both.ChangesAssociations);
        Assert.Equal([.. earlier.Items, new RecordItem(RecordKind.File, @"C:\New\B.txt")], both.Items);
        Assert.Same(later, later.After(null));
    }

    // An installation over an earlier one

    [Fact]
    public void ASecondInstallation_FindsTheFirstsFolderGroupTasksAndLanguage()
    {
        using var test = TestInstallation.Sample();
        var script = test.Package.Script;
        var constants = new SetupConstants(test.Places, test.Language());
        var appId = UninstallEntry.AppId(script, constants);

        // Nothing installed: the script's own.
        Assert.Null(UninstallEntry.Read(test.Places, appId));
        Assert.Equal(test.AppFolder, InstallDefaults.AppFolder(script, constants, null));
        Assert.Equal("Sample Notes", InstallDefaults.GroupName(script, constants, null));
        Assert.Equal(["desktopicon", "notes"], InstallDefaults.Tasks(script, null));

        var folder = Path.Combine(test.Places.Place("elsewhere"), "Notes");
        var result = test.Install(test.Request("startup") with { AppFolder = folder, GroupName = "Notes", Language = test.Language("nl") });
        Assert.Equal(InstallOutcome.Installed, result.Outcome);

        var previous = UninstallEntry.Read(test.Places, appId)!;
        Assert.Equal(folder, previous.AppFolder);
        Assert.Equal("Notes", previous.GroupName);
        Assert.Equal(["startup"], previous.SelectedTasks);
        Assert.Equal(["desktopicon", "notes"], previous.DeselectedTasks);
        Assert.Equal("nl", previous.Language);
        Assert.False(previous.MadeByInnoSetup);

        Assert.Equal(folder, InstallDefaults.AppFolder(script, constants, previous));
        Assert.Equal("Notes", InstallDefaults.GroupName(script, constants, previous));
        Assert.Equal(["startup"], InstallDefaults.Tasks(script, previous));

        // A task the earlier version didn't have starts as the script has it.
        Assert.Equal(["desktopicon", "startup"], InstallDefaults.Tasks(script, previous with { DeselectedTasks = ["notes"] }));
    }

    [Fact]
    public void WithUsePreviousAppDirOff_TheFolderIsTheScripts()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """
            UsePreviousAppDir=no

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion
            """, ("A.txt", "a"));
        var constants = new SetupConstants(test.Places, test.Language());
        var previous = new PreviousInstallation(@"C:\Elsewhere", "Notes", [], [], "en", MadeByInnoSetup: false);

        Assert.Equal(test.AppFolder, InstallDefaults.AppFolder(test.Package.Script, constants, previous));
        Assert.Equal("Notes", InstallDefaults.GroupName(test.Package.Script, constants, previous));
    }

    [Fact]
    public void InstallDelete_TakesAwayWhatAnEarlierVersionLeft_BeforeInstalling()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.WriteAllText(test.App("Old1.txt"), "old");
        File.WriteAllText(test.App("Older.txt"), "old");
        File.WriteAllText(test.App("Kept.txt"), "kept");
        Directory.CreateDirectory(test.App(@"Cache\Pages"));
        File.WriteAllText(test.App(@"Cache\Pages\1.bin"), "cached");
        Directory.CreateDirectory(test.App("Drafts"));
        File.WriteAllText(test.Group("Old Notes.lnk"), "an old shortcut");

        var result = test.Installed();

        Assert.False(File.Exists(test.App("Old1.txt")));
        Assert.False(File.Exists(test.App("Older.txt")));
        Assert.True(File.Exists(test.App("Kept.txt")));
        Assert.False(Directory.Exists(test.App("Cache")));
        Assert.False(Directory.Exists(test.App("Drafts")));
        Assert.False(File.Exists(test.Group("Old Notes.lnk")));

        // What was set aside in case the installation failed is gone.
        Assert.Empty(result.LeftBehind);
        Assert.Equal([test.AppFolder], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(test.AppFolder)!));
    }

    [Fact]
    public void InstallDelete_LeavesAFolderThatIsNotEmpty_WhenItIsToGoOnlyIfEmpty()
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.App("Drafts"));
        File.WriteAllText(test.App(@"Drafts\Letter.txt"), "a draft");

        test.Installed();

        Assert.Equal("a draft", File.ReadAllText(test.App(@"Drafts\Letter.txt")));
    }

    // Files that are already there

    [Theory]
    [InlineData(2, 1, true)]
    [InlineData(1, 2, false)]
    [InlineData(1, 1, false)]
    public void WithoutIgnoreVersion_AProgramIsReplacedOnlyByALaterVersion(int installed, int existing, bool replaced)
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "Tool.exe"; DestDir: "{app}"
            """, files => Program(files.Path("Tool.exe"), installed));
        Directory.CreateDirectory(test.AppFolder);
        Program(test.App("Tool.exe"), existing);
        var there = File.ReadAllBytes(test.App("Tool.exe"));

        test.Installed();

        Assert.Equal(replaced ? File.ReadAllBytes(test.Files.Path("Tool.exe")) : there, File.ReadAllBytes(test.App("Tool.exe")));
        Assert.Contains(new RecordItem(RecordKind.File, test.App("Tool.exe")), UninstallRecord.Read(test.App("unins000.mfi"))!.Items);
    }

    [Fact]
    public void WithoutIgnoreVersion_AFileWithNoVersionIsReplaced_AndWithIgnoreVersionSoIsALaterOne()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "Letter.note"; DestDir: "{app}"
            Source: "Tool.exe"; DestDir: "{app}"; Flags: ignoreversion
            """, files => Program(files.Path("Tool.exe"), 1), ("Letter.note", "new"));
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Letter.note"), "the one that was there");
        Program(test.App("Tool.exe"), 2);

        test.Installed();

        Assert.Equal("new", File.ReadAllText(test.App("Letter.note")));
        Assert.Equal(File.ReadAllBytes(test.Files.Path("Tool.exe")), File.ReadAllBytes(test.App("Tool.exe")));
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(null, 5UL, false)]
    [InlineData(5UL, null, true)]
    [InlineData(6UL, 5UL, true)]
    [InlineData(5UL, 5UL, false)]
    [InlineData(4UL, 5UL, false)]
    public void AVersion_ReplacesAnEarlierOne_AndAFileWithNone(ulong? installed, ulong? existing, bool replaces)
    {
        Assert.Equal(replaces, FileVersion.Replaces(installed, existing));
    }

    [Fact]
    public void AFilesVersion_IsItsFourNumbers_AndATextFileHasNone()
    {
        using var files = TestInstaller.Empty();
        var program = files.Path("Tool.exe");
        File.Copy(TestInstaller.StandInEngine, program);
        ExeResources.Set(program, null, VersionResource.Build([1, 2, 3, 4], [1, 2, 3, 4], [new("FileDescription", "Sample")]));

        Assert.Equal(0x0001_0002_0003_0004UL, FileVersion.Of(program));
        Assert.Null(FileVersion.Of(files.Write("Notes.txt", "notes")));
        Assert.Null(FileVersion.Of(files.Path("None.exe")));
    }

    /// <summary>A program with a version: a copy of the tests' own, with other version details.</summary>
    private static void Program(string path, int major)
    {
        File.Copy(TestInstaller.StandInEngine, path);
        ushort[] version = [(ushort)major, 0, 0, 0];
        ExeResources.Set(path, null, VersionResource.Build(version, version, [new("FileDescription", "Sample")]));
    }

    [Fact]
    public void AFileInUse_IsTriedAgain_AndThenItIsThePersonsChoice()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.WriteAllText(test.App("Notes.txt"), "open in another program");
        var inUse = new FileStream(test.App("Notes.txt"), FileMode.Open, FileAccess.Read, FileShare.None);
        try
        {
            test.Events.Answer = _ =>
            {
                inUse.Dispose();
                return FileAnswer.TryAgain;
            };

            test.Installed();
        }
        finally
        {
            inUse.Dispose();
        }

        var problem = Assert.Single(test.Events.Problems);
        Assert.Equal(FileProblemKind.NotWritten, problem.Kind);
        Assert.Equal(test.App("Notes.txt"), problem.Path);
        Assert.StartsWith("An error occurred while trying to replace the existing file:\r\n" + test.App("Notes.txt"), problem.Message);
        Assert.Equal(File.ReadAllBytes(test.Source("Notes.txt")), File.ReadAllBytes(test.App("Notes.txt")));
    }

    [Fact]
    public void AFileInUse_CanBeLeftOut_AndTheRestIsInstalled()
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Notes.txt"), "open in another program");
        using (new FileStream(test.App("Notes.txt"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            test.Events.Answer = _ => FileAnswer.Skip;

            test.Installed();
        }

        Assert.Equal("open in another program", File.ReadAllText(test.App("Notes.txt")));
        Assert.True(File.Exists(test.App(@"Templates\List.note")));
        Assert.DoesNotContain(new RecordItem(RecordKind.File, test.App("Notes.txt")), UninstallRecord.Read(test.App("unins000.mfi"))!.Items);
    }

    [Theory]
    [InlineData(FileAnswer.TryAgain)]
    [InlineData(FileAnswer.Skip)]
    public void AReadOnlyFile_IsReplacedOnlyOnThePersonsAnswer(FileAnswer answer)
    {
        using var test = TestInstallation.Sample();
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Notes.txt"), "read-only");
        File.SetAttributes(test.App("Notes.txt"), FileAttributes.ReadOnly);
        try
        {
            test.Events.Answer = _ => answer;

            test.Installed();

            var problem = Assert.Single(test.Events.Problems);
            Assert.Equal(FileProblemKind.ReadOnly, problem.Kind);
            Assert.Equal("The existing file could not be replaced because it is marked read-only.", problem.Message);
            Assert.Equal(answer == FileAnswer.Skip, File.GetAttributes(test.App("Notes.txt")).HasFlag(FileAttributes.ReadOnly));
            Assert.Equal(answer == FileAnswer.Skip ? "read-only"u8.ToArray() : File.ReadAllBytes(test.Source("Notes.txt")), File.ReadAllBytes(test.App("Notes.txt")));
        }
        finally
        {
            File.SetAttributes(test.App("Notes.txt"), FileAttributes.Normal);
        }
    }

    // Undoing

    [Fact]
    public void ACancelledInstallation_LeavesNothing()
    {
        using var test = TestInstallation.Sample();
        var before = test.Everything();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        test.Events.OnStatus = status =>
        {
            if (status == "Creating registry entries...") cancelled.Cancel();
        };

        var result = Installer.Run(test.Request("desktopicon", "startup", "notes"), test.Events, cancelled.Token);

        Assert.Equal(InstallOutcome.Cancelled, result.Outcome);
        Assert.Empty(result.NotUndone);
        Assert.Null(result.Error);
        Assert.Equal("Rolling back changes...", test.Events.Statuses[^1]);
        Assert.Equal(before, test.Everything());
        Assert.Empty(test.Started);
        Assert.Equal(0, test.Places.AssociationNotices);
    }

    [Fact]
    public void AnInstallationCancelledPartWayThroughAFile_LeavesNothing()
    {
        using var test = TestInstallation.Sample();
        var before = test.Everything();
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        test.Events.OnWriting = path =>
        {
            if (path.EndsWith("Index.txt", StringComparison.Ordinal)) cancelled.Cancel();
        };

        var result = Installer.Run(test.Request(), test.Events, cancelled.Token);

        Assert.Equal(InstallOutcome.Cancelled, result.Outcome);
        Assert.Empty(result.NotUndone);
        Assert.Equal(before, test.Everything());
    }

    [Fact]
    public void AFailedInstallation_LeavesNothing_AndTellsWhy()
    {
        using var test = TestInstallation.Sample();

        // A file where the script's Templates folder goes, so the folder can't be made.
        Directory.CreateDirectory(test.AppFolder);
        File.WriteAllText(test.App("Templates"), "in the way");
        var before = test.Everything();

        var result = test.Install("desktopicon", "notes");

        Assert.Equal(InstallOutcome.Failed, result.Outcome);
        Assert.StartsWith($"Setup was unable to create the directory \"{test.App("Templates")}\"", result.Error);
        Assert.Empty(result.NotUndone);
        Assert.Equal(before, test.Everything());
    }

    [Fact]
    public void AnUpgradeThatFails_LeavesTheEarlierInstallationAsItWas()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon");

        // What a person and an earlier version left: a changed file, a read-only one, and what [InstallDelete] names.
        File.WriteAllText(test.App("Notes.txt"), "changed since it was installed");
        File.SetAttributes(test.App(@"Templates\List.note"), File.GetAttributes(test.App(@"Templates\List.note")) | FileAttributes.ReadOnly);
        File.WriteAllText(test.App("Old1.txt"), "old");
        Directory.CreateDirectory(test.App(@"Cache\Pages"));
        File.WriteAllText(test.App(@"Cache\Pages\1.bin"), "cached");
        Directory.CreateDirectory(test.App("Drafts"));
        File.WriteAllText(test.Group("Old Notes.lnk"), "an old shortcut");
        using (var key = test.Places.Root(RegistryRoot.Hkcu).CreateSubKey(@"Software\Example Works\Sample Notes"))
            key.SetValue("InstallFolder", "somewhere else");
        try
        {
            var before = test.Everything();
            test.Events.Answer = _ => FileAnswer.TryAgain;

            // The record can't be replaced, which is the last thing that can go wrong: everything else is done by then.
            InstallResult result;
            using (new FileStream(test.App("unins000.mfi"), FileMode.Open, FileAccess.Read, FileShare.None))
                result = test.Install("startup", "notes");

            Assert.Equal(InstallOutcome.Failed, result.Outcome);
            Assert.NotNull(result.Error);
            Assert.Empty(result.NotUndone);
            Assert.Equal(before, test.Everything());

            // The one notice is the first installation's.
            Assert.Equal(1, test.Places.AssociationNotices);
        }
        finally
        {
            File.SetAttributes(test.App(@"Templates\List.note"), FileAttributes.Normal);
        }
    }

    // What is not installed: a script with [Code], asked for without what runs the code.  Setup always gives it
    // (TDD 4.6), so this is a request made wrongly, and nothing is passed over.

    [Fact]
    public void AScriptWithCode_IsNotInstalled_WithoutWhatRunsIt()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion

            [Code]
            function InitializeSetup(): Boolean;
            begin
              Result := True;
            end;
            """, ("A.txt", "a"));
        var before = test.Everything();

        var result = test.Install();

        Assert.Equal((InstallOutcome.Refused, InstallRefusal.Code), (result.Outcome, result.Refusal));
        Assert.Equal(before, test.Everything());
        Assert.Empty(test.Events.Statuses);
    }

    [Fact]
    public void AScriptWithACheck_IsNotInstalled_WithoutWhatAsksIt()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion

            [Run]
            Filename: "{app}\A.txt"; Check: IsWanted

            [Code]
            function IsWanted: Boolean;
            begin
              Result := True;
            end;
            """, ("A.txt", "a"));

        var result = test.Install();

        Assert.Equal((InstallOutcome.Refused, InstallRefusal.Code), (result.Outcome, result.Refusal));
        Assert.True(Installer.HasCode(test.Package.Script));
        Assert.False(Directory.Exists(test.AppFolder));
    }

    [Fact]
    public void TheSample_HasNoCode()
    {
        using var test = TestInstallation.Sample();

        Assert.False(Installer.HasCode(test.Package.Script));
    }

    // An installation Inno Setup made

    [Fact]
    public void AnInstallationInnoSetupMade_IsTakenOver()
    {
        using var test = TestInstallation.Sample();
        test.LooksLikeInnoSetups();
        Assert.True(UninstallEntry.Read(test.Places, "{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}")!.MadeByInnoSetup);

        test.Installed("desktopicon");

        // Inno Setup's record and its uninstaller's texts are gone, and the uninstaller is this setup's.
        Assert.False(File.Exists(test.App("unins000.dat")));
        Assert.False(File.Exists(test.App("unins000.msg")));
        Assert.Equal(PackageState.None, InstallerPackage.Open(test.App("unins000.exe"), out _));
        Assert.NotEqual("Inno Setup's uninstaller stands here.", File.ReadAllText(test.App("unins000.exe")));

        // One uninstall entry, the same one, with this installation's values.
        using (var entry = test.Key(EntryKey))
        {
            Assert.Equal("Sample Notes version 1.2.3", entry.GetValue("DisplayName"));
            Assert.Equal("desktopicon", entry.GetValue("Inno Setup: Selected Tasks"));
        }

        Assert.False(UninstallEntry.Read(test.Places, "{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}")!.MadeByInnoSetup);

        // The record has what this installer installs.  What only the older installation knew about is not in it:
        // the file stays where it is, and stays when the application is uninstalled (TDD 10).
        var record = UninstallRecord.Read(test.App("unins000.mfi"))!;
        Assert.Contains(new RecordItem(RecordKind.File, test.App("Notes.txt")), record.Items);
        Assert.DoesNotContain(record.Items, item => item.Path.EndsWith("Legacy.txt", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("From the older version.", File.ReadAllText(test.App("Legacy.txt")));

        // Nothing of setup's own working files is left beside the folder.
        Assert.Equal([test.AppFolder], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(test.AppFolder)!));
    }

    [Fact]
    public void ATakeoverThatFails_LeavesInnoSetupsInstallationAsItWas()
    {
        using var test = TestInstallation.Sample();
        test.LooksLikeInnoSetups();

        // This installation's record can't be written: a folder has its name.  That comes after Inno Setup's record
        // has been set aside and its uninstaller replaced.
        Directory.CreateDirectory(test.App("unins000.mfi"));
        var before = test.Everything();

        var result = test.Install();

        Assert.Equal(InstallOutcome.Failed, result.Outcome);
        Assert.Empty(result.NotUndone);
        Assert.Equal(before, test.Everything());
        Assert.Equal("Inno Setup's record stands here.", File.ReadAllText(test.App("unins000.dat")));
        Assert.Equal("Inno Setup's uninstaller stands here.", File.ReadAllText(test.App("unins000.exe")));
    }

    // [Run] and ChangesAssociations

    [Fact]
    public void TheSamplesPrograms_AreRunInOrder_AndThoseForTheLastPageHandedBack()
    {
        using var test = TestInstallation.Sample();

        var result = test.Installed();

        Assert.Equal([new ProgramToRun(test.App(@"Program\SampleNotes.txt"), "Run SampleNotes.txt", NoWait: true),
            new ProgramToRun(test.App(@"Program\Setup.txt"), "Run Setup.txt", NoWait: false)], test.Started);
        // Those marked postinstall run as the person who started setup, also when setup has administrator rights
        // (TDD 5.4); the others run as setup does.
        Assert.Equal([new ProgramToRun(test.App(@"Program\SampleNotes.txt"), "Launch Sample Notes", NoWait: true) { AsOriginalUser = true },
            new ProgramToRun(test.App(@"Program\Readme.txt"), "Run Readme.txt", NoWait: false) { AsOriginalUser = true }], result.AfterInstall);
        Assert.Empty(test.Events.Notices);
        Assert.Equal(1, test.Places.AssociationNotices);
    }

    [Fact]
    public void ASilentInstallation_LeavesOutWhatIsMarkedForIt_AndRunsTheRest()
    {
        using var test = TestInstallation.Sample();

        var result = test.Install(test.Request() with { Silent = true });

        // It has no last page: the program offered there is run, unless it is marked skipifsilent.
        Assert.Equal(["Run SampleNotes.txt", "Run Setup.txt", "Run Readme.txt"], test.Started.Select(program => program.Description));
        Assert.Equal([false, false, true], test.Started.Select(program => program.AsOriginalUser));
        Assert.Empty(result.AfterInstall);
    }

    [Fact]
    public void AProgramThatCantBeStarted_IsReported_AndTheRestStillRun()
    {
        using var test = TestInstallation.Sample();
        test.Starts = program => program.NoWait is false;

        var result = test.Installed();

        Assert.Equal(2, test.Started.Count);
        Assert.Equal("Unable to execute file:\r\n" + test.App(@"Program\SampleNotes.txt"), Assert.Single(test.Events.Notices));
        Assert.Equal(InstallOutcome.Installed, result.Outcome);
    }

    [Fact]
    public void Start_RunsAProgramAndWaits_AndGivesFalseForOneThatIsNotThere()
    {
        using var files = TestInstaller.Empty();

        // A program of Windows' own that does nothing when it is given nothing.
        Assert.Equal(new ProgramStart(true, 0), Installer.Start(new ProgramToRun(Path.Combine(Environment.SystemDirectory, "doskey.exe"), "", NoWait: false)));
        Assert.False(Installer.Start(new ProgramToRun(files.Path("None.exe"), "", NoWait: false)).Started);
    }

    // For everyone, and where things go

    [Fact]
    public void AnInstallationForAllUsers_UsesEveryonesFoldersAndRegistry()
    {
        using var test = TestInstallation.Sample(allUsers: true);

        test.Installed("desktopicon");

        Assert.Equal(Path.Combine(test.Places.Place("commonpf"), "Sample Notes"), test.AppFolder);
        Assert.True(File.Exists(test.App("Notes.txt")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("commonprograms"), "Sample Notes", "Sample Notes.lnk")));
        Assert.True(File.Exists(Path.Combine(test.Places.Place("commondesktop"), "Sample Notes.lnk")));
        Assert.True(test.HasKey(EntryKey, RegistryRoot.Hklm));
        Assert.False(test.HasKey(EntryKey));
        Assert.True(UninstallRecord.Read(test.App("unins000.mfi"))!.AllUsers);

        // The script's own entries are where the script puts them.
        Assert.True(test.HasKey(@"Software\Example Works\Sample Notes"));
    }

    [Fact]
    public void TheConstants_FollowTheInstallation()
    {
        using var test = TestInstallation.Sample();
        using var everyone = new TestPlaces(test.Files.Path("Everyone"), allUsers: true);
        var parameters = new Dictionary<string, string> { ["MODE"] = "fast" };
        var one = new SetupConstants(test.Places, test.Language(), parameters);
        var all = new SetupConstants(everyone, test.Language());

        // Before the folder and the group are chosen they have no value.
        Assert.Throws<InvalidOperationException>(() => one.Expand(@"{app}\Notes.txt"));
        Assert.Throws<InvalidOperationException>(() => one.Expand(@"{group}\Notes"));
        one.AppFolder = @"C:\Sample Notes";
        one.GroupName = "Notes";

        Assert.Equal(@"C:\Sample Notes\Notes.txt", one.Expand(@"{app}\Notes.txt"));
        Assert.Equal(@"C:\Sample Notes\unins000.exe", one.Expand("{uninstallexe}"));
        Assert.Equal(Path.Combine(test.Places.Place("userprograms"), "Notes"), one.Expand("{group}"));
        Assert.Equal("fast", one.Expand("{param:Mode|slow}"));
        Assert.Equal("slow", one.Expand("{param:Other|slow}"));
        Assert.Equal("Launch Notes", one.Expand("{cm:LaunchProgram,Notes}"));

        // One person has a single Program Files and a single Common Files.
        (string Constant, string One, string All)[] folders =
        [
            ("autopf", "userpf", "commonpf"), ("autopf32", "userpf", "commonpf32"), ("autopf64", "userpf", "commonpf64"),
            ("autocf", "usercf", "commoncf"), ("autocf32", "usercf", "commoncf32"), ("autocf64", "usercf", "commoncf64"),
            ("autodesktop", "userdesktop", "commondesktop"), ("autoprograms", "userprograms", "commonprograms"),
            ("autostartmenu", "userstartmenu", "commonstartmenu"), ("autostartup", "userstartup", "commonstartup"),
            ("autodocs", "userdocs", "commondocs"), ("autoappdata", "userappdata", "commonappdata"),
            ("autotemplates", "usertemplates", "commontemplates"), ("autofonts", "userfonts", "commonfonts"),
        ];
        foreach (var (constant, forOne, forAll) in folders)
        {
            Assert.Equal(test.Places.Place(forOne), one.Expand("{" + constant + "}"));
            Assert.Equal(everyone.Place(forAll), all.Expand("{" + constant + "}"));
        }
    }

    [Fact]
    public void WindowsPlaces_GivesEveryFolderConstantAFolder()
    {
        using var places = new WindowsPlaces(allUsers: false, Path.Combine(Path.GetTempPath(), "Setup.exe"));
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        string[] names =
        [
            "src", "win", "sys", "sysnative", "syswow64", "sd", "commonpf", "commonpf32", "commonpf64", "commoncf", "commoncf32",
            "commoncf64", "commonfonts", "localappdata", "userappdata", "commonappdata", "userpf", "usercf", "userfonts",
            "userfavorites", "usersavedgames", "usersendto", "userdesktop", "commondesktop", "userdocs", "commondocs",
            "userprograms", "commonprograms", "userstartmenu", "commonstartmenu", "userstartup", "commonstartup",
            "usertemplates", "commontemplates",
        ];
        foreach (var name in names)
        {
            var folder = places.Folder(name);
            Assert.True(folder is { Length: > 1 } && folder[1] == ':', $"{name}: {folder}");
        }

        Assert.Null(places.Folder("app"));
        Assert.Null(places.Folder("nosuchfolder"));
        Assert.False(places.AllUsers);
        Assert.Equal(Path.GetTempPath().TrimEnd('\\'), places.Folder("src"));
        Assert.Equal(Environment.SystemDirectory, places.Folder("sys"));

        // The three Windows has no older name for.
        Assert.Equal(Path.Combine(local, "Programs"), places.Folder("userpf"));
        Assert.Equal(Path.Combine(local, "Programs", "Common"), places.Folder("usercf"));
        Assert.Equal("Saved Games", Path.GetFileName(places.Folder("usersavedgames")));

        using var software = places.Root(RegistryRoot.Hkcu).OpenSubKey("Software");
        Assert.NotNull(software);
        Assert.Same(places.Root(RegistryRoot.Hkcu), places.Root(RegistryRoot.Hkcu));
    }

    [Fact]
    public void WindowsPlaces_MakesSetupsTemporaryFolderWhenAsked_AndRemovesItAfterwards()
    {
        string temporary;
        using (var places = new WindowsPlaces(allUsers: true, Path.Combine(Path.GetTempPath(), "Setup.exe")))
        {
            temporary = places.Folder("tmp")!;

            Assert.True(Directory.Exists(temporary));
            Assert.Equal(temporary, places.Folder("tmp"));
            Assert.Equal(TemporaryFolders.ForThisProgram.Parent.TrimEnd('\\'), Path.GetDirectoryName(temporary));
            Assert.Matches(@"^mfi-[0-9a-f]{8}\.tmp$", Path.GetFileName(temporary));
            File.WriteAllText(Path.Combine(temporary, "Left.txt"), "left by a script");
        }

        Assert.False(Directory.Exists(temporary));
    }

    [Fact]
    public void WhatWentWrong_IsInWindowsWords_WhereTheErrorIsWindows()
    {
        // The engine is built without .NET's own texts, so these are the words a person sees.
        Assert.Equal(Marshal.GetPInvokeErrorMessage(32).Trim(), Native.ErrorText(new IOException("IO_SharingViolation_NoFileName", unchecked((int)0x80070020))));
        Assert.Equal(Marshal.GetPInvokeErrorMessage(5).Trim(), Native.ErrorText(new UnauthorizedAccessException()));
        Assert.Equal(Marshal.GetPInvokeErrorMessage(2).Trim(), Native.ErrorText(new FileNotFoundException()));
        Assert.Equal("Its own words.", Native.ErrorText(new InvalidOperationException("Its own words.")));
        Assert.NotEqual("", Marshal.GetPInvokeErrorMessage(32).Trim());
    }

    [Fact]
    public void DeletingAFolder_RemovesALinkInIt_AndNotWhatTheLinkPointsAt()
    {
        using var files = TestInstaller.Empty();
        var kept = files.Write(@"Elsewhere\Kept.txt", "kept");
        File.SetAttributes(files.Write(@"Gone\Sub\ReadOnly.txt", "gone"), FileAttributes.ReadOnly);

        // A junction, which needs no permission to make: .NET makes only the kind of link that does.
        using (var made = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", files.Path(@"Gone\Link"), files.Path("Elsewhere")])
               {
                   UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
               })!)
        {
            made.WaitForExit();
        }

        Assert.True(File.Exists(files.Path(@"Gone\Link\Kept.txt")));

        Undo.DeleteTree(files.Path("Gone"));

        Assert.False(Directory.Exists(files.Path("Gone")));
        Assert.Equal("kept", File.ReadAllText(kept));
    }
}
