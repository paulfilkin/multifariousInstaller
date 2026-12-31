using System.Runtime.InteropServices;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// Windows' own folder picker: its file dialog set to pick folders, where a path can be typed or pasted.  The dialog
/// is a COM object, and its methods are called here by their place in Windows' own order, so nothing is worked out
/// while setup runs.
/// </summary>
internal static unsafe class FolderPicker
{
    private static readonly Guid FileOpenDialog = new("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7");
    private static readonly Guid FileDialogInterface = new("42F85136-DB7E-439C-85F1-E4075D135FC8");
    private static readonly Guid ShellItemInterface = new("43826D1E-E718-42EE-BC55-A1E261C37BFE");

    // Where each method is in its interface, counting the three every COM object starts with.
    private const int Release = 2, Show = 3, SetOptions = 9, GetOptions = 10, SetFolder = 12, SetTitle = 17, GetResult = 20;
    private const int GetDisplayName = 5;

    /// <summary>Asks for a folder.  Null when the person cancelled, or Windows could not show the dialog.</summary>
    /// <param name="start">The folder the dialog opens in, when it is there.</param>
    public static string? Pick(nint owner, string title, string? start)
    {
        // COM has to be started on the thread that uses it; where it is already, this changes nothing.
        Win32.CoInitializeEx(0, Win32.CoinitApartmentThreaded);

        if (Win32.CoCreateInstance(FileOpenDialog, 0, Win32.ClsctxInprocServer, FileDialogInterface, out var dialog) < 0) return null;
        try
        {
            uint options;
            if (Call(dialog, GetOptions, (nint)(&options)) < 0) return null;
            Call(dialog, SetOptions, (nint)(options | Win32.FosPickFolders | Win32.FosForceFileSystem | Win32.FosPathMustExist));

            fixed (char* text = title) Call(dialog, SetTitle, (nint)text);

            if (start is not null && Directory.Exists(start) &&
                Win32.SHCreateItemFromParsingName(start, 0, ShellItemInterface, out var folder) >= 0)
            {
                Call(dialog, SetFolder, folder);
                Call(folder, Release);
            }

            // A cancel comes back as an error too.
            if (Call(dialog, Show, owner) < 0) return null;

            nint chosen;
            if (Call(dialog, GetResult, (nint)(&chosen)) < 0) return null;
            try
            {
                nint name;
                var named = ((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)(*(void***)chosen)[GetDisplayName])(chosen, Win32.SigdnFileSystemPath, &name);
                if (named < 0) return null;

                var path = Marshal.PtrToStringUni(name);
                Win32.CoTaskMemFree(name);
                return path;
            }
            finally
            {
                Call(chosen, Release);
            }
        }
        finally
        {
            Call(dialog, Release);
        }
    }

    /// <summary>Calls a method that takes nothing.</summary>
    private static int Call(nint item, int method) =>
        ((delegate* unmanaged[Stdcall]<nint, int>)(*(void***)item)[method])(item);

    /// <summary>Calls a method that takes one value the size of a pointer.</summary>
    private static int Call(nint item, int method, nint value) =>
        ((delegate* unmanaged[Stdcall]<nint, nint, int>)(*(void***)item)[method])(item, value);
}
