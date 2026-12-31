using System.Runtime.Versioning;
using System.Security.Cryptography;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;

// The library installs on Windows only, and so do its tests.
[assembly: SupportedOSPlatform("windows")]

namespace MultifariousInstaller.Tests;

/// <summary>
/// Where a test's installation goes: every constant's folder is a folder of its own under the test's folder in the
/// temporary folder, and the registry is a key of the tests' own under <c>HKCU</c>, removed when the test ends.  So
/// the code that writes files, shortcuts and the registry is the real one, and nothing of the computer's is touched.
/// </summary>
internal sealed class TestPlaces : IInstallPlaces, IDisposable
{
    private const string TestsKey = @"Software\multifariousInstaller.Tests";

    private readonly string folder;
    private readonly string id = Guid.NewGuid().ToString("N");
    private readonly RegistryKey currentUser;
    private readonly RegistryKey localMachine;

    public TestPlaces(string folder, bool allUsers = false)
    {
        this.folder = Path.Combine(folder, "Places");
        AllUsers = allUsers;
        currentUser = Registry.CurrentUser.CreateSubKey($@"{TestsKey}\{id}\HKCU", writable: true);
        localMachine = Registry.CurrentUser.CreateSubKey($@"{TestsKey}\{id}\HKLM", writable: true);
    }

    public bool AllUsers { get; }

    /// <summary>How many times Windows would have been told that file associations changed.</summary>
    public int AssociationNotices { get; private set; }

    public string? Folder(string name) => Path.Combine(folder, name);

    /// <summary>The folder that stands for a constant's.</summary>
    public string Place(string name) => Path.Combine(folder, name);

    public RegistryKey Root(RegistryRoot root) => root == RegistryRoot.Hklm ? localMachine : currentUser;

    public void AssociationsChanged() => AssociationNotices++;

    /// <summary>Every key and value under the two roots, one a line, in an order that doesn't change.</summary>
    public List<string> RegistryLines()
    {
        var lines = new List<string>();
        Lines(currentUser, "HKCU", lines);
        Lines(localMachine, "HKLM", lines);
        return lines;
    }

    private static void Lines(RegistryKey key, string path, List<string> lines)
    {
        lines.Add(path + @"\");
        foreach (var name in key.GetValueNames().Order(StringComparer.OrdinalIgnoreCase))
            lines.Add($"{path} [{name}] {key.GetValueKind(name)} {key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames)}");

        foreach (var name in key.GetSubKeyNames().Order(StringComparer.OrdinalIgnoreCase))
        {
            using var inner = key.OpenSubKey(name)!;
            Lines(inner, path + @"\" + name, lines);
        }
    }

    public void Dispose()
    {
        currentUser.Dispose();
        localMachine.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree($@"{TestsKey}\{id}", throwOnMissingSubKey: false);

        // The key every test's key is under goes when the last test's has gone.
        try
        {
            Registry.CurrentUser.DeleteSubKey(TestsKey, throwOnMissingSubKey: false);
        }
        catch (InvalidOperationException)
        {
            // Another test's key is still in it.
        }
    }
}

/// <summary>What a record needs that a test about something else doesn't care for.</summary>
internal static class TestRecord
{
    /// <summary>A language as a record keeps one, written for the tests: a font, and two of the uninstaller's
    /// texts.</summary>
    public static Language Language(bool rightToLeft = false) => new()
    {
        Name = "en",
        Options = new LanguageOptions("English", 0x0409, 0, rightToLeft,
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["DialogFontName"] = "Tahoma", ["DialogFontSize"] = "8" }),
        Messages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["ConfirmUninstall"] = "Remove %1?",
            ["UninstalledAll"] = "%1 was removed.",
        },
        CustomMessages = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
    };
}

/// <summary>Takes what an installation tells and asks, and answers as the test has it answer.</summary>
internal sealed class TestEvents : IInstallEvents
{
    public List<string> Statuses { get; } = [];

    public List<string> Written { get; } = [];

    public List<InstallProgress> Reports { get; } = [];

    public List<FileProblem> Problems { get; } = [];

    public List<string> Notices { get; } = [];

    /// <summary>The answer to a file that can't be written.  Left alone, the installation is cancelled.</summary>
    public Func<FileProblem, FileAnswer> Answer { get; set; } = _ => FileAnswer.Cancel;

    public Action<string>? OnStatus { get; set; }

    public Action<string>? OnWriting { get; set; }

    public void Status(string text)
    {
        Statuses.Add(text);
        OnStatus?.Invoke(text);
    }

    public void Writing(string path)
    {
        Written.Add(path);
        OnWriting?.Invoke(path);
    }

    public void Progress(InstallProgress progress) => Reports.Add(progress);

