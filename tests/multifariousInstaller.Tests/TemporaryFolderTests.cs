using System.Security.AccessControl;
using System.Security.Principal;
using MultifariousInstaller.Setup.Install;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The folders setup and the uninstaller make for a while (TDD 5.4).  A folder's permissions can be looked at by
/// anybody.  That administrators own it, and the whole of a copy made and cleared in Windows' own temporary folder,
/// take administrator rights, which the tests on GitHub have; without them those tests are skipped.
/// </summary>
public class TemporaryFolderTests
{
    private const string NoRights = "The tests are not running with administrator rights.";

    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Users = new(WellKnownSidType.BuiltinUsersSid, null);

    [Fact]
    public void TheFolders_AreWhereTheProgramsRightsPutThem()
    {
        var folders = TemporaryFolders.ForThisProgram;

        Assert.Equal(Environment.IsPrivilegedProcess, folders.Restricted);
        Assert.Equal(Environment.IsPrivilegedProcess
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp")
            : Path.GetTempPath(), folders.Parent);
    }

    [Fact]
    public void ARestrictedFolder_CanBeWrittenTo_ByAdministratorsAndTheSystemAlone()
    {
        using var files = TestInstaller.Empty();
        var folder = files.Path("Restricted");
        TemporaryFolders.Create(folder, TemporaryFolders.Permissions);
        try
        {
            Restricted(new DirectoryInfo(folder).GetAccessControl());

            // A folder that is there already is never taken, whoever made it.
            var error = Assert.Throws<IOException>(() => TemporaryFolders.Create(folder, TemporaryFolders.Permissions));
            Assert.Equal(unchecked((int)0x800700B7), error.HResult);

            if (Environment.IsPrivilegedProcess) return;

            // This program has no such rights, so it can put nothing in it.
            Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(Path.Combine(folder, "version.dll"), "planted"));
        }
        finally
        {
            Release(folder);
        }
    }

    [Fact]
    public void WithoutTheRights_AFolderIsAnOrdinaryOne()
    {
        using var files = TestInstaller.Empty();
        var folders = new TemporaryFolders(files.Folder, restricted: false);

        var first = folders.Make("mfi-", ".tmp");
        var second = folders.Make("mfi-", ".tmp");

        Assert.NotEqual(first, second);
        Assert.Equal(files.Folder, Path.GetDirectoryName(first));
        Assert.Matches(@"^mfi-[0-9a-f]{8}\.tmp$", Path.GetFileName(first));
        Assert.False(new DirectoryInfo(first).GetAccessControl().AreAccessRulesProtected);
        Assert.True(folders.Made(first));
    }

    [Fact]
    public void AFolderOnesOwnAccountOwns_IsNotOneMadeWithTheRights()
    {
        using var files = TestInstaller.Empty();
        var folder = files.Path("mfi-uninstall-00000000");
        var uninstaller = files.Write(@"mfi-uninstall-00000000\unins000.exe", "somebody else's");

        // With administrator rights a new folder is the administrators', so it is given to the account.
        var security = new DirectoryInfo(folder).GetAccessControl();
        security.SetOwner(WindowsIdentity.GetCurrent().User!);
        new DirectoryInfo(folder).SetAccessControl(security);

        var folders = new TemporaryFolders(files.Folder, restricted: true);
        Assert.False(folders.Made(folder));
        Assert.False(folders.Made(files.Path("Not there")));

        Uninstaller.ClearCopies(folders);
        Assert.True(File.Exists(uninstaller));
    }

    [Fact]
    public void WithTheRights_TheCopyIsTheAdministrators_AndIsCleared()
    {
        Assert.SkipUnless(Environment.IsPrivilegedProcess, NoRights);

        using var files = TestInstaller.Empty();
        var uninstaller = files.WriteBytes(@"App\unins000.exe", [1, 2, 3, 4]);

        var copy = Uninstaller.Copy(uninstaller, TemporaryFolders.ForThisProgram);
        var folder = new DirectoryInfo(Path.GetDirectoryName(copy)!);
        try
        {
            Assert.Equal<byte>([1, 2, 3, 4], File.ReadAllBytes(copy));
            var security = folder.GetAccessControl();
            Restricted(security);
            Assert.Equal(Administrators, security.GetOwner(typeof(SecurityIdentifier)));
            Assert.True(TemporaryFolders.ForThisProgram.Made(folder.FullName));

            // The copy takes the folder's permissions, and none from the uninstaller it is a copy of.
            Assert.Equal([Administrators, LocalSystem], Writers(new FileInfo(copy).GetAccessControl()));
        }
        finally
        {
            Uninstaller.ClearCopies(TemporaryFolders.ForThisProgram);
        }

        Assert.False(Directory.Exists(folder.FullName));
    }

    [Fact]
    public void WithTheRights_SetupsOwnTemporaryFolder_IsRestrictedToo()
    {
        Assert.SkipUnless(Environment.IsPrivilegedProcess, NoRights);

        string temporary;
        using (var places = new WindowsPlaces(allUsers: true, Path.Combine(Path.GetTempPath(), "Setup.exe")))
        {
            temporary = places.Folder("tmp")!;
            Restricted(new DirectoryInfo(temporary).GetAccessControl());
            File.WriteAllText(Path.Combine(temporary, "Left.txt"), "left by a script");
        }

        Assert.False(Directory.Exists(temporary));
    }

    /// <summary>Administrators and the system have full control, other users read and run, nobody else has anything,
    /// and nothing comes from the folder it is in.</summary>
    private static void Restricted(DirectorySecurity security)
    {
        Assert.True(security.AreAccessRulesProtected);
        var rules = security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().ToList();
        Assert.Equal(3, rules.Count);
        Assert.All(rules, rule =>
        {
            Assert.Equal(AccessControlType.Allow, rule.AccessControlType);
            Assert.Equal(InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, rule.InheritanceFlags);
            Assert.Equal(PropagationFlags.None, rule.PropagationFlags);
        });
        Assert.Equal(FileSystemRights.FullControl, Assert.Single(rules, rule => rule.IdentityReference.Equals(Administrators)).FileSystemRights);
        Assert.Equal(FileSystemRights.FullControl, Assert.Single(rules, rule => rule.IdentityReference.Equals(LocalSystem)).FileSystemRights);
        Assert.Equal(FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize, Assert.Single(rules, rule => rule.IdentityReference.Equals(Users)).FileSystemRights);
    }

    /// <summary>Who can write to a file.</summary>
    private static List<IdentityReference> Writers(FileSecurity security) =>
        [.. security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Where(rule => (rule.FileSystemRights & (FileSystemRights.WriteData | FileSystemRights.Delete | FileSystemRights.ChangePermissions)) != 0)
            .Select(rule => rule.IdentityReference).OrderBy(who => who.Value.Length).ThenBy(who => who.Value).Reverse()];

    /// <summary>Gives a folder the permissions of the one it is in again, so the test can delete it: its owner can,
    /// whatever it allows.</summary>
    private static void Release(string folder)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
        new DirectoryInfo(folder).SetAccessControl(security);
    }
}
