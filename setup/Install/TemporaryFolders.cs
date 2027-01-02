using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// Where setup and the uninstaller make folders for a while: the uninstaller's copy (TDD 5.3) and <c>{tmp}</c>
/// (TDD 5.2).  What is put in them is run, so a program with administrator rights makes them where nobody without
/// those rights can write to them or put another in their place (TDD 5.4).  The person's own temporary folder won't do
/// for that, whatever permissions a folder in it has: the account has full control of the temporary folder, so a
/// program without the rights can rename any folder in it and make another with the same name (tried 2 January
/// 2027).  Windows' own temporary folder lets people make folders in it, and not touch each other's.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class TemporaryFolders
{
    /// <summary>Who can do what in a folder made with administrator rights: administrators and the system all, and
    /// other users read and run, for a program that runs as the person who started setup.  Nothing is taken from the
    /// folder it is in.</summary>
    internal const string Permissions = "D:P(A;OICI;FA;;;BA)(A;OICI;FA;;;SY)(A;OICI;0x1200a9;;;BU)";

    /// <summary>Administrators own it: an owner can always change the permissions, and the account on its own is
    /// the person's.</summary>
    private const string Owner = "O:BA";

    /// <param name="parent">The folder they are made in.</param>
    /// <param name="restricted">True to give them the permissions above, which takes administrator rights.</param>
    internal TemporaryFolders(string parent, bool restricted)
    {
        Parent = parent;
        Restricted = restricted;
    }

    /// <summary>The ones for the rights this program has: in Windows' own temporary folder with administrator
    /// rights, and in the person's without them.</summary>
    public static TemporaryFolders ForThisProgram { get; } = Environment.IsPrivilegedProcess
        ? new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"), restricted: true)
        : new(Path.GetTempPath(), restricted: false);

    /// <summary>The folder they are made in.</summary>
    public string Parent { get; }

    /// <summary>They can be written to with administrator rights alone.</summary>
    public bool Restricted { get; }

    /// <summary>Makes a folder, its name the two parts given with eight letters and digits of its own between
    /// them.</summary>
    /// <returns>Its full path.</returns>
    /// <exception cref="IOException">It could not be made.</exception>
    /// <exception cref="UnauthorizedAccessException">It could not be made.</exception>
    public string Make(string prefix, string suffix = "")
    {
        var path = Path.Combine(Parent, prefix + Guid.NewGuid().ToString("N")[..8] + suffix);
        if (Restricted) Create(path, Owner + Permissions);
        else Directory.CreateDirectory(path);
        return path;
    }

    /// <summary>Whether a folder in <see cref="Parent"/> is one a program like this one made.  A link is not.  With
    /// administrator rights neither is a folder that administrators or the system don't own: anybody can make one in
    /// Windows' temporary folder, and change it for a link while it is being looked at.</summary>
    public bool Made(string path)
    {
        if (!Restricted) return !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);

        // The one handle answers both, and is the link's own where the path is a link.
        using var folder = Native.CreateFile(path, Native.ReadControl | Native.FileReadAttributes, Native.ShareAll, 0, Native.OpenExisting,
            Native.BackupSemantics | Native.OpenReparsePoint, 0);
        if (folder.IsInvalid || File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint)) return false;

        return OwnedByAdministrators(folder);
    }

    /// <summary>Makes a folder with its permissions from the start, and never takes one that is there already.</summary>
    /// <param name="security">The owner and the permissions, in Windows' own notation for them (SDDL).</param>
    /// <exception cref="IOException">It could not be made, or is there already.</exception>
    internal static unsafe void Create(string path, string security)
    {
        if (Native.ConvertStringSecurityDescriptor(security, Native.SddlRevision, out var descriptor, 0) == 0) throw Failed();
        try
        {
            var attributes = new Native.SecurityAttributes { Length = (uint)sizeof(Native.SecurityAttributes), Descriptor = descriptor };
            if (Native.CreateDirectory(path, &attributes) == 0) throw Failed();
        }
        finally
        {
            Native.LocalFree(descriptor);
        }
    }

    private static bool OwnedByAdministrators(SafeFileHandle folder)
    {
        if (Native.GetSecurityInfo(folder, Native.FileObject, Native.OwnerInformation, out var owner, 0, 0, 0, out var descriptor) != 0) return false;
        try
        {
            return Native.IsWellKnownSid(owner, Native.AdministratorsSid) != 0 || Native.IsWellKnownSid(owner, Native.LocalSystemSid) != 0;
        }
        finally
        {
            Native.LocalFree(descriptor);
        }
    }

    /// <summary>The error Windows has just given, with its own code and words.</summary>
    private static IOException Failed()
    {
        var code = Marshal.GetLastPInvokeError();
        return new IOException(Native.ErrorText(code), unchecked((int)0x80070000) | code);
    }
}
