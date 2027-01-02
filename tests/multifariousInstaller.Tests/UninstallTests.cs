using System.Diagnostics;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// Uninstalling from an installation's record (TDD 5.3): the sample script <c>Install.iss</c> installed into folders
/// and a registry key of the tests' own, and removed again with the real code.
/// </summary>
public class UninstallTests
{
    private const string EntryKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{5D1C7A90-3E42-4B7F-8A16-C0E9D2F4B683}_is1";

    /// <summary>The registry of a test after an uninstallation that left nothing: the keys above the uninstall
    /// entry, which Windows has anyway.</summary>
    private static readonly string[] EmptyRegistry =
    [
        @"HKCU\", @"HKCU\Software\", @"HKCU\Software\Microsoft\", @"HKCU\Software\Microsoft\Windows\",
        @"HKCU\Software\Microsoft\Windows\CurrentVersion\", @"HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\", @"HKLM\",
    ];

    // The whole installation

    [Fact]
    public void TheSample_Uninstalled_LeavesNothingItMade()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon", "startup");
        Assert.NotEmpty(test.Paths());

        var left = test.Uninstall();

        // Every file, shortcut and folder, the folders the installation made above its own included, the uninstaller
        // and the record; and in the registry the application's key, its maker's, and the uninstall entry.
        Assert.Empty(left);
        Assert.Empty(test.Paths());
        Assert.Equal(EmptyRegistry, test.Places.RegistryLines());
    }

    [Fact]
    public void AFileType_IsRemoved_ByTheFlagsItsEntriesHave()
    {
        using var test = TestInstallation.Sample();
        test.Installed("notes");

        Assert.Empty(test.Uninstall());

        // The type's own key goes with everything in it.  The value under .note goes, and its key stays: the
        // script has no flag that removes it.
        Assert.False(test.HasKey(@"Software\Classes\SampleNotes.note"));
        using var progIds = test.Key(@"Software\Classes\.note\OpenWithProgids");
        Assert.Empty(progIds.GetValueNames());
        Assert.False(test.HasKey(EntryKey));
        Assert.Empty(test.Paths());
    }

    [Fact]
    public void Uninstalling_TellsHowFarItHasGot()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon");
        var reports = new List<InstallProgress>();

        test.Uninstall(reports.Add);

        var total = reports[0].Total;
        Assert.Equal(new InstallProgress(0, total), reports[0]);
        Assert.Equal(new InstallProgress(total, total), reports[^1]);
        Assert.Equal(Enumerable.Range(0, (int)total + 1).Select(done => new InstallProgress(done, total)), reports);
    }

    [Fact]
    public void AnUpgradeUninstalled_TakesWhatTheEarlierVersionMadeToo()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon", "notes");
        test.Installed("startup");
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userdesktop"), "Sample Notes.lnk")));

        Assert.Empty(test.Uninstall());

        Assert.Empty(test.Paths());
        Assert.False(test.HasKey(@"Software\Classes\SampleNotes.note"));
        Assert.False(test.HasKey(@"Software\Example Works"));
    }

    [Fact]
    public void ChangedAssociations_AreToldToWindowsAgain()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        Assert.Equal(1, test.Places.AssociationNotices);

        test.Uninstall();

        Assert.Equal(2, test.Places.AssociationNotices);
    }

    // What stays

    [Fact]
    public void WhatAPersonPutInTheFolder_Stays_AndTheFolderWithIt()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.WriteAllText(test.App("Mine.txt"), "mine");
        File.WriteAllText(test.App(@"Program\Help\Own notes.txt"), "mine");

        var left = test.Uninstall();

        // Nothing is reported: these were never the installation's to remove.
        Assert.Empty(left);
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Mine.txt", @"userpf\Sample Notes\Program",
            @"userpf\Sample Notes\Program\Help", @"userpf\Sample Notes\Program\Help\Own notes.txt"], test.Paths());
    }

    [Fact]
    public void AFileThatIsOpenElsewhere_IsLeftAndReported_AndTheRestGoes()
    {
        using var test = TestInstallation.Sample();
        test.Installed("desktopicon");

        List<string> left;
        using (new FileStream(test.App(@"Program\Readme.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
            left = test.Uninstall();

        Assert.Equal([test.App(@"Program\Readme.txt")], left);
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Program", @"userpf\Sample Notes\Program\Readme.txt"], test.Paths());
        Assert.False(test.HasKey(EntryKey));
    }

    [Fact]
    public void AFileMarkedReadOnly_IsLeftAndReported()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.SetAttributes(test.App("Notes.txt"), FileAttributes.ReadOnly);

        var left = test.Uninstall();

        Assert.Equal([test.App("Notes.txt")], left);
        Assert.True(File.Exists(test.App("Notes.txt")));
        File.SetAttributes(test.App("Notes.txt"), FileAttributes.Normal);
    }

    [Fact]
    public void AnEntryThatNamesAnotherFolder_IsAnotherInstallations_AndStays()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        using (var entry = test.Places.Root(RegistryRoot.Hkcu).OpenSubKey(EntryKey, writable: true)!)
            entry.SetValue("Inno Setup: App Path", Path.Combine(test.Places.Place("elsewhere"), "Sample Notes"));

        Assert.Empty(test.Uninstall());

        Assert.True(test.HasKey(EntryKey));
        Assert.Empty(test.Paths());
    }

    // The registry

    [Fact]
    public void RegistryEntries_AreUndoneLastFirst()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion

            [Registry]
            Root: HKCU; Subkey: "Software\Maker"; Flags: uninsdeletekeyifempty
            Root: HKCU; Subkey: "Software\Maker\App"; ValueType: string; ValueName: "Folder"; ValueData: "{app}"; Flags: uninsdeletekey
            Root: HKCU; Subkey: "Software\Late\App"; ValueType: string; ValueName: "Folder"; ValueData: "{app}"; Flags: uninsdeletekey
            Root: HKCU; Subkey: "Software\Late"; Flags: uninsdeletekeyifempty
            Root: HKCU; Subkey: "Software\Both"; ValueType: string; ValueName: "Folder"; ValueData: "{app}"; Flags: uninsdeletevalue uninsdeletekeyifempty
            Root: HKCU; Subkey: "Software\Shared"; ValueType: string; ValueName: "Ours"; ValueData: "1"; Flags: uninsdeletevalue uninsdeletekeyifempty
            Root: HKCU; Subkey: "Software\Kept"; ValueType: string; ValueName: "Folder"; ValueData: "{app}"
            """, ("A.txt", "a"));
        test.Installed();
        using (var shared = test.Places.Root(RegistryRoot.Hkcu).OpenSubKey(@"Software\Shared", writable: true)!)
            shared.SetValue("Theirs", "1");

        Assert.Empty(test.Uninstall());

        // A key that goes when it is empty, written before the key inside it, is looked at after that key has gone.
        Assert.False(test.HasKey(@"Software\Maker"));

        // Written after it, it is looked at first, while the key inside it is still there, and stays.
        Assert.True(test.HasKey(@"Software\Late"));
        Assert.False(test.HasKey(@"Software\Late\App"));

        // One entry with both flags: the value goes, then the key, which is empty by then.
        Assert.False(test.HasKey(@"Software\Both"));

        // A key with something else's value in it is not empty.
        using (var shared = test.Key(@"Software\Shared")) Assert.Equal(["Theirs"], shared.GetValueNames());

        // No flag, nothing removed.
        using (var kept = test.Key(@"Software\Kept")) Assert.Equal(test.AppFolder, kept.GetValue("Folder"));
    }

    [Fact]
    public void ARegistryLineWithNoKey_RemovesNothing()
    {
        using var files = TestInstaller.Empty();
        using var places = new TestPlaces(files.Folder);
        using (var key = places.Root(RegistryRoot.Hkcu).CreateSubKey(@"Software\Kept")) key.SetValue("Name", "value");
        var record = new UninstallRecord
        {
            AppId = "Sample", AppName = "Sample Notes", AppFolder = files.Path("App"), AllUsers = false, Language = TestRecord.Language(),
            Items = [new(RecordKind.RegistryKey, "", RegistryRoot.Hkcu), new(RecordKind.RegistryKey, @"\", RegistryRoot.Hkcu),
                new(RecordKind.RegistryKeyIfEmpty, "", RegistryRoot.Hklm)],
        };

        Assert.Empty(Uninstaller.Run(record, places).LeftBehind);

        Assert.Contains(@"HKCU\Software\Kept [Name] String value", places.RegistryLines());
    }

    // [UninstallDelete]

    [Fact]
    public void UninstallDelete_TakesWhatTheProgramMade_AfterTheInstallationsOwnFiles()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        File.WriteAllText(test.App("Today.log"), "log");
        File.WriteAllText(test.App("Yesterday.LOG"), "log");
        File.WriteAllText(test.App(@"Program\Deep.log"), "not in the folder the script names");
        Directory.CreateDirectory(test.App(@"Cache\Pages\Old"));
        File.SetAttributes(Write(test.App(@"Cache\Pages\Old\1.bin")), FileAttributes.ReadOnly);
        Write(test.App(@"Cache\Index.bin"));

        var left = test.Uninstall();

        // The logs by their wildcard, the folder with everything in it, and then the installation folder, which
        // is empty but for the log the script doesn't name.
        Assert.Empty(left);
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Program", @"userpf\Sample Notes\Program\Deep.log"], test.Paths());
    }

    [Fact]
    public void UninstallDelete_RemovesALinkAsALink_AndNeverGoesThroughIt()
    {
        using var test = TestInstallation.Sample();
        test.Installed();
        var kept = test.Files.Write(@"Elsewhere\Kept.txt", "kept");
        Directory.CreateDirectory(test.App("Cache"));
        Junction(test.App(@"Cache\Link"), test.Files.Path("Elsewhere"));
        Assert.True(File.Exists(test.App(@"Cache\Link\Kept.txt")), "The link was not made.");

        // A folder the installation made that has since become a link is not the installation's any more.
        Directory.Delete(test.App(@"Program\Data"));
        Junction(test.App(@"Program\Data"), test.Files.Path("Elsewhere"));

        var left = test.Uninstall();

        Assert.Empty(left);
        Assert.Equal("kept", File.ReadAllText(kept));
        Assert.False(Directory.Exists(test.App("Cache")));
        Assert.True(File.GetAttributes(test.App(@"Program\Data")).HasFlag(FileAttributes.ReparsePoint));

        // With the link taken away by hand, the folder it kept is all that is left.
        Directory.Delete(test.App(@"Program\Data"));
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Program"], test.Paths());
    }

    [Fact]
    public void EachKindOfUninstallDelete_DoesWhatItsTypeHas()
    {
        using var test = TestInstallation.Of(TestInstallation.Setup + """

            [Files]
            Source: "A.txt"; DestDir: "{app}"; Flags: ignoreversion

            [UninstallDelete]
            Type: files; Name: "{app}\Settings.ini"
            Type: files; Name: "{app}\Folder named like a file"
            Type: filesandordirs; Name: "{app}\Temp*"
            Type: dirifempty; Name: "{app}\Empty"
            Type: dirifempty; Name: "{app}\Full"
            Type: files; Name: "{app}\Not there\*.txt"
            """, ("A.txt", "a"));
        test.Installed();
        Write(test.App("Settings.ini"));
        Directory.CreateDirectory(test.App("Folder named like a file"));
        Write(test.App("Temporary.txt"));
        Write(test.App(@"Temp\One.txt"));
        Write(test.App(@"Temp 2\Deep\Two.txt"));
        Directory.CreateDirectory(test.App("Empty"));
        Write(test.App(@"Full\Kept.txt"));

        Assert.Empty(test.Uninstall());

        // Type files takes files alone, and a folder that is not empty stays.
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Folder named like a file", @"userpf\Sample Notes\Full",
            @"userpf\Sample Notes\Full\Kept.txt"], test.Paths());
    }

    // An installation taken over from Inno Setup

    [Fact]
    public void AnInstallationTakenOver_IsUninstalled_ButForWhatOnlyTheOlderVersionKnew()
    {
        using var test = TestInstallation.Sample();
        test.LooksLikeInnoSetups();
        test.Installed("desktopicon");

        Assert.Empty(test.Uninstall());

        // The program, its shortcuts, the uninstaller and the entry are gone, and so are the folders the older
        // version made that this one put something in: the Start menu folder, and the folders inside the
        // installation folder.  The file the older version installed and this one doesn't is left, and so the
        // installation folder is (TDD 10).  The folder every program's Start menu folder is in was there too, and
        // stays.
        Assert.Equal([@"userpf", @"userpf\Sample Notes", @"userpf\Sample Notes\Legacy.txt", "userprograms"], test.Paths());
        Assert.False(test.HasKey(EntryKey));
    }

    [Fact]
    public void AFolderAShortcutGoesInto_IsTheInstallations_OnlyWhenItIsTheStartMenuFolder()
    {
        using var test = TestInstallation.Sample();

        // The desktop and the folder of programs that start with Windows are there before the installation, each
        // with nothing else in it.
        Directory.CreateDirectory(test.Places.Place("userdesktop"));
        Directory.CreateDirectory(test.Places.Place("userstartup"));
        Directory.CreateDirectory(test.Group(""));
        test.Installed("desktopicon", "startup");
        Assert.True(File.Exists(Path.Combine(test.Places.Place("userstartup"), "Sample Notes.lnk")));

        Assert.Empty(test.Uninstall());

        // The Start menu folder goes though this installation didn't make it.  The other two stay, empty, and so
        // does the folder the Start menu folder was in.
        Assert.Equal(["userdesktop", "userprograms", "userstartup"], test.Paths());
    }

    // The uninstaller's texts

    [Fact]
    public void TheRecord_HasTheUninstallersTexts_InTheInstallationsLanguage()
    {
        using var test = TestInstallation.Sample();

        // Every text the uninstaller shows is one Inno Setup's messages have.
        foreach (var id in Uninstaller.Messages) Assert.Contains(id, test.Language("en").Messages.Keys);

        Assert.Equal(InstallOutcome.Installed, test.Install(test.Request() with { Language = test.Language("nl") }).Outcome);
        var record = UninstallRecord.Read(test.App("unins000.mfi"))!;

        Assert.Equal("Sample Notes", record.AppName);
        Assert.True(record.ChangesAssociations);
        Assert.Equal("nl", record.Language.Name);
        Assert.Equal(test.Language("nl").Options.Name, record.Language.Options.Name);
        Assert.Equal(Uninstaller.Messages.Order(StringComparer.OrdinalIgnoreCase), record.Language.Messages.Keys.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Empty(record.Language.CustomMessages);
        Assert.Equal(test.Language("nl").Message("ConfirmUninstall", "Sample Notes"), record.Text("ConfirmUninstall"));
        Assert.Contains("Sample Notes", record.Text("UninstallAppFullTitle"));

        // An upgrade in another language changes the uninstaller's language with it.
        test.Installed();
        Assert.Equal("Sample Notes Uninstall", UninstallRecord.Read(test.App("unins000.mfi"))!.Text("UninstallAppFullTitle"));
    }

    // The copy in the temporary folder

    /// <summary>A temporary folder of the test's, as a program without administrator rights has one.</summary>
    private static TemporaryFolders Folders(string temporary) => new(temporary, restricted: false);

    [Fact]
    public void TheUninstaller_IsCopiedToAFolderOfItsOwn()
    {
        using var files = TestInstaller.Empty();
        var uninstaller = files.WriteBytes(@"App\unins000.exe", [1, 2, 3, 4]);
        var temporary = files.Path("Temp");
        Directory.CreateDirectory(temporary);

        var first = Uninstaller.Copy(uninstaller, Folders(temporary));
        var second = Uninstaller.Copy(uninstaller, Folders(temporary));

        Assert.Equal<byte>([1, 2, 3, 4], File.ReadAllBytes(first));
        Assert.Equal("unins000.exe", Path.GetFileName(first));
        Assert.StartsWith(Path.Combine(temporary, "mfi-uninstall-"), first);
        Assert.Equal("mfi-uninstall-".Length + 8, Path.GetFileName(Path.GetDirectoryName(first))!.Length);
        Assert.NotEqual(first, second);
    }

    [Fact]
    public void OldCopies_AreCleared_AndNothingElse()
    {
        using var files = TestInstaller.Empty();
        var uninstaller = files.WriteBytes(@"App\unins000.exe", [1, 2, 3, 4]);
        var temporary = files.Path("Temp");
        Directory.CreateDirectory(temporary);

        var old = Uninstaller.Copy(uninstaller, Folders(temporary));
        var running = Uninstaller.Copy(uninstaller, Folders(temporary));
        var withMore = Uninstaller.Copy(uninstaller, Folders(temporary));
        var more = Write(Path.Combine(Path.GetDirectoryName(withMore)!, "Other.txt"));
        var other = files.Write(@"Temp\another-program\unins000.exe", "not an uninstaller's copy");
        var elsewhere = files.Write(@"Elsewhere\unins000.exe", "kept");
        Junction(Path.Combine(temporary, "mfi-uninstall-linked00"), files.Path("Elsewhere"));

        // A program that is running can't be deleted; a file open without leave to delete it stands in for one.
        using (new FileStream(running, FileMode.Open, FileAccess.Read, FileShare.Read))
            Uninstaller.ClearCopies(Folders(temporary));

        Assert.False(Directory.Exists(Path.GetDirectoryName(old)));
        Assert.True(File.Exists(running));
        Assert.True(File.Exists(more));
        Assert.True(File.Exists(other));
        Assert.Equal("kept", File.ReadAllText(elsewhere));

        // No temporary folder at all is nothing to clear.
        Uninstaller.ClearCopies(Folders(files.Path("Not there")));

        Directory.Delete(Path.Combine(temporary, "mfi-uninstall-linked00"));
    }

    // The command line

    [Theory]
    [InlineData("/SILENT", true, false, false)]
    [InlineData("/verysilent", true, true, false)]
    [InlineData("/SILENT /SUPPRESSMSGBOXES", true, false, true)]
    [InlineData("/VERYSILENT /SuppressMsgBoxes /NORESTART /LOG=\"C:\\Logs\\u.log\" /NOSTYLE", true, true, true)]
    [InlineData("/SUPPRESSMSGBOXES", false, false, false)]
    [InlineData("/NORESTART /LOG", false, false, false)]
    [InlineData("", false, false, false)]
    public void TheUninstallersSwitches_AreRead(string line, bool silent, bool verySilent, bool suppress)
    {
        var read = SetupCommandLine.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.Equal((silent, verySilent, suppress), (read.Silent, read.VerySilent, read.SuppressMessageBoxes));
        Assert.Null(read.CopyOf);
    }

    [Fact]
    public void ACopy_IsToldWhichUninstallerItIsACopyOf()
    {
        var read = SetupCommandLine.Parse(["/SILENT", @"/COPYOF=C:\Sample Notes\unins000.exe", "/STARTEDBY=4242"]);

        Assert.Equal(@"C:\Sample Notes\unins000.exe", read.CopyOf);
        Assert.Equal("4242", read.Parameters[SetupCommandLine.StartedBySwitch]);
        Assert.True(read.Silent);
        Assert.Null(SetupCommandLine.Parse(["/COPYOF="]).CopyOf);
    }

    /// <summary>Writes a small file, with the folders it needs, and gives its path.</summary>
    private static string Write(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "made after the installation");
        return path;
    }

    /// <summary>Makes a junction, which needs no permission to make: .NET makes only the kind of link that does.</summary>
    private static void Junction(string link, string target)
    {
        using var made = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
        })!;
        made.WaitForExit();
        Assert.True(Directory.Exists(link), "The link was not made.");
    }
}
