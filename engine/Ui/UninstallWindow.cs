using MultifariousInstaller.Setup.Install;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// The uninstaller's window (TDD 5.3): the wizard's header, and under it what is being removed and how far it has
/// got.  Its texts are the record's, in the installation's language.  The uninstallation runs on a thread of its own
/// and tells the window how far it is with messages.  It can't be stopped part-way, so the window has no button and
/// doesn't close until it is done.
/// </summary>
internal sealed unsafe class UninstallWindow : IWindowProcedure
{
    // Sizes for a monitor at 100 %.
    private const int ClientWidth = 600, ClientHeight = 164, HeaderHeight = 68, Margin = 24, IconSize = 32;

    /// <summary>The uninstallation has got further, has ended.</summary>
    private const uint ProgressMessage = Win32.WmApp + 1, DoneMessage = Win32.WmApp + 2;

    private const uint Style = Win32.WsCaption | Win32.WsSysMenu | Win32.WsMinimizeBox | Win32.WsClipChildren;

    private readonly UninstallRecord record;
    private readonly uint extended;
    private readonly bool fixedScale;
    private readonly object gate = new();

    private Look look;
    private nint title, description, icon, status, progress;
    private double fraction;
    private bool progressWaiting;
    private UninstallResult? result;

    /// <param name="scale">A scale in per cent to draw at whatever the monitor's, for the check pictures.</param>
    public UninstallWindow(UninstallRecord record, int? scale = null)
    {
        this.record = record;
        fixedScale = scale is not null;

        // A right-to-left language mirrors the window and everything in it.
        var options = record.Language.Options;
        extended = Win32.WsExControlParent | (options.RightToLeft ? Win32.WsExLayoutRtl : 0);
        look = null!;
        Window = Windows.Create(this, Windows.TopClass, record.Text("UninstallAppFullTitle"), Style, extended, Win32.CwUseDefault, 0, 200, 200, 0);
        look = new Look(scale is { } percent ? (uint)(96 * percent / 100) : Win32.GetDpiForWindow(Window), options);

        Place(centre: true, 0, 0);
        Build();
    }

    public nint Window { get; }

    /// <summary>
    /// Shows the window, removes the installation, and stays until that is done.  The uninstaller's own files and
    /// the installation folder are left for the last step (<see cref="Uninstaller.Finish"/>).
    /// </summary>
    /// <param name="log">Takes a line for the log (TDD 6.5).</param>
    /// <param name="code">The script's code, told of the uninstallation's steps (TDD 4.6); null for none.</param>
    public UninstallResult Run(IInstallPlaces places, Action<string>? log = null, SetupCode? code = null)
    {
        Win32.ShowWindow(Window, Win32.SwShow);
        Win32.SetForegroundWindow(Window);

        var worker = new Thread(() =>
        {
            try
            {
                result = Uninstaller.Run(record, places, Report, log, code);
            }
            catch (Exception)
            {
                // Nothing the uninstallation doesn't deal with should get here; if something does, the
                // installation is reported as not all removed.
                result = new UninstallResult([record.AppFolder]);
            }

            Win32.PostMessage(Window, DoneMessage, 0, 0);
        })
        {
            IsBackground = true,
        };
        worker.Start();

        Windows.Run(Window);
        look.Dispose();
        return result ?? new UninstallResult([record.AppFolder]);
    }