    public FileAnswer Ask(FileProblem problem)
    {
        Problems.Add(problem);
        return Answer(problem);
    }

    public void Notice(string message) => Notices.Add(message);
}

/// <summary>
/// An installer compiled for a test, with places of the test's own to install it in.  The sample is
/// <c>Scripts\Install.iss</c> with its files.
/// </summary>
internal sealed class TestInstallation : IDisposable
{
    private TestInstallation(TestInstaller files, string script, bool allUsers)
    {
        Files = files;
        Places = new TestPlaces(files.Folder, allUsers);
        SetupProgram = files.Compiled(script);
        Assert.Equal(PackageState.Good, InstallerPackage.Open(SetupProgram, out var package));
        Package = package!;
    }

    /// <summary>The test's folder, with the script and its files.</summary>
    public TestInstaller Files { get; }

    public TestPlaces Places { get; }

    public InstallerPackage Package { get; }

    /// <summary>The installer, which the uninstaller is made from.</summary>
    public string SetupProgram { get; }

    public TestEvents Events { get; } = new();

    /// <summary>The <c>[Run]</c> programs the installation asked to have started, in order.  None is started.</summary>
    public List<ProgramToRun> Started { get; } = [];

    /// <summary>Whether a program asked for "starts".  Called as each is asked for.</summary>
    public Func<ProgramToRun, bool> Starts { get; set; } = _ => true;

    /// <summary>The sample script and its files, with a folder that has nothing in it added.</summary>
    public static TestInstallation Sample(bool allUsers = false)
    {
        var files = TestInstaller.Empty();
        files.CopySample("Install");
        Directory.CreateDirectory(files.Path(@"Install\Program\Data"));
        return new TestInstallation(files, files.Path("Install.iss"), allUsers);
    }

    /// <summary>Another of the sample scripts, by its name without <c>.iss</c>, with its files.</summary>
    public static TestInstallation Sample(string name)
    {
        var files = TestInstaller.Empty();
        files.CopySample(name);
        return new TestInstallation(files, files.Path(name + ".iss"), allUsers: false);
    }

    /// <summary>A script a test writes, with the text files it installs.</summary>
    public static TestInstallation Of(string script, params (string Name, string Text)[] sources) => Of(script, null, sources);

    /// <param name="prepare">Adds what text can't be, before the script is compiled.</param>
    public static TestInstallation Of(string script, Action<TestInstaller>? prepare, params (string Name, string Text)[] sources)
    {
        var files = TestInstaller.Empty();
        foreach (var (name, text) in sources) files.Write(name, text);
        prepare?.Invoke(files);
        return new TestInstallation(files, files.Write("Sample.iss", script), allUsers: false);
    }

    /// <summary>The first lines of a script a test writes.</summary>
    public const string Setup = """
        [Setup]
        AppId=SampleNotesForTests
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName={autopf}\Sample Notes
        DefaultGroupName=Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        PrivilegesRequired=lowest

        """;

    /// <summary>One of the installer's languages by its name, or its first.</summary>
    public Language Language(string? name = null) =>
        name is null ? Package.Languages[0] : Package.Languages.Single(language => language.Name == name);

    /// <summary>The folder the script installs into when nobody chooses another.</summary>
    public string AppFolder => Path.Combine(Places.Place(Places.AllUsers ? "commonpf" : "userpf"), "Sample Notes");

    /// <summary>A path in the installation folder.</summary>
    public string App(string relative) => Path.Combine(AppFolder, relative);

    /// <summary>A path in the Start menu folder.</summary>
    public string Group(string relative) => Path.Combine(Places.Place(Places.AllUsers ? "commonprograms" : "userprograms"), "Sample Notes", relative);

    /// <summary>A file of the sample as the script has it, before it is installed.</summary>
    public string Source(string relative) => Files.Path(Path.Combine("Install", relative));

    /// <summary>An installation with the script's own folders, the tasks named ticked, no waiting between tries
    /// at a file, and no program really started.</summary>
    public InstallRequest Request(params string[] tasks) => new(Package, Places, Language(), SetupProgram)
    {
        AppFolder = AppFolder,
        GroupName = "Sample Notes",
        Tasks = tasks,
        RetryDelay = TimeSpan.Zero,
        Start = program =>
        {
            Started.Add(program);
            return Starts(program) ? new ProgramStart(true, program.NoWait ? null : 0) : new ProgramStart(false);
        },
    };

    public InstallResult Install(params string[] tasks) => Install(Request(tasks));

    public InstallResult Install(InstallRequest request) => Installer.Run(request, Events, TestContext.Current.CancellationToken);

