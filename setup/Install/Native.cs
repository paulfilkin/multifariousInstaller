using System.Runtime.InteropServices;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// The Windows functions an installation calls (TDD 5.2): the folders .NET has no name for, a file's version, COM for
/// shortcuts, and the notice that file associations changed.  Declared with LibraryImport, which writes the
/// marshalling at build time.  A function that reports success as a BOOL returns an int here: zero is failure.
/// </summary>
internal static unsafe partial class Native
{
    /// <summary>Give the folder's path whether or not the folder exists yet.</summary>
    public const uint KnownFolderDontVerify = 0x4000;

    /// <summary>One person's Program Files, their Common Files, and their Saved Games.</summary>
    public static readonly Guid UserProgramFiles = new("5CD7AEE2-2219-4A67-B85D-6C9CE15660CB");
    public static readonly Guid UserProgramFilesCommon = new("BCBD3057-CA5C-4622-B42D-BC56DB0AE516");
    public static readonly Guid SavedGames = new("4C5C32FF-BB9D-43B0-B5B4-2D72E54EAAA4");

    /// <summary>A file association changed: Windows reads them again.</summary>
    public const int ShcneAssocChanged = 0x08000000;

    /// <summary>COM on this thread, in an apartment of its own.</summary>
    public const uint CoinitApartmentThreaded = 0x2;

    /// <summary>COM is already on this thread in the other kind of apartment, which does as well.</summary>
    public const int RpcEChangedMode = unchecked((int)0x80010106);

    /// <summary>An object made inside this program.</summary>
    public const uint ClsctxInprocServer = 0x1;

    [LibraryImport("shell32.dll")]
    public static partial int SHGetKnownFolderPath(in Guid folder, uint flags, nint token, out nint path);

    [LibraryImport("shell32.dll")]
    public static partial void SHChangeNotify(int eventId, uint flags, nint first, nint second);

    [LibraryImport("version.dll", EntryPoint = "GetFileVersionInfoSizeW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint GetFileVersionInfoSize(string fileName, out uint handle);

    [LibraryImport("version.dll", EntryPoint = "GetFileVersionInfoW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GetFileVersionInfo(string fileName, uint handle, uint length, byte* data);

    [LibraryImport("version.dll", EntryPoint = "VerQueryValueW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int VerQueryValue(byte* block, string subBlock, out nint buffer, out uint length);

    [LibraryImport("ole32.dll")]
    public static partial int CoInitializeEx(nint reserved, uint model);

    [LibraryImport("ole32.dll")]
    public static partial void CoUninitialize();

    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    // The Restart Manager (TDD 6.3): the programs using files, closed and started again.

    /// <summary>The letters in a Restart Manager session's key.</summary>
    public const int RmSessionKeyLength = 32;

    /// <summary>Close a program that doesn't close when asked.</summary>
    public const uint RmForceShutdown = 0x1;

    /// <summary>What the Restart Manager answers when there are more programs than the list has room for.</summary>
    public const int ErrorMoreData = 234;

    /// <summary>A program the Restart Manager found, as Windows lays it out.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct RmProcessInfo
    {
        public uint ProcessId;
        public uint StartedLow;
        public uint StartedHigh;
        public fixed char AppName[256];
        public fixed char ServiceShortName[64];
        public uint ApplicationType;
        public uint AppStatus;
        public uint SessionId;
        public int Restartable;
    }

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmStartSession(out uint session, uint flags, char* key);

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmRegisterResources(uint session, uint files, nint* fileNames, uint applications, nint processes,
        uint services, nint serviceNames);

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmGetList(uint session, out uint needed, ref uint count, RmProcessInfo* programs, out uint rebootReasons);

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmShutdown(uint session, uint flags, nint status);

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmRestart(uint session, uint flags, nint status);

    [LibraryImport("rstrtmgr.dll")]
    public static partial int RmEndSession(uint session);

    /// <summary>The text Windows has for one of its error codes, in Windows' language.</summary>
    public static string ErrorText(int code) => Marshal.GetPInvokeErrorMessage(code).Trim();

    /// <summary>
    /// What went wrong, in Windows' own words where the error is one of Windows': the setup engine is built without
    /// .NET's texts, so an exception's own message can be a name and not a sentence.
    /// </summary>
    public static string ErrorText(Exception error)
    {
        // An error of Windows' own is 0x8007 and then Windows' code for it.
        var result = (uint)error.HResult;
        return (result & 0xFFFF0000) == 0x80070000 ? ErrorText((int)(result & 0xFFFF)) : error.Message;
    }
}
