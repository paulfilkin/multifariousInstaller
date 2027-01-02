using System.Runtime.InteropServices;

// Every function declared in the engine is looked for in Windows' system folder alone, never in the folder the engine is
// run from (TDD 5.4).  The setup library has the same.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace MultifariousInstaller.Engine;

/// <summary>
/// The Windows functions the engine calls.  Declared with LibraryImport, which writes the marshalling at build time:
/// NativeAOT has none at run time.
/// </summary>
internal static unsafe partial class Win32
{
    public const uint MbOk = 0x0000, MbOkCancel = 0x0001, MbIconError = 0x0010;
    public const uint WsOverlappedWindow = 0x00CF0000, WsChild = 0x40000000, WsTabStop = 0x00010000;
    public const int CwUseDefault = unchecked((int)0x80000000);

    /// <summary>The common control classes to load: the standard ones and the progress bar.</summary>
    public const uint IccStandardClasses = 0x4000, IccProgressClass = 0x0020;

    [StructLayout(LayoutKind.Sequential)]
    public struct WindowClass
    {
        public uint Size;
        public uint Style;
        public delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint> WindowProcedure;
        public int ClassExtra;
        public int WindowExtra;
        public nint Instance;
        public nint Icon;
        public nint Cursor;
        public nint Background;
        public char* MenuName;
        public char* ClassName;
        public nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CommonControls
    {
        public uint Size;
        public uint Classes;
    }

