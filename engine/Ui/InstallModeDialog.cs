using MultifariousInstaller.Setup.Messages;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// The question of who to install for (TDD 5.4), where the script allows it
/// (<c>PrivilegesRequiredOverridesAllowed=dialog</c>): a heading, a sentence naming the application, a button for
/// each way with the recommended one first, and Cancel, as an installer Inno Setup made has them (checked 1 January
/// 2027).  Every text is the language's.  The button that installs for all users carries Windows' shield where
/// setup will have to ask for administrator rights.  Moved to a monitor with other scaling it is sized and built
/// again for it, as the language dialog is.
/// </summary>
internal sealed unsafe class InstallModeDialog : IWindowProcedure
{
    // Sizes for a monitor at 100 %.
    private const int ClientWidth = 460, Margin = 20, ButtonWidth = 88, ButtonHeight = 28, ChoiceHeight = 36;

    private const int IdRecommended = 100, IdOther = 101;

    private const uint Style = Win32.WsCaption | Win32.WsSysMenu | Win32.WsClipChildren;

    private readonly Language language;
    private readonly string instruction, text, first, second;
    private readonly bool recommended, shield;
    private readonly uint extended;
    private readonly bool fixedScale;

    private Look look;
    private nint firstButton;
    private int instructionHeight, textHeight, firstHeight, secondHeight;
    private bool? chosen;

    /// <param name="appName">The application's name, for the sentence.</param>
    /// <param name="recommended">The recommended way, which is the script's own: true for all users.</param>
    /// <param name="elevates">Installing for all users will have Windows ask for administrator rights.</param>
    /// <param name="scale">A scale in per cent to draw at whatever the monitor's, for the check pictures.</param>
    public InstallModeDialog(Language language, string appName, bool recommended, bool elevates, int? scale = null)
    {
        this.language = language;
        this.recommended = recommended;
        shield = elevates;
        fixedScale = scale is not null;

        instruction = language.Message("PrivilegesRequiredOverrideInstruction");
        text = language.Message(recommended ? "PrivilegesRequiredOverrideText1" : "PrivilegesRequiredOverrideText2", appName);
        first = language.Message(recommended ? "PrivilegesRequiredOverrideAllUsersRecommended" : "PrivilegesRequiredOverrideCurrentUserRecommended");
        second = language.Message(recommended ? "PrivilegesRequiredOverrideCurrentUser" : "PrivilegesRequiredOverrideAllUsers");

        extended = Win32.WsExControlParent | Win32.WsExDialogModalFrame | (language.Options.RightToLeft ? Win32.WsExLayoutRtl : 0);
        look = null!;
        Window = Windows.Create(this, Windows.TopClass, language.Message("PrivilegesRequiredOverrideTitle"), Style, extended,
            Win32.CwUseDefault, 0, 200, 200, 0);
        look = new Look(scale is { } percent ? (uint)(96 * percent / 100) : Win32.GetDpiForWindow(Window), language.Options);

        Place(centre: true, 0, 0);
        Build();
    }

    public nint Window { get; }

    private int Width => look.Px(ClientWidth) - 2 * look.Px(Margin);

