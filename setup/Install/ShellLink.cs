using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text;

namespace MultifariousInstaller.Setup.Install;

/// <summary>What a shortcut holds.</summary>
/// <param name="Target">The program or file it opens.</param>
/// <param name="IconFile">The file its picture comes from; empty for the target's own.</param>
internal sealed record Shortcut(string Target, string Arguments, string WorkingFolder, string Comment, string IconFile, int IconIndex);

/// <summary>
/// Writes and reads shortcuts (<c>.lnk</c> files) with Windows' own shell link object (TDD 5.2).  The COM interfaces
/// are written out here and their marshalling is made at build time, so nothing is worked out while setup runs.
/// </summary>
internal static unsafe class ShellLink
{
    private static readonly Guid ShellLinkClass = new("00021401-0000-0000-C000-000000000046");
    private static readonly Guid ShellLinkInterface = new("000214F9-0000-0000-C000-000000000046");

    /// <summary>Longer than any path or text a shortcut holds.</summary>
    private const int TextLength = 2048;

    /// <summary>Ask for the target as written, not as Windows would show it.</summary>
    private const uint RawPath = 0x4;

    /// <exception cref="IOException">Windows could not make or save the shortcut.</exception>
    public static void Write(string path, Shortcut shortcut)
    {
        Use(link =>
        {
            Check(link.SetPath(shortcut.Target), path);
            Check(link.SetArguments(shortcut.Arguments), path);
            Check(link.SetWorkingDirectory(shortcut.WorkingFolder), path);
            Check(link.SetDescription(shortcut.Comment), path);
            if (shortcut.IconFile.Length > 0) Check(link.SetIconLocation(shortcut.IconFile, shortcut.IconIndex), path);
            Check(((IPersistFile)link).Save(path, true), path);
        }, path);
    }

    /// <exception cref="IOException">Windows could not read the shortcut.</exception>
    public static Shortcut Read(string path)
    {
        Shortcut? read = null;
        Use(link =>
        {
            Check(((IPersistFile)link).Load(path, 0), path);

            var text = stackalloc char[TextLength];
            Check(link.GetPath(text, TextLength, 0, RawPath), path);
            var target = new string(text);
            Check(link.GetArguments(text, TextLength), path);
            var arguments = new string(text);
            Check(link.GetWorkingDirectory(text, TextLength), path);
            var folder = new string(text);
            Check(link.GetDescription(text, TextLength), path);
            var comment = new string(text);
            Check(link.GetIconLocation(text, TextLength, out var index), path);
            read = new Shortcut(target, arguments, folder, comment, new string(text), index);
        }, path);
        return read!;
    }

    /// <summary>
    /// Writes an internet shortcut (<c>.url</c>), which is what a shortcut to an address is: a small text file.
    /// </summary>
    public static void WriteUrl(string path, string address, string iconFile)
    {
        var text = new StringBuilder("[InternetShortcut]\r\nURL=").Append(address).Append("\r\n");
        if (iconFile.Length > 0) text.Append("IconFile=").Append(iconFile).Append("\r\nIconIndex=0\r\n");
        File.WriteAllText(path, text.ToString(), Encoding.Unicode);
    }

    private static void Use(Action<IShellLinkW> action, string path)
    {
        // COM has to be started on the thread that uses it.  Where it already is, in either kind of apartment, the
        // shell link object works as it is.
        var started = Native.CoInitializeEx(0, Native.CoinitApartmentThreaded);
        if (started < 0 && started != Native.RpcEChangedMode) throw Failed(started, path);

        try
        {
            Check(Native.CoCreateInstance(ShellLinkClass, 0, Native.ClsctxInprocServer, ShellLinkInterface, out var pointer), path);

            var wrappers = new StrategyBasedComWrappers();
            var link = (IShellLinkW)wrappers.GetOrCreateObjectForComInstance(pointer, CreateObjectFlags.None);
            Marshal.Release(pointer);
            try
            {
                action(link);
            }
            finally
            {
                // Let go of the object now, on this thread, and not when the garbage collector gets to it.
                ((ComObject)(object)link).FinalRelease();
            }
        }
        finally
        {
            if (started >= 0) Native.CoUninitialize();
        }
    }

    private static void Check(int result, string path)
    {
        if (result < 0) throw Failed(result, path);
    }

    private static IOException Failed(int result, string path) =>
        new($"{path}: {Native.ErrorText(result)}", result);
}

/// <summary>Windows' shell link: the methods in the order Windows has them.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("000214F9-0000-0000-C000-000000000046")]
internal unsafe partial interface IShellLinkW
{
    [PreserveSig]
    int GetPath(char* file, int length, nint findData, uint flags);

    [PreserveSig]
    int GetIDList(out nint list);

    [PreserveSig]
    int SetIDList(nint list);

    [PreserveSig]
    int GetDescription(char* text, int length);

    [PreserveSig]
    int SetDescription(string text);

    [PreserveSig]
    int GetWorkingDirectory(char* folder, int length);

    [PreserveSig]
    int SetWorkingDirectory(string folder);

    [PreserveSig]
    int GetArguments(char* arguments, int length);

    [PreserveSig]
    int SetArguments(string arguments);

    [PreserveSig]
    int GetHotkey(out ushort hotkey);

    [PreserveSig]
    int SetHotkey(ushort hotkey);

    [PreserveSig]
    int GetShowCmd(out int show);

    [PreserveSig]
    int SetShowCmd(int show);

    [PreserveSig]
    int GetIconLocation(char* file, int length, out int index);

    [PreserveSig]
    int SetIconLocation(string file, int index);

    [PreserveSig]
    int SetRelativePath(string path, uint reserved);

    [PreserveSig]
    int Resolve(nint window, uint flags);

    [PreserveSig]
    int SetPath(string file);
}

/// <summary>What saves a shell link to a file and loads one: the methods in the order Windows has them.</summary>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid("0000010B-0000-0000-C000-000000000046")]
internal partial interface IPersistFile
{
    [PreserveSig]
    int GetClassID(out Guid classId);

    [PreserveSig]
    int IsDirty();

    [PreserveSig]
    int Load(string fileName, uint mode);

    [PreserveSig]
    int Save(string? fileName, [MarshalAs(UnmanagedType.Bool)] bool remember);

    [PreserveSig]
    int SaveCompleted(string? fileName);

    [PreserveSig]
    int GetCurFile(out nint fileName);
}