    [LibraryImport("user32.dll", EntryPoint = "MessageBoxW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBox(nint owner, string text, string caption, uint type);

    /// <summary>Look for a library in Windows' system folder alone.</summary>
    public const uint LoadLibrarySearchSystem32 = 0x800;

    /// <summary>Where this program looks from now on for a library asked for by name alone, by Windows' own code too.
    /// 0 is failure.</summary>
    [LibraryImport("kernel32.dll")]
    public static partial int SetDefaultDllDirectories(uint directories);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    public static partial nint GetModuleHandle(nint moduleName);

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitCommonControlsEx(CommonControls* controls);

    [LibraryImport("user32.dll", EntryPoint = "RegisterClassExW")]
    public static partial ushort RegisterClassEx(WindowClass* windowClass);

    [LibraryImport("user32.dll", EntryPoint = "UnregisterClassW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterClass(string className, nint instance);

    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowEx(uint extendedStyle, string className, string windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(nint window);

    [LibraryImport("user32.dll", EntryPoint = "DefWindowProcW")]
    public static partial nint DefWindowProc(nint window, uint message, nint wParam, nint lParam);

    // The wizard (TDD 5.1)

    // Window styles
    public const uint WsVisible = 0x10000000, WsCaption = 0x00C00000, WsSysMenu = 0x00080000, WsMinimizeBox = 0x00020000;
    public const uint WsClipChildren = 0x02000000, WsVScroll = 0x00200000, WsGroup = 0x00020000, WsDisabled = 0x08000000;
    public const uint WsExControlParent = 0x00010000, WsExClientEdge = 0x00000200, WsExLayoutRtl = 0x00400000;
    public const uint WsExDialogModalFrame = 0x00000001;

    // Control styles: static, button, edit, combo box, progress bar
    public const uint SsNoPrefix = 0x0080, SsIcon = 0x0003, SsEtchedHorz = 0x0010, SsPathEllipsis = 0x8000, SsRealSizeControl = 0x0040;
    public const uint BsPushButton = 0x0000, BsDefPushButton = 0x0001, BsAutoCheckBox = 0x0003, BsAutoRadioButton = 0x0009, BsMultiline = 0x2000, BsTop = 0x0400, BsNotify = 0x4000;
    public const uint EsAutoHScroll = 0x0080, EsMultiline = 0x0004, EsReadOnly = 0x0800, EsAutoVScroll = 0x0040;
    public const uint CbsDropDownList = 0x0003, CbsHasStrings = 0x0200;
    public const uint PbsSmooth = 0x01;

    // Messages
    public const uint WmDestroy = 0x0002, WmSetFocus = 0x0007, WmClose = 0x0010, WmEraseBackground = 0x0014, WmActivate = 0x0006;
    public const uint WmSetFont = 0x0030, WmCommand = 0x0111, WmVScroll = 0x0115, WmMouseWheel = 0x020A, WmSetIcon = 0x0080;
    public const uint WmControlColourStatic = 0x0138, WmControlColourButton = 0x0135, WmDpiChanged = 0x02E0, WmSettingChange = 0x001A;
    public const uint WmApp = 0x8000, DmGetDefaultId = 0x0400, DmSetDefaultId = 0x0401, WmNextDialogControl = 0x0028;
    public const uint WmQueryEndSession = 0x0011, WmEndSession = 0x0016, WmTimer = 0x0113;
    public const uint BmGetCheck = 0x00F0, BmSetCheck = 0x00F1, BmSetStyle = 0x00F4, BcmSetShield = 0x160C;
    public const uint CbAddString = 0x0143, CbGetCurSel = 0x0147, CbSetCurSel = 0x014E;
    public const uint PbmSetRange32 = 0x0406, PbmSetPos = 0x0402;
    public const uint EmSetSel = 0x00B1, StmSetIcon = 0x0170;
    public const int DcHasDefaultId = 0x534B;

    // Notifications and commands
    public const int BnClicked = 0, BnSetFocus = 6, IdOk = 1, IdCancel = 2;

    // MessageBox
    public const uint MbYesNo = 0x0004, MbAbortRetryIgnore = 0x0002, MbIconQuestion = 0x0020, MbIconWarning = 0x0030, MbIconInformation = 0x0040;
    public const uint MbDefaultButton2 = 0x0100, MbRtlReading = 0x00100000, MbRight = 0x00080000, MbSetForeground = 0x00010000;
    public const int IdAbort = 3, IdRetry = 4, IdIgnore = 5, IdYes = 6;

    // ShowWindow, SetWindowPos, RedrawWindow, GetWindow, system colours and metrics
    public const int SwHide = 0, SwShow = 5, SwShowNoActivate = 4;
    public const uint SwpNoSize = 0x0001, SwpNoMove = 0x0002, SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    public const nint HwndTop = 0, HwndBottom = 1;
    public const uint RdwInvalidate = 0x0001, RdwErase = 0x0004, RdwAllChildren = 0x0080, RdwUpdateNow = 0x0100;
    public const uint GwChild = 5, GwNext = 2;
    public const int ColourWindow = 5, ColourWindowText = 8, ColourButtonFace = 15, ColourGrayText = 17;
    public const int GwlStyle = -16, GwlExStyle = -20;
    public const uint SpiGetHighContrast = 0x0042, HighContrastOn = 0x0001;
    public const uint ImageIcon = 1, MonitorDefaultToNearest = 2;
    public const int IdcArrow = 32512;
    public const uint DtWordBreak = 0x0010, DtCalcRect = 0x0400, DtNoPrefix = 0x0800, DtEditControl = 0x2000;
    public const uint SbVert = 1, SifRange = 0x1, SifPage = 0x2, SifPos = 0x4, SifTrackPos = 0x10;
    public const int SbLineUp = 0, SbLineDown = 1, SbPageUp = 2, SbPageDown = 3, SbThumbTrack = 5, SbTop = 6, SbBottom = 7;
    public const uint SwScrollChildren = 0x0001, SwInvalidate = 0x0002, SwErase = 0x0004;
    public const uint PwRenderFullContent = 2, DwmExtendedFrameBounds = 9, PmRemove = 1;
    public const int Transparent = 1;

    [StructLayout(LayoutKind.Sequential)]
    public struct Rect
    {
        public int Left, Top, Right, Bottom;

        public readonly int Width => Right - Left;

        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X, Y;
        public uint Private;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MonitorInfo
    {
        public uint Size;
        public Rect Monitor;
        public Rect Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct HighContrast
    {
        public uint Size;
        public uint Flags;
        public nint DefaultScheme;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ScrollInfo
    {
        public uint Size;
        public uint Mask;
        public int Min, Max;
        public uint Page;
        public int Position, TrackPosition;
    }

    /// <summary>A bitmap's heading, for one of 32 bits a dot.</summary>
    [StructLayout(LayoutKind.Sequential)]
    public struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColoursUsed, ColoursImportant;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint window, int command);

    [LibraryImport("user32.dll")]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport("user32.dll")]
    public static partial nuint SetTimer(nint window, nuint id, uint milliseconds, nint procedure);

    /// <summary>Asks Windows to start the program again, with this command line, after the Restart Manager has
    /// closed it.  0 when Windows took it.</summary>
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int RegisterApplicationRestart(string commandLine, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    public static partial int GetMessage(Message* message, nint window, uint first, uint last);

    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PeekMessage(Message* message, nint window, uint first, uint last, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TranslateMessage(Message* message);

    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")]
    public static partial nint DispatchMessage(Message* message);

    [LibraryImport("user32.dll", EntryPoint = "IsDialogMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsDialogMessage(nint dialog, Message* message);

    [LibraryImport("user32.dll")]
    public static partial nint GetNextDlgTabItem(nint dialog, nint control, [MarshalAs(UnmanagedType.Bool)] bool previous);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    public static partial nint SendMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SendMessage(nint window, uint message, nint wParam, string lParam);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowTextW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowText(nint window, string text);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextW")]
    public static partial int GetWindowText(nint window, char* text, int length);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowTextLengthW")]
    public static partial int GetWindowTextLength(nint window);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW")]
    public static partial int GetClassName(nint window, char* name, int length);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnableWindow(nint window, [MarshalAs(UnmanagedType.Bool)] bool enable);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowEnabled(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsChild(nint parent, nint window);

    [LibraryImport("user32.dll")]
    public static partial nint SetFocus(nint window);

    [LibraryImport("user32.dll")]
    public static partial nint GetFocus();

    [LibraryImport("user32.dll")]
    public static partial nint GetWindow(nint window, uint which);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    public static partial nint GetWindowLongPtr(nint window, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetClientRect(nint window, Rect* rect);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint window, Rect* rect);

    [LibraryImport("user32.dll")]
    public static partial int MapWindowPoints(nint from, nint to, Rect* points, uint count);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RedrawWindow(nint window, nint rect, nint region, uint flags);

    [LibraryImport("user32.dll")]
    public static partial uint GetDpiForWindow(nint window);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AdjustWindowRectExForDpi(Rect* rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint extendedStyle, uint dpi);

    [LibraryImport("user32.dll", EntryPoint = "LoadImageW")]
    public static partial nint LoadImage(nint instance, nint name, uint type, int width, int height, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "LoadCursorW")]
    public static partial nint LoadCursor(nint instance, nint name);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(nint icon);

    [LibraryImport("user32.dll")]
    public static partial uint GetSysColor(int index);

    [LibraryImport("user32.dll")]
    public static partial nint GetSysColorBrush(int index);

    [LibraryImport("user32.dll")]
    public static partial int FillRect(nint dc, Rect* rect, nint brush);

    [LibraryImport("user32.dll")]
    public static partial nint GetDC(nint window);

    [LibraryImport("user32.dll")]
    public static partial int ReleaseDC(nint window, nint dc);

    [LibraryImport("user32.dll", EntryPoint = "DrawTextW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int DrawText(nint dc, string text, int length, Rect* rect, uint format);

    [LibraryImport("user32.dll")]
    public static partial nint MonitorFromWindow(nint window, uint flags);

    [LibraryImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfo(nint monitor, MonitorInfo* info);

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SystemParametersInfo(uint action, uint parameter, void* value, uint update);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PrintWindow(nint window, nint dc, uint flags);

    [LibraryImport("user32.dll")]
    public static partial int SetScrollInfo(nint window, uint bar, ScrollInfo* info, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetScrollInfo(nint window, uint bar, ScrollInfo* info);

    [LibraryImport("user32.dll")]
    public static partial int ScrollWindowEx(nint window, int dx, int dy, nint scroll, nint clip, nint region, nint update, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint window);

    [LibraryImport("gdi32.dll", EntryPoint = "CreateFontW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFont(int height, int width, int escapement, int orientation, int weight, uint italic,
        uint underline, uint strikeOut, uint charSet, uint outPrecision, uint clipPrecision, uint quality, uint pitchAndFamily, string face);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint item);

    [LibraryImport("gdi32.dll")]
    public static partial nint SelectObject(nint dc, nint item);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateSolidBrush(uint colour);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetTextColor(nint dc, uint colour);

    [LibraryImport("gdi32.dll")]
    public static partial uint SetBkColor(nint dc, uint colour);

    [LibraryImport("gdi32.dll")]
    public static partial int SetBkMode(nint dc, int mode);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateCompatibleDC(nint dc);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint dc);

    [LibraryImport("gdi32.dll")]
    public static partial nint CreateDIBSection(nint dc, BitmapInfo* info, uint usage, void** bits, nint section, uint offset);

    [LibraryImport("gdi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GdiFlush();

    [LibraryImport("dwmapi.dll")]
    public static partial int DwmGetWindowAttribute(nint window, uint attribute, void* value, uint size);

    [LibraryImport("kernel32.dll")]
    public static partial ushort GetUserDefaultUILanguage();

    // The folder picker: Windows' own file dialog, set to pick folders.

    public const uint ClsctxInprocServer = 0x1, CoinitApartmentThreaded = 0x2;
    public const uint FosPickFolders = 0x20, FosForceFileSystem = 0x40, FosPathMustExist = 0x800;
    public const uint SigdnFileSystemPath = 0x80058000;

    [LibraryImport("ole32.dll")]
    public static partial int CoInitializeEx(nint reserved, uint model);

    [LibraryImport("ole32.dll")]
    public static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint item);

    [LibraryImport("ole32.dll")]
    public static partial void CoTaskMemFree(nint memory);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial int SHCreateItemFromParsingName(string path, nint bindContext, in Guid interfaceId, out nint item);
}
