using System.Windows;
using System.Windows.Media;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The zoom (TDD 8.3): one level, from 50 % to 300 % in the steps web browsers use, for the main window's area below
/// the top bar and the whole of every other window.  They all share one scale, so a change shows in every
/// open window at once.  The level is a factor (1.25 for 125 %).
/// </summary>
public static class Zoom
{
    public static readonly double[] Levels = [0.5, 0.67, 0.75, 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.5, 3.0];

    public const double Normal = 1.0;

    /// <summary>The scale every zoomed element shares as its layout transform.</summary>
    public static ScaleTransform Transform { get; } = new(1, 1);

    /// <summary>The level in use (the person's choice, without Windows' text size).</summary>
    public static double Current { get; private set; } = Normal;

    /// <summary>Sets the level everything is drawn at (the nearest step), times Windows' text size when followed.</summary>
    public static void Set(double factor)
    {
        Current = Nearest(factor);
        Transform.ScaleX = Transform.ScaleY = Current * TextScale;
    }

    // ---- Windows' text size (Settings › Accessibility › Text size; TDD 8.3) ----

    /// <summary>Whether Windows' text size multiplies into the zoom (Settings › Accessibility; on by default).</summary>
    public static bool FollowTextSize
    {
        get => _follow;
        set
        {
            _follow = value;
            Set(Current);
        }
    }

    private static bool _follow = true;
    private static bool _watching;

    /// <summary>Windows' text size as a factor (1.25 for 125 %), or 1 when it isn't followed.</summary>
    public static double TextScale => _follow ? WindowsTextScale() : 1.0;

    /// <summary>
    /// Windows' text size, 100 to 225 %, from the setting Windows keeps for it (absent: 100 %).  Followed while
    /// the program runs: Windows announces a change as a settings change.
    /// </summary>
    public static double WindowsTextScale()
    {
        if (!_watching)
        {
            _watching = true;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += (_, _) =>
                Application.Current?.Dispatcher.BeginInvoke(() => Set(Current));
        }
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Accessibility");
            return key?.GetValue("TextScaleFactor") is int percent and >= 100 and <= 225 ? percent / 100.0 : 1.0;
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return 1.0;
        }
    }

    /// <summary>The level nearest a factor, so a damaged or hand-edited setting still lands on a step.</summary>
    public static double Nearest(double factor) =>
        double.IsFinite(factor) ? Levels.MinBy(l => Math.Abs(l - factor)) : Normal;

    /// <summary>The next level up from a factor, or the highest.</summary>
    public static double In(double factor) => Levels.FirstOrDefault(l => l > Nearest(factor) + 0.001, Levels[^1]);

    /// <summary>The next level down from a factor, or the lowest.</summary>
    public static double Out(double factor) => Levels.LastOrDefault(l => l < Nearest(factor) - 0.001, Levels[0]);

    /// <summary>
    /// What the zoom keys do outside Settings: the main window's SetZoom, which saves the level and says it in the
    /// status bar.  Set by the main window.
    /// </summary>
    public static Action<double>? Change { get; set; }

    /// <summary>
    /// The zoom keys: Ctrl+Plus and Ctrl+Minus (main keyboard or number pad) step in and out, Ctrl+0 goes back to
    /// 100 %, or the keys they are changed to (TDD 8.4).  The level a key asks for, or null when it isn't one of them.
    /// </summary>
    public static double? FromKey(System.Windows.Input.KeyEventArgs e) =>
        Shortcuts.Matches("Window.ZoomIn", e) ? In(Current)
        : Shortcuts.Matches("Window.ZoomOut", e) ? Out(Current)
        : Shortcuts.Matches("Window.ZoomReset", e) ? Normal
        : null;

    /// <summary>Ctrl with the mouse wheel: the level a wheel turn asks for, or null without Ctrl.</summary>
    public static double? FromWheel(System.Windows.Input.MouseWheelEventArgs e) =>
        System.Windows.Input.Keyboard.Modifiers == System.Windows.Input.ModifierKeys.Control
            ? e.Delta > 0 ? In(Current) : Out(Current)
            : null;

    /// <summary>How much of a monitor's working area a dialog may take, each way.</summary>
    public const double Share = 0.95;

    /// <summary>
    /// The largest a dialog may be, in the units its size is given in: most of the working area of the monitor it
    /// opens on, which is its owner's, or the main monitor for a dialog with no owner (TDD 8.3).
    /// </summary>
    public static (double Width, double Height) Limit(Window? owner)
    {
        var (width, height) = Setup.Edit.WindowPlacing.Limit(ScreenPlace.MonitorOf(owner));
        return (width * Share, height * Share);
    }

    /// <summary>
    /// Zooms a dialog window: its content takes the shared scale, its size grows with the level at the time it opens
    /// (never beyond the working area of the monitor it opens on; the content scrolls or wraps when it doesn't fit),
    /// and the zoom keys and Ctrl with the mouse wheel work in it.  They call <paramref name="change"/> when given
    /// (Settings shows the level without saving it until OK), otherwise <see cref="Change"/>.  Called at the end of
    /// the window's constructor, once its content, its size and its owner are set: the owner's monitor is the one the
    /// window is kept to, and a window given its owner later is kept to the main monitor.
    /// </summary>
    public static void Prepare(Window window, Action<double>? change = null)
    {
        var z = Transform.ScaleX;
        window.PreviewKeyDown += (_, e) =>
        {
            if (FromKey(e) is not { } level) return;
            (change ?? Change)?.Invoke(level);
            e.Handled = true;
        };
        window.PreviewMouseWheel += (_, e) =>
        {
            if (FromWheel(e) is not { } level) return;
            (change ?? Change)?.Invoke(level);
            e.Handled = true;
        };
        if (window.Content is FrameworkElement content) content.LayoutTransform = Transform;
        var owner = window.Owner;
        var (maxWidth, maxHeight) = Limit(owner);
        double Scale(double v, double max) => double.IsNaN(v) || v <= 0 ? v : Math.Min(v * z, max);
        window.Width = Scale(window.Width, maxWidth);
        window.Height = Scale(window.Height, maxHeight);
        window.MinWidth = Scale(window.MinWidth, maxWidth);
        window.MinHeight = Scale(window.MinHeight, maxHeight);
        // A window that takes its size from its content is held to the same limit.
        window.MaxWidth = Math.Min(window.MaxWidth, maxWidth);
        window.MaxHeight = Math.Min(window.MaxHeight, maxHeight);
        // Once it has its size and its place, all of it is brought onto that monitor.
        window.Loaded += (_, _) => ScreenPlace.KeepInside(window, ScreenPlace.MonitorOf(owner));
    }
}
