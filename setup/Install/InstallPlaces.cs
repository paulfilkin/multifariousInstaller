using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// Where an installation puts things (TDD 5.2): the folder behind each constant and the registry behind each root.
/// Setup gives Windows' own (<see cref="WindowsPlaces"/>).  The tests give folders and a registry key of theirs, so an
/// installation can be run and looked at without touching a real one.
/// </summary>
[SupportedOSPlatform("windows")]
public interface IInstallPlaces
{
    /// <summary>True for an installation for everyone who uses the computer, which the <c>auto</c> constants and
    /// the uninstall entry follow (TDD 5.4); false for one person's.</summary>
    bool AllUsers { get; }

    /// <summary>The folder for a constant that names one, its name in lower case: <c>sys</c>, <c>userdesktop</c>,
    /// <c>commonpf</c> and the rest (TDD 4.4).  Not asked for <c>app</c>, <c>group</c>, <c>uninstallexe</c> or the
    /// <c>auto</c> constants, which setup works out from these.  Null when there is no such folder.</summary>
    string? Folder(string name);

    /// <summary>The registry key that stands for <c>HKCU</c> or <c>HKLM</c>.  It stays this object's: the caller
    /// doesn't close it.</summary>
    RegistryKey Root(RegistryRoot root);

    /// <summary>Tells Windows that file associations changed (<c>ChangesAssociations</c>).</summary>
    void AssociationsChanged();
}

/// <summary>
/// Windows' own folders and registry, as a 64-bit program sees them: an installer made here installs in 64-bit mode
/// only (TDD 4.3).
/// </summary>
/// <param name="allUsers">True to install for everyone who uses the computer.</param>
/// <param name="setupProgram">The setup exe's full path, for <c>{src}</c>.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsPlaces(bool allUsers, string setupProgram) : IInstallPlaces, IDisposable
{
    private RegistryKey? currentUser;
    private RegistryKey? localMachine;
    private string? temporary;

    public bool AllUsers { get; } = allUsers;

    public string? Folder(string name) => name switch
    {
        "src" => Path.GetDirectoryName(Path.GetFullPath(setupProgram)),
        "tmp" => Temporary(),

        "win" => Special(Environment.SpecialFolder.Windows),
        "sys" or "sysnative" => Environment.SystemDirectory,
        "syswow64" => Path.Combine(Special(Environment.SpecialFolder.Windows), "SysWOW64"),
        "sd" => Environment.GetEnvironmentVariable("SystemDrive") ?? Path.GetPathRoot(Environment.SystemDirectory)?.TrimEnd('\\'),
        "commonpf" or "commonpf64" => Special(Environment.SpecialFolder.ProgramFiles),
        "commonpf32" => Special(Environment.SpecialFolder.ProgramFilesX86),
        "commoncf" or "commoncf64" => Special(Environment.SpecialFolder.CommonProgramFiles),
        "commoncf32" => Special(Environment.SpecialFolder.CommonProgramFilesX86),
        "commonfonts" => Special(Environment.SpecialFolder.Fonts),

        "localappdata" => Special(Environment.SpecialFolder.LocalApplicationData),
        "userappdata" => Special(Environment.SpecialFolder.ApplicationData),
        "commonappdata" => Special(Environment.SpecialFolder.CommonApplicationData),
        "userpf" => Known(Native.UserProgramFiles) ?? Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "Programs"),
        "usercf" => Known(Native.UserProgramFilesCommon) ?? Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "Programs", "Common"),
        "userfonts" => Path.Combine(Special(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts"),
        "userfavorites" => Special(Environment.SpecialFolder.Favorites),
        "usersavedgames" => Known(Native.SavedGames),
        "usersendto" => Special(Environment.SpecialFolder.SendTo),

        "userdesktop" => Special(Environment.SpecialFolder.DesktopDirectory),
        "commondesktop" => Special(Environment.SpecialFolder.CommonDesktopDirectory),
        "userdocs" => Special(Environment.SpecialFolder.MyDocuments),
        "commondocs" => Special(Environment.SpecialFolder.CommonDocuments),
        "userprograms" => Special(Environment.SpecialFolder.Programs),
        "commonprograms" => Special(Environment.SpecialFolder.CommonPrograms),
        "userstartmenu" => Special(Environment.SpecialFolder.StartMenu),
        "commonstartmenu" => Special(Environment.SpecialFolder.CommonStartMenu),
        "userstartup" => Special(Environment.SpecialFolder.Startup),
        "commonstartup" => Special(Environment.SpecialFolder.CommonStartup),
        "usertemplates" => Special(Environment.SpecialFolder.Templates),
        "commontemplates" => Special(Environment.SpecialFolder.CommonTemplates),

        _ => null,
    };

    public RegistryKey Root(RegistryRoot root) => root == RegistryRoot.Hklm
        ? localMachine ??= RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
        : currentUser ??= RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);

    public void AssociationsChanged() => Native.SHChangeNotify(Native.ShcneAssocChanged, 0, 0, 0);

    /// <summary>Closes the registry, and removes setup's own temporary folder with what is in it.</summary>
    public void Dispose()
    {
        currentUser?.Dispose();
        localMachine?.Dispose();
        if (temporary is null) return;

        try
        {
            Undo.DeleteTree(temporary);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Left for Windows to clear with the rest of the temporary folder.
        }
    }

    /// <summary>The folder's path, whether or not the folder is there yet.</summary>
    private static string Special(Environment.SpecialFolder folder) =>
        Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);

    private static string? Known(in Guid folder)
    {
        if (Native.SHGetKnownFolderPath(folder, Native.KnownFolderDontVerify, 0, out var path) != 0) return null;
        try
        {
            return Marshal.PtrToStringUni(path);
        }
        finally
        {
            Marshal.FreeCoTaskMem(path);
        }
    }

    /// <summary>Setup's own folder in the temporary folder, made when a script first asks for <c>{tmp}</c>.</summary>
    private string Temporary()
    {
        if (temporary is not null) return temporary;

        var path = Path.Combine(Path.GetTempPath(), "mfi-" + Guid.NewGuid().ToString("N")[..8] + ".tmp");
        Directory.CreateDirectory(path);
        return temporary = path;
    }
}
