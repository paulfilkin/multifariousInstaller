using System.Runtime.InteropServices;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>
/// The Windows functions the compiler calls, to set a program's icon and version details (TDD 7.1).  Declared with
/// LibraryImport, which writes the marshalling at build time.  A function that reports success as a BOOL returns an
/// int here: zero is failure.
/// </summary>
internal static unsafe partial class Native
{
    /// <summary>Open a program to read its resources, without running anything in it.</summary>
    public const uint LoadLibraryAsDatafile = 0x2;
    public const uint LoadLibraryAsImageResource = 0x20;

    /// <summary>Resource types: one picture of an icon, an icon's list of pictures, and the version details.</summary>
    public const int RtIcon = 3;
    public const int RtGroupIcon = 14;
    public const int RtVersion = 16;

    /// <summary>What the enumerating functions report when a program has no resource of the type asked for, or no
    /// resources at all.</summary>
    public const int ErrorResourceDataNotFound = 1812;
    public const int ErrorResourceTypeNotFound = 1813;

    [LibraryImport("kernel32.dll", EntryPoint = "LoadLibraryExW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint LoadLibraryEx(string fileName, nint file, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial int FreeLibrary(nint module);

    [LibraryImport("kernel32.dll", EntryPoint = "EnumResourceNamesW", SetLastError = true)]
    public static partial int EnumResourceNames(nint module, nint type,
        delegate* unmanaged[Stdcall]<nint, nint, nint, nint, int> callback, nint parameter);

    [LibraryImport("kernel32.dll", EntryPoint = "EnumResourceLanguagesW", SetLastError = true)]
    public static partial int EnumResourceLanguages(nint module, nint type, nint name,
        delegate* unmanaged[Stdcall]<nint, nint, nint, ushort, nint, int> callback, nint parameter);

    [LibraryImport("kernel32.dll", EntryPoint = "BeginUpdateResourceW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint BeginUpdateResource(string fileName, int deleteExistingResources);

    [LibraryImport("kernel32.dll", EntryPoint = "UpdateResourceW", SetLastError = true)]
    public static partial int UpdateResource(nint update, nint type, nint name, ushort language, byte* data, uint size);

    [LibraryImport("kernel32.dll", EntryPoint = "EndUpdateResourceW", SetLastError = true)]
    public static partial int EndUpdateResource(nint update, int discard);
}
