using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The monitors as Windows has them, and a window's place among them, in screen pixels (TDD 8.1).  WPF's own units
/// are those of the monitor a window is on, and its screen measures are the main monitor's, so neither says where a
/// window is on a computer whose monitors have different scaling.  Where a window goes is worked out by
/// <see cref="WindowPlacing"/>, which has no window in it; this reads the monitors and moves the window.
/// </summary>
public static class ScreenPlace
{
    /// <summary>Every monitor: the part of it windows may use, and its scaling.</summary>
    public static IReadOnlyList<MonitorPlace> Monitors()
    {
        var found = new List<MonitorPlace>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr hdc, ref Rectangle area, IntPtr data) =>
        {
            if (Read(monitor) is { } place) found.Add(place);
            return true;
        }, IntPtr.Zero);
        return found;
    }

    /// <summary>The monitor a window is on, or the main monitor for no window or one that has not been shown.</summary>
    public static MonitorPlace MonitorOf(Window? window)
    {
        var hwnd = window is null ? IntPtr.Zero : new WindowInteropHelper(window).Handle;
        var monitor = hwnd != IntPtr.Zero ? MonitorFromWindow(hwnd, MonitorDefaultToNearest) : MonitorFromPoint(default, MonitorDefaultToPrimary);
        // A monitor Windows gives nothing for: the main monitor's working area in WPF's units, taken as at no
        // scaling, which gives a dialog the limit it had before.
        return Read(monitor) ?? new MonitorPlace(new PixelRect(0, 0, (int)SystemParameters.WorkArea.Width, (int)SystemParameters.WorkArea.Height), 1);
    }

    /// <summary>
    /// Where a window is, with the scaling it is drawn at.  Null for a window that is maximised or minimised, whose
    /// place is the screen's and not its own, and for one with no handle yet.
    /// </summary>
    public static (PixelRect Place, double Scale)? Of(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || IsZoomed(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return null;
        var dpi = GetDpiForWindow(hwnd);
        return dpi == 0 || r.Width <= 0 || r.Height <= 0 ? null : (new PixelRect(r.Left, r.Top, r.Width, r.Height), dpi / 96.0);
    }

    /// <summary>
    /// Puts a window back where it was closed (<see cref="WindowPlacing.Restore"/>), once it has a handle and before
    /// it shows.  False when the saved place can't be used, and the window is left where it is.
    /// </summary>
    public static bool Restore(Window window, PixelRect saved, double savedScale)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || WindowPlacing.Restore(saved, savedScale, Monitors()) is not { } place) return false;
        Move(hwnd, place);
        return true;
    }

    /// <summary>
    /// Opens a window with no saved place (<see cref="WindowPlacing.Centre"/>), once it has a handle and before it
    /// shows: at the size given in scaled units, in the middle of the monitor Windows has put it on.  WPF gives a
    /// new window its size in the main monitor's units, which is the wrong size in pixels on a monitor with other
    /// scaling.
    /// </summary>
    public static void Centre(Window window, double width, double height)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd != IntPtr.Zero) Move(hwnd, WindowPlacing.Centre(width, height, MonitorOf(window)));
    }

    /// <summary>
    /// Gives a window its place, in two passes: the first takes it to its monitor, where Windows gives it that
    /// monitor's scaling and a size to suit, and the second gives it the size it is to have there.
    /// </summary>
    private static void Move(IntPtr hwnd, PixelRect place)
    {
        SetWindowPos(hwnd, IntPtr.Zero, place.Left, place.Top, place.Width, place.Height, SwpNoZOrder | SwpNoActivate);
        SetWindowPos(hwnd, IntPtr.Zero, place.Left, place.Top, place.Width, place.Height, SwpNoZOrder | SwpNoActivate);
    }

    /// <summary>Moves a window by the least that puts all of it in a monitor's working area, and makes it no larger
    /// than that area.</summary>
    public static void KeepInside(Window window, MonitorPlace monitor)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero || IsZoomed(hwnd) || IsIconic(hwnd) || !GetWindowRect(hwnd, out var r)) return;
        var now = new PixelRect(r.Left, r.Top, r.Width, r.Height);
        var fitted = WindowPlacing.Fit(now, monitor.Work);
        if (fitted != now) SetWindowPos(hwnd, IntPtr.Zero, fitted.Left, fitted.Top, fitted.Width, fitted.Height, SwpNoZOrder | SwpNoActivate);
    }

    /// <summary>A monitor's working area and scaling, or null when Windows gives neither.</summary>
    private static MonitorPlace? Read(IntPtr monitor)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return null;
        var scale = GetDpiForMonitor(monitor, EffectiveDpi, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1.0;
        return new MonitorPlace(new PixelRect(info.Work.Left, info.Work.Top, info.Work.Width, info.Work.Height), scale);
    }

    private const uint MonitorDefaultToPrimary = 1, MonitorDefaultToNearest = 2;
    private const uint SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010;
    private const int EffectiveDpi = 0;

    [StructLayout(LayoutKind.Sequential)]
    private struct Rectangle
    {
        public int Left, Top, Right, Bottom;
        public readonly int Width => Right - Left;
        public readonly int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Rectangle Monitor;
        public Rectangle Work;
        public uint Flags;
    }

    private delegate bool MonitorFound(IntPtr monitor, IntPtr hdc, ref Rectangle area, IntPtr data);

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorFound found, IntPtr data);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(Point point, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out Rectangle rect);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
}