    /// <summary>Shows the window as a person would meet it part-way, for its picture (TDD 9.2).  Nothing is removed.</summary>
    public void Preview()
    {
        fraction = 0.45;

        // Windows moves the bar forward a little at a time, and back at once: one step past, then back, puts it
        // where it belongs for the picture.
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(fraction * 1000) + 1, 0);
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(fraction * 1000), 0);
    }

    /// <summary>Sizes the window for the look, in the middle of its monitor or at the place given.</summary>
    private void Place(bool centre, int x, int y)
    {
        var rect = new Win32.Rect { Right = look.Px(ClientWidth), Bottom = look.Px(ClientHeight) };
        Win32.AdjustWindowRectExForDpi(&rect, Style, false, extended, Win32.GetDpiForWindow(Window));

        if (centre)
        {
            var info = new Win32.MonitorInfo { Size = (uint)sizeof(Win32.MonitorInfo) };
            if (Win32.GetMonitorInfo(Win32.MonitorFromWindow(Window, Win32.MonitorDefaultToNearest), &info))
            {
                x = info.Work.Left + Math.Max(0, (info.Work.Width - rect.Width) / 2);
                y = info.Work.Top + Math.Max(0, (info.Work.Height - rect.Height) / 2);
            }
        }

        Win32.SetWindowPos(Window, 0, x, y, rect.Width, rect.Height, Win32.SwpNoZOrder | Win32.SwpNoActivate);
    }

    /// <summary>
    /// Everything in the window, made in the order a screen reader reads: the header's title and what it is about,
    /// then what is being done, and the bar, which is named by the text before it.
    /// </summary>
    private void Build()
    {
        var child = Win32.GetWindow(Window, Win32.GwChild);
        while (child != 0)
        {
            var after = Win32.GetWindow(child, Win32.GwNext);
            Win32.DestroyWindow(child);
            child = after;
        }

        var width = look.Px(ClientWidth);
        var margin = look.Px(Margin);
        var iconSize = look.Px(IconSize);
        var picture = Windows.Icon(iconSize);
        var textWidth = width - 2 * margin - (picture != 0 ? iconSize + look.Px(16) : 0);
        var titleHeight = look.Measure("Ag", 10000, look.Heading).Height;

        title = Windows.Control("STATIC", record.Text("WizardUninstalling"), Win32.SsNoPrefix, 0, margin, look.Px(12), textWidth, titleHeight,
            Window, 0, look.Heading);
        description = Windows.Control("STATIC", record.Text("UninstallStatusLabel"), Win32.SsNoPrefix, 0, margin, look.Px(14) + titleHeight,
            textWidth, look.Line, Window, 0, look.Text);

        var top = look.Px(HeaderHeight + 18);
        status = Windows.Control("STATIC", record.Text("StatusUninstalling"), Win32.SsNoPrefix, 0, margin, top, width - 2 * margin, look.Line,
            Window, 0, look.Text);
        progress = Windows.Control("msctls_progress32", "", Win32.PbsSmooth, 0, margin, top + look.Line + look.Px(10), width - 2 * margin,
            look.Px(18), Window, 0, 0);
        Win32.SendMessage(progress, Win32.PbmSetRange32, 0, 1000);
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(fraction * 1000), 0);

        icon = 0;
        if (picture != 0)
        {
            icon = Windows.Control("STATIC", "", Win32.SsIcon | Win32.SsRealSizeControl, 0, width - margin - iconSize,
                (look.Px(HeaderHeight) - iconSize) / 2, iconSize, iconSize, Window, 0, 0);
            Win32.SendMessage(icon, Win32.StmSetIcon, picture, 0);
        }

        // With a contrast theme the header has no colour of its own, so a line sets it off.
        if (look.Contrast) Windows.Control("STATIC", "", Win32.SsEtchedHorz, 0, 0, look.Px(HeaderHeight), width, 2, Window, 0, 0);

        Win32.SendMessage(Window, Win32.WmSetIcon, 1, Windows.Icon(look.Px(32)));
        Win32.SendMessage(Window, Win32.WmSetIcon, 0, Windows.Icon(look.Px(16)));
        Win32.RedrawWindow(Window, 0, 0, Win32.RdwInvalidate | Win32.RdwErase | Win32.RdwAllChildren);
    }

    /// <summary>Keeps the newest of how far the uninstallation is, and tells the window once that there is
    /// something.  Called on the uninstallation's thread.</summary>
    private void Report(InstallProgress report)
    {
        bool tell;
        lock (gate)
        {
            fraction = report.Fraction;
            tell = !progressWaiting;
            progressWaiting = true;
        }

        if (tell) Win32.PostMessage(Window, ProgressMessage, 0, 0);
    }

    public nint? Handle(nint window, uint message, nint wParam, nint lParam)
    {
        // The first messages come while the window is being made, before there is anything to draw with.
        if (look is null) return null;

        switch (message)
        {
            // An uninstallation isn't stopped part-way: the close button, Alt+F4 and Escape do nothing.
            case Win32.WmClose:
            case Win32.WmCommand:
                return 0;

            case Win32.WmDestroy:
                Win32.PostQuitMessage(0);
                return 0;

            case Win32.WmEraseBackground:
                Win32.Rect all;
                Win32.GetClientRect(window, &all);
                var header = all;
                header.Bottom = look.Px(HeaderHeight);
                all.Top = header.Bottom;
                Win32.FillRect(wParam, &header, look.HeaderBrush);
                Win32.FillRect(wParam, &all, Win32.GetSysColorBrush(Win32.ColourWindow));
                return 1;

            // The header's texts have its colours; everything else has Windows' own for a window.
            case Win32.WmControlColourStatic:
                if (lParam == title || lParam == description || (lParam == icon && icon != 0))
                {
                    Win32.SetTextColor(wParam, lParam == description ? look.HeaderMuted : look.HeaderText);
                    Win32.SetBkColor(wParam, look.HeaderBack);
                    return look.HeaderBrush;
                }

                Win32.SetTextColor(wParam, Win32.GetSysColor(Win32.ColourWindowText));
                Win32.SetBkColor(wParam, Win32.GetSysColor(Win32.ColourWindow));
                return Win32.GetSysColorBrush(Win32.ColourWindow);

            case Win32.WmDpiChanged when !fixedScale:
                var suggested = (Win32.Rect*)lParam;
                look.Dispose();
                look = new Look((uint)Windows.LowWord(wParam), record.Language.Options);
                Place(centre: false, suggested->Left, suggested->Top);
                Build();
                return 0;

            // A contrast theme turned on or off changes the header's colours.
            case Win32.WmSettingChange when !fixedScale && wParam == (nint)0x0043:
                var dpi = look.Dpi;
                look.Dispose();
                look = new Look(dpi, record.Language.Options);
                Build();
                return 0;

            case ProgressMessage:
                double done;
                lock (gate)
                {
                    progressWaiting = false;
                    done = fraction;
                }

                Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(done * 1000), 0);
                return 0;

            case DoneMessage:
                Win32.DestroyWindow(window);
                return 0;

            default:
                return null;
        }
    }
}
