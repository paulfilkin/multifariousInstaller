using MultifariousInstaller.Setup.Messages;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// The language dialog (TDD 4.5 and 5.1): a list of the installer's languages, each named in itself, with OK and
/// Cancel.  Its own texts are in the language that matches Windows'.  Moved to a monitor with other scaling it is
/// sized and built again for it, with the language chosen in the list kept, as the wizard is.
/// </summary>
internal sealed unsafe class LanguageDialog : IWindowProcedure
{
    // Sizes for a monitor at 100 %.
    private const int ClientWidth = 380, ClientHeight = 148, Margin = 20, ButtonWidth = 88, ButtonHeight = 28;

    private const int IdList = 100;

    private const uint Style = Win32.WsCaption | Win32.WsSysMenu | Win32.WsClipChildren;

    private readonly Language own;
    private readonly IReadOnlyList<Language> languages;
    private readonly uint extended;
    private readonly bool fixedScale;

    private Look look;
    private nint list;
    private int selected;
    private Language? chosen;

    /// <param name="own">The language the dialog's texts are in.</param>
    /// <param name="start">The language the list starts on.</param>
    /// <param name="scale">A scale in per cent to draw at whatever the monitor's, for the check pictures.</param>
    public LanguageDialog(Language own, IReadOnlyList<Language> languages, Language start, int? scale = null)
    {
        this.own = own;
        this.languages = languages;
        fixedScale = scale is not null;
        selected = Math.Max(0, languages.ToList().IndexOf(start));

        extended = Win32.WsExControlParent | Win32.WsExDialogModalFrame | (own.Options.RightToLeft ? Win32.WsExLayoutRtl : 0);
        look = null!;
        Window = Windows.Create(this, Windows.TopClass, own.Message("SelectLanguageTitle"), Style, extended, Win32.CwUseDefault, 0, 200, 200, 0);
        look = new Look(scale is { } percent ? (uint)(96 * percent / 100) : Win32.GetDpiForWindow(Window), own.Options);

        Place(centre: true, 0, 0);
        Build();
    }

    public nint Window { get; }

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
    /// Everything in the window, for the look: made when the window is, and again for another scale, with the list on
    /// the language it was on.
    /// </summary>
    private void Build()
    {
        // The list goes with the rest, so where it is on is read first.
        if (list != 0 && (int)Win32.SendMessage(list, Win32.CbGetCurSel, 0, 0) is var now and >= 0) selected = now;
        list = 0;
        var child = Win32.GetWindow(Window, Win32.GwChild);
        while (child != 0)
        {
            var after = Win32.GetWindow(child, Win32.GwNext);
            Win32.DestroyWindow(child);
            child = after;
        }

        // The label comes first, so a screen reader names the list by it.
        var margin = look.Px(Margin);
        var width = look.Px(ClientWidth) - 2 * margin;
        var label = own.Message("SelectLanguageLabel");
        var labelHeight = look.Measure(label, width, look.Text).Height;
        Windows.Control("STATIC", label, Win32.SsNoPrefix, 0, margin, look.Px(18), width, labelHeight, Window, 0, look.Text);

        list = Windows.Control("COMBOBOX", "", Win32.WsTabStop | Win32.WsVScroll | Win32.CbsDropDownList | Win32.CbsHasStrings, 0,
            margin, look.Px(18) + labelHeight + look.Px(10), width, look.Px(240), Window, IdList, look.Text);
        foreach (var language in languages) Win32.SendMessage(list, Win32.CbAddString, 0, language.Options.Name);
        Win32.SendMessage(list, Win32.CbSetCurSel, selected, 0);

        var top = look.Px(ClientHeight - Margin - ButtonHeight);
        var cancelWidth = Room(own.Message("ButtonCancel"));
        var okWidth = Room(own.Message("ButtonOK"));
        var cancelLeft = look.Px(ClientWidth) - margin - cancelWidth;
        Windows.Control("BUTTON", own.Message("ButtonOK"), Win32.WsTabStop | Win32.BsDefPushButton, 0,
            cancelLeft - look.Px(10) - okWidth, top, okWidth, look.Px(ButtonHeight), Window, Win32.IdOk, look.Text);
        Windows.Control("BUTTON", own.Message("ButtonCancel"), Win32.WsTabStop | Win32.BsPushButton, 0,
            cancelLeft, top, cancelWidth, look.Px(ButtonHeight), Window, Win32.IdCancel, look.Text);

        Win32.SendMessage(Window, Win32.WmSetIcon, 1, Windows.Icon(look.Px(32)));
        Win32.SendMessage(Window, Win32.WmSetIcon, 0, Windows.Icon(look.Px(16)));
        Win32.SetFocus(list);
        Win32.RedrawWindow(Window, 0, 0, Win32.RdwInvalidate | Win32.RdwErase | Win32.RdwAllChildren);
    }

    /// <summary>Shows the dialog and stays until it is answered.  Null when it was cancelled.</summary>
    public Language? Ask()
    {
        Win32.ShowWindow(Window, Win32.SwShow);
        Win32.SetForegroundWindow(Window);
        Win32.SetFocus(list);
        Windows.Run(Window);
        return chosen;
    }

    public void Close()
    {
        Win32.DestroyWindow(Window);
        look.Dispose();
    }

    private int Room(string text) =>
        Math.Max(look.Px(ButtonWidth), look.Measure(text, 10000, look.Text, keys: true).Width + look.Px(28));

    public nint? Handle(nint window, uint message, nint wParam, nint lParam)
    {
        // The first messages come while the window is being made, before there is anything to draw with.
        if (look is null) return null;

        switch (message)
        {
            case Win32.WmCommand when Windows.HighWord(wParam) == Win32.BnClicked && Windows.LowWord(wParam) == Win32.IdOk:
                var index = (int)Win32.SendMessage(list, Win32.CbGetCurSel, 0, 0);
                chosen = index >= 0 && index < languages.Count ? languages[index] : languages[0];
                Win32.DestroyWindow(window);
                return 0;

            case Win32.WmCommand when Windows.HighWord(wParam) == Win32.BnClicked && Windows.LowWord(wParam) == Win32.IdCancel:
            case Win32.WmClose:
                Win32.DestroyWindow(window);
                return 0;

            case Win32.WmDestroy:
                Win32.PostQuitMessage(0);
                return 0;

            case Win32.WmEraseBackground:
                Win32.Rect all;
                Win32.GetClientRect(window, &all);
                Win32.FillRect(wParam, &all, Win32.GetSysColorBrush(Win32.ColourWindow));
                return 1;

            case Win32.WmControlColourStatic or Win32.WmControlColourButton:
                Win32.SetTextColor(wParam, Win32.GetSysColor(Win32.ColourWindowText));
                Win32.SetBkColor(wParam, Win32.GetSysColor(Win32.ColourWindow));
                return Win32.GetSysColorBrush(Win32.ColourWindow);

            case Win32.DmGetDefaultId:
                return (Win32.DcHasDefaultId << 16) | Win32.IdOk;

            case Win32.WmSetFocus:
                if (list != 0) Win32.SetFocus(list);
                return 0;

            // Moved to a monitor with other scaling: sized for it where Windows puts it, and built again.
            case Win32.WmDpiChanged when !fixedScale:
                var suggested = (Win32.Rect*)lParam;
                look.Dispose();
                look = new Look((uint)Windows.LowWord(wParam), own.Options);
                Place(centre: false, suggested->Left, suggested->Top);
                Build();
                return 0;

            default:
                return null;
        }
    }
}