    /// <summary>Sizes the window for the look and its texts, in the middle of its monitor or at the place given.</summary>
    private void Place(bool centre, int x, int y)
    {
        instructionHeight = look.Measure(instruction, Width, look.Heading).Height;
        textHeight = look.Measure(text, Width, look.Text).Height;
        firstHeight = Room(first);
        secondHeight = Room(second);
        var height = look.Px(18) + instructionHeight + look.Px(8) + textHeight + look.Px(16) + firstHeight + look.Px(8) + secondHeight +
                     look.Px(18) + look.Px(ButtonHeight) + look.Px(Margin);

        var rect = new Win32.Rect { Right = look.Px(ClientWidth), Bottom = height };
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

    /// <summary>The height a way's button needs: its text can take more than one line in another language.</summary>
    private int Room(string choice) =>
        Math.Max(look.Px(ChoiceHeight), look.Measure(choice, Width - look.Px(48), look.Text, keys: true).Height + look.Px(16));

    /// <summary>Everything in the window, for the look: made when the window is, and again for another scale.</summary>
    private void Build()
    {
        var child = Win32.GetWindow(Window, Win32.GwChild);
        while (child != 0)
        {
            var after = Win32.GetWindow(child, Win32.GwNext);
            Win32.DestroyWindow(child);
            child = after;
        }

        var margin = look.Px(Margin);
        var y = look.Px(18);
        Windows.Control("STATIC", instruction, Win32.SsNoPrefix, 0, margin, y, Width, instructionHeight, Window, 0, look.Heading);
        y += instructionHeight + look.Px(8);
        Windows.Control("STATIC", text, Win32.SsNoPrefix, 0, margin, y, Width, textHeight, Window, 0, look.Text);
        y += textHeight + look.Px(16);

        firstButton = Windows.Control("BUTTON", first, Win32.WsTabStop | Win32.BsDefPushButton | Win32.BsMultiline, 0,
            margin, y, Width, firstHeight, Window, IdRecommended, look.Text);
        y += firstHeight + look.Px(8);
        var secondButton = Windows.Control("BUTTON", second, Win32.WsTabStop | Win32.BsPushButton | Win32.BsMultiline, 0,
            margin, y, Width, secondHeight, Window, IdOther, look.Text);
        y += secondHeight + look.Px(18);

        // Windows' own mark for a button that leads to its question about administrator rights.
        if (shield) Win32.SendMessage(recommended ? firstButton : secondButton, Win32.BcmSetShield, 0, 1);

        var cancel = language.Message("ButtonCancel");
        var cancelWidth = Math.Max(look.Px(ButtonWidth), look.Measure(cancel, 10000, look.Text, keys: true).Width + look.Px(28));
        Windows.Control("BUTTON", cancel, Win32.WsTabStop | Win32.BsPushButton, 0,
            look.Px(ClientWidth) - margin - cancelWidth, y, cancelWidth, look.Px(ButtonHeight), Window, Win32.IdCancel, look.Text);

        Win32.SendMessage(Window, Win32.WmSetIcon, 1, Windows.Icon(look.Px(32)));
        Win32.SendMessage(Window, Win32.WmSetIcon, 0, Windows.Icon(look.Px(16)));
        Win32.SetFocus(firstButton);
        Win32.RedrawWindow(Window, 0, 0, Win32.RdwInvalidate | Win32.RdwErase | Win32.RdwAllChildren);
    }

    /// <summary>Shows the question and stays until it is answered.</summary>
    /// <returns>True for all users, false for the person running setup; null when it was cancelled.</returns>
    public bool? Ask()
    {
        Win32.ShowWindow(Window, Win32.SwShow);
        Win32.SetForegroundWindow(Window);
        Win32.SetFocus(firstButton);
        Windows.Run(Window);
        return chosen;
    }

    public void Close()
    {
        Win32.DestroyWindow(Window);
        look.Dispose();
    }

    public nint? Handle(nint window, uint message, nint wParam, nint lParam)
    {
        // The first messages come while the window is being made, before there is anything to draw with.
        if (look is null) return null;

        switch (message)
        {
            case Win32.WmCommand when Windows.HighWord(wParam) == Win32.BnClicked && Windows.LowWord(wParam) is IdRecommended or IdOther:
                chosen = Windows.LowWord(wParam) == IdRecommended ? recommended : !recommended;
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
                return (Win32.DcHasDefaultId << 16) | IdRecommended;

            case Win32.WmSetFocus:
                if (firstButton != 0) Win32.SetFocus(firstButton);
                return 0;

            // Moved to a monitor with other scaling: sized for it where Windows puts it, and built again.
            case Win32.WmDpiChanged when !fixedScale:
                var suggested = (Win32.Rect*)lParam;
                look.Dispose();
                look = new Look((uint)Windows.LowWord(wParam), language.Options);
                Place(centre: false, suggested->Left, suggested->Top);
                Build();
                return 0;

            default:
                return null;
        }
    }
}
