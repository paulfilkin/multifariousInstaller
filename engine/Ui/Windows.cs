using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>Takes the messages Windows sends a window.  Null hands a message to Windows.</summary>
internal interface IWindowProcedure
{
    nint? Handle(nint window, uint message, nint wParam, nint lParam);
}

/// <summary>
/// The engine's windows (TDD 5.1): their classes, the one procedure Windows calls for all of them, the message loop,
/// and the making of controls.  Everything is Windows' own, so it scales, mirrors and is read by a screen reader
/// without code of the engine's.
/// </summary>
internal static unsafe class Windows
{
    /// <summary>The class of the wizard and the language dialog.</summary>
    public const string TopClass = "multifariousInstaller.Setup";

    /// <summary>The class of a panel inside the wizard, which scrolls what doesn't fit.</summary>
    public const string PanelClass = "multifariousInstaller.Setup.Panel";

    /// <summary>The setup exe's icon, as the compiler puts it in: the group with this number.</summary>
    private const int IconResource = 1;

    /// <summary>The engine's own icon, which an installer keeps when its script names none (TDD 7.1): the group with
    /// the number the C# compiler gives a project's icon.  The compiler here takes it out when it puts a script's in,
    /// so a setup exe has one or the other.</summary>
    private const int EngineIconResource = 32512;

    private const uint WmNcDestroy = 0x0082;

    private static readonly Dictionary<nint, IWindowProcedure> Procedures = [];
    private static IWindowProcedure? creating;
    private static bool registered;

    public static nint Instance { get; private set; }

    /// <summary>Loads Windows' controls and registers the classes.  False when Windows refused.</summary>
    public static bool Register()
    {
        if (registered) return true;

        var controls = new Win32.CommonControls
        {
            Size = (uint)sizeof(Win32.CommonControls),
            Classes = Win32.IccStandardClasses | Win32.IccProgressClass,
        };
        if (!Win32.InitCommonControlsEx(&controls)) return false;

        Instance = Win32.GetModuleHandle(0);
        registered = RegisterClass(TopClass, Icon(32), Icon(16)) && RegisterClass(PanelClass, 0, 0);
        return registered;
    }

    private static bool RegisterClass(string className, nint icon, nint smallIcon)
    {
        fixed (char* name = className)
        {
            var windowClass = new Win32.WindowClass
            {
                Size = (uint)sizeof(Win32.WindowClass),
                WindowProcedure = &Procedure,
                Instance = Instance,
                Icon = icon,
                SmallIcon = smallIcon,
                Cursor = Win32.LoadCursor(0, Win32.IdcArrow),
                ClassName = name,
            };
            return Win32.RegisterClassEx(&windowClass) != 0;
        }
    }

    /// <summary>The setup exe's icon at a size in pixels: the script's <c>SetupIconFile</c>, or the engine's own for
    /// a script without one.  0 when the program has neither, which is a setup exe made from another program than the
    /// engine.  It is Windows' to free when the program ends.</summary>
    public static nint Icon(int size)
    {
        var module = Win32.GetModuleHandle(0);
        var icon = Win32.LoadImage(module, IconResource, Win32.ImageIcon, size, size, 0);
        return icon != 0 ? icon : Win32.LoadImage(module, EngineIconResource, Win32.ImageIcon, size, size, 0);
    }

    /// <summary>Makes a window of one of the engine's classes, whose messages go to <paramref name="procedure"/>
    /// from the first one on.</summary>
    public static nint Create(IWindowProcedure procedure, string className, string title, uint style, uint extended,
        int x, int y, int width, int height, nint parent)
    {
        var before = creating;
        creating = procedure;
        var window = Win32.CreateWindowEx(extended, className, title, style, x, y, width, height, parent, 0, Instance, 0);
        creating = before;

        if (window != 0) Procedures[window] = procedure;
        return window;
    }

    /// <summary>Makes one of Windows' controls in a window, shown, with the font given.</summary>
    public static nint Control(string className, string text, uint style, uint extended, int x, int y, int width, int height,
        nint parent, int id, nint font)
    {
        var control = Win32.CreateWindowEx(extended, className, text, style | Win32.WsChild | Win32.WsVisible, x, y, width, height,
            parent, id, Instance, 0);
        if (control != 0 && font != 0) Win32.SendMessage(control, Win32.WmSetFont, font, 1);
        return control;
    }

    public static string Text(nint window)
    {
        var length = Win32.GetWindowTextLength(window);
        if (length <= 0) return "";

        var text = new char[length + 1];
        fixed (char* first = text) length = Win32.GetWindowText(window, first, text.Length);
        return new string(text, 0, length);
    }

    public static string ClassName(nint window)
    {
        var name = stackalloc char[128];
        return new string(name, 0, Win32.GetClassName(window, name, 128));
    }

    public static bool IsTicked(nint box) => Win32.SendMessage(box, Win32.BmGetCheck, 0, 0) == 1;

    public static void Tick(nint box, bool on) => Win32.SendMessage(box, Win32.BmSetCheck, on ? 1 : 0, 0);

    /// <summary>
    /// The message loop, until the window is gone.  <c>IsDialogMessage</c> gives a window that is not a dialog the
    /// keyboard of one: Tab and the arrow keys, the keys marked with <c>&amp;</c>, Enter and Escape.
    /// </summary>
    public static void Run(nint top)
    {
        Win32.Message message;
        while (Win32.GetMessage(&message, 0, 0, 0) > 0)
        {
            if (Win32.IsDialogMessage(top, &message)) continue;

            Win32.TranslateMessage(&message);
            Win32.DispatchMessage(&message);
        }
    }

    /// <summary>Deals with the messages that are waiting, and comes back.</summary>
    public static void Pump()
    {
        Win32.Message message;
        while (Win32.PeekMessage(&message, 0, 0, 0, Win32.PmRemove))
        {
            Win32.TranslateMessage(&message);
            Win32.DispatchMessage(&message);
        }
    }

    public static int LowWord(nint value) => (int)(value & 0xFFFF);

    public static int HighWord(nint value) => (int)((value >> 16) & 0xFFFF);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint Procedure(nint window, uint message, nint wParam, nint lParam)
    {
        var procedure = Procedures.GetValueOrDefault(window) ?? creating;
        if (message == WmNcDestroy) Procedures.Remove(window);

        return procedure?.Handle(window, message, wParam, lParam) ?? Win32.DefWindowProc(window, message, wParam, lParam);
    }
}