    /// <summary>An installation that must succeed.</summary>
    public InstallResult Installed(params string[] tasks)
    {
        var result = Install(tasks);
        Assert.True(result.Outcome == InstallOutcome.Installed, $"{result.Outcome} {result.Refusal} {result.Error}");
        return result;
    }

    /// <summary>
    /// Makes the installation folder and the uninstall entry look like those of an installation Inno Setup made:
    /// its uninstaller, its record and its texts, each a file standing in for the real one, a file this installer
    /// installs too, a file only the older version had, and the entry's values a later installer reads.
    /// </summary>
    public void LooksLikeInnoSetups()
    {
        Directory.CreateDirectory(AppFolder);
        File.WriteAllText(App("unins000.exe"), "Inno Setup's uninstaller stands here.");
        File.WriteAllText(App("unins000.dat"), "Inno Setup's record stands here.");
        File.WriteAllText(App("unins000.msg"), "Inno Setup's uninstaller's texts stand here.");
        File.WriteAllText(App("Notes.txt"), "An older version's notes.");
        File.WriteAllText(App("Legacy.txt"), "From the older version.");

        // The folders it made, which this installer finds there and so doesn't make: one inside the installation
        // folder, and the Start menu folder.
        Directory.CreateDirectory(App(@"Program\Help"));
        File.WriteAllText(App(@"Program\Help\Index.txt"), "An older version's help.");
        Directory.CreateDirectory(Group(""));
        File.WriteAllText(Group("Sample Notes.lnk"), "An older version's shortcut stands here.");

        var appId = UninstallEntry.AppId(Package.Script, new SetupConstants(Places, Language()));
        using var key = Places.Root(RegistryRoot.Hkcu).CreateSubKey(UninstallEntry.KeyPath(appId));
        key.SetValue("Inno Setup: App Path", AppFolder);
        key.SetValue("Inno Setup: Icon Group", "Sample Notes");
        key.SetValue("Inno Setup: Selected Tasks", "startup");
        key.SetValue("Inno Setup: Deselected Tasks", "desktopicon");
        key.SetValue("Inno Setup: Language", "nl");
        key.SetValue("DisplayName", "Sample Notes version 1.0");
        key.SetValue("UninstallString", "\"" + App("unins000.exe") + "\"");
    }

    /// <summary>Removes the installation from its record, as the uninstaller does: everything the record lists,
    /// then the uninstaller's own files and the folders.</summary>
    /// <returns>What could not be removed.</returns>
    public List<string> Uninstall(Action<InstallProgress>? progress = null)
    {
        var record = UninstallRecord.Read(App(Installer.RecordName));
        Assert.True(record is not null, "The installation has no record.");

        var removed = Uninstaller.Run(record!, Places, progress);
        var last = Uninstaller.Finish(record!);
        return [.. removed.LeftBehind, .. last.LeftBehind];
    }

    /// <summary>Every file and folder under the test's places, relative to them, in an order that doesn't change.</summary>
    public List<string> Paths()
    {
        var places = Path.Combine(Files.Folder, "Places");
        return !Directory.Exists(places)
            ? []
            : [.. Directory.EnumerateFileSystemEntries(places, "*", SearchOption.AllDirectories)
                .Select(path => Path.GetRelativePath(places, path)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The key under one of the roots, which must be there.</summary>
    public RegistryKey Key(string subkey, RegistryRoot root = RegistryRoot.Hkcu)
    {
        var key = Places.Root(root).OpenSubKey(subkey);
        Assert.True(key is not null, $"There is no key {subkey}.");
        return key!;
    }

    public bool HasKey(string subkey, RegistryRoot root = RegistryRoot.Hkcu)
    {
        using var key = Places.Root(root).OpenSubKey(subkey);
        return key is not null;
    }

    /// <summary>
    /// Everything an installation can change, one thing a line: each folder and file under the places, a file with
    /// its length, date and SHA-256, and each registry key and value.  Two of these are equal when nothing changed.
    /// </summary>
    public List<string> Everything()
    {
        var lines = new List<string>();
        var places = Path.Combine(Files.Folder, "Places");
        if (Directory.Exists(places))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(places, "*", SearchOption.AllDirectories).Order(StringComparer.OrdinalIgnoreCase))
            {
                var relative = Path.GetRelativePath(places, path);
                if (Directory.Exists(path))
                {
                    lines.Add($"{relative}\\");
                    continue;
                }

                var file = new FileInfo(path);
                lines.Add($"{relative} {file.Length} {file.LastWriteTimeUtc:O} {file.Attributes} {Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))}");
            }
        }

        lines.AddRange(Places.RegistryLines());
        return lines;
    }

    public void Dispose()
    {
        Package.Dispose();
        Places.Dispose();
        Files.Dispose();
    }
}
