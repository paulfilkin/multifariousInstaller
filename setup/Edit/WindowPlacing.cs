namespace MultifariousInstaller.Setup.Edit;

/// <summary>A rectangle in screen pixels, the one measure every monitor shares: where a window is, or the part of a
/// monitor that windows may use.</summary>
public readonly record struct PixelRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;

    public int Bottom => Top + Height;
}

/// <summary>A monitor: the part of it windows may use, in screen pixels, and its scaling (1.5 for 150 %).</summary>
public readonly record struct MonitorPlace(PixelRect Work, double Scale);

/// <summary>
/// Where the application's windows go on a computer whose monitors have different scaling (TDD 8.1).  Windows' own
/// units change from one monitor to the next, so a place kept in them comes back wrong on a monitor that is not the
/// main one.  Everything here is in screen pixels and has no window in it, so the tests cover it; the application
/// reads the monitors and moves the windows.
/// </summary>
public static class WindowPlacing
{
    /// <summary>
    /// Where a window that was closed at <paramref name="saved"/>, on a monitor with the scaling
    /// <paramref name="savedScale"/>, opens among the monitors there are now.  It goes to the monitor that holds
    /// most of the saved place, or the nearest when that monitor has gone; where that monitor's scaling is not what it
    /// was, the window keeps its size in scaled units, so its size in pixels changes; and it is made no larger than
    /// the monitor's working area and moved inside it.  Null when there is no monitor, or the saved place is not one.
    /// </summary>
    public static PixelRect? Restore(PixelRect saved, double savedScale, IReadOnlyList<MonitorPlace> monitors)
    {
        if (monitors.Count == 0 || saved.Width <= 0 || saved.Height <= 0 || !double.IsFinite(savedScale) || savedScale <= 0) return null;

        var monitor = monitors[0];
        long most = 0;
        foreach (var candidate in monitors)
        {
            var shared = Shared(saved, candidate.Work);
            if (shared <= most) continue;
            most = shared;
            monitor = candidate;
        }

        // None holds any of it: the monitor has gone, or its place among the others has changed.
        if (most == 0) monitor = monitors.MinBy(candidate => Distance(saved, candidate.Work));

        var window = saved;
        if (double.IsFinite(monitor.Scale) && monitor.Scale > 0 && Math.Abs(monitor.Scale - savedScale) > 0.001)
        {
            var factor = monitor.Scale / savedScale;
            window = saved with { Width = Whole(saved.Width * factor), Height = Whole(saved.Height * factor) };
        }

        return Fit(window, monitor.Work);
    }

    /// <summary>
    /// Where a window with no saved place opens on a monitor: at the size given in scaled units, which is that many
    /// pixels times the monitor's scaling, in the middle of the working area and no larger than it.
    /// </summary>
    public static PixelRect Centre(double width, double height, MonitorPlace monitor)
    {
        var scale = double.IsFinite(monitor.Scale) && monitor.Scale > 0 ? monitor.Scale : 1;
        var work = monitor.Work;
        var wide = Math.Clamp(Whole(width * scale), 0, work.Width);
        var high = Math.Clamp(Whole(height * scale), 0, work.Height);
        return new PixelRect(work.Left + (work.Width - wide) / 2, work.Top + (work.Height - high) / 2, wide, high);
    }

    /// <summary>The window made no larger than the working area, and moved by the least that puts all of it
    /// inside.</summary>
    public static PixelRect Fit(PixelRect window, PixelRect work)
    {
        var width = Math.Min(window.Width, work.Width);
        var height = Math.Min(window.Height, work.Height);
        return new PixelRect(Math.Clamp(window.Left, work.Left, work.Right - width), Math.Clamp(window.Top, work.Top, work.Bottom - height), width, height);
    }

    /// <summary>The largest a dialog may be on a monitor, in the scaled units a window's size is given in: the
    /// monitor's working area at its scaling.</summary>
    public static (double Width, double Height) Limit(MonitorPlace monitor)
    {
        var scale = double.IsFinite(monitor.Scale) && monitor.Scale > 0 ? monitor.Scale : 1;
        return (monitor.Work.Width / scale, monitor.Work.Height / scale);
    }

    /// <summary>How many pixels two rectangles share.</summary>
    private static long Shared(PixelRect a, PixelRect b)
    {
        long width = Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left);
        long height = Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Top, b.Top);
        return width > 0 && height > 0 ? width * height : 0;
    }

    /// <summary>How far a rectangle's middle is from another rectangle, squared: nothing when it is inside.</summary>
    private static long Distance(PixelRect from, PixelRect to)
    {
        long x = from.Left + from.Width / 2, y = from.Top + from.Height / 2;
        long dx = Math.Max(0, Math.Max(to.Left - x, x - to.Right));
        long dy = Math.Max(0, Math.Max(to.Top - y, y - to.Bottom));
        return dx * dx + dy * dy;
    }

    private static int Whole(double value) => (int)Math.Round(value, MidpointRounding.AwayFromZero);
}
