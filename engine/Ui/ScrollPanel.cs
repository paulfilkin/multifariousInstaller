namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// A panel on a page that holds labels and tick boxes one under another, and scrolls when they don't fit: the tasks
/// of the Select Additional Tasks page (TDD 5.1).  The tick boxes are Windows' own, so Tab reaches each, Space ticks
/// it and a screen reader reads it; the panel scrolls to the one that has the keyboard.
/// </summary>
internal sealed unsafe class ScrollPanel : IWindowProcedure
{
    private readonly Look look;
    private readonly nint owner;
    private readonly int width;
    private readonly int height;
    private int next;
    private int position;

    public ScrollPanel(nint owner, Look look, int x, int y, int width, int height)
    {
        this.owner = owner;
        this.look = look;
        this.height = height;

        // Room is kept for the scroll bar whether or not it is needed, so no text wraps differently when it comes.
        this.width = width - look.Px(20);
        Window = Windows.Create(this, Windows.PanelClass, "", Win32.WsChild | Win32.WsVisible | Win32.WsClipChildren,
            Win32.WsExControlParent, x, y, width, height, owner);
    }

    public nint Window { get; }

    /// <summary>A line of text above the tick boxes it describes.</summary>
    public void Label(string text)
    {
        if (next > 0) next += look.Px(6);

        var size = look.Measure(text, width, look.Text);
        Windows.Control("STATIC", text, Win32.SsNoPrefix, 0, 0, next, width, size.Height, Window, 0, look.Text);
        next += size.Height + look.Px(4);
    }

    /// <summary>The room there is before a label, where what comes next has none.</summary>
    public void Gap() => next += look.Px(6);

    /// <summary>A tick box, whose text can mark a key with <c>&amp;</c> and wraps when it is long.</summary>
    public nint Check(string text, int indent, int id, bool ticked)
    {
        var room = width - indent;
        var size = look.Measure(text, room - look.Px(22), look.Text, keys: true);
        var boxHeight = Math.Max(look.Px(20), size.Height + look.Px(4));
        var style = Win32.WsTabStop | Win32.BsAutoCheckBox | Win32.BsNotify | (size.Height > look.Line ? Win32.BsMultiline | Win32.BsTop : 0);

        var box = Windows.Control("BUTTON", text, style, 0, indent, next, room, boxHeight, Window, id, look.Text);
        Windows.Tick(box, ticked);
        next += boxHeight + look.Px(2);
        return box;
    }

    /// <summary>Call when everything is in: the scroll bar comes if it is needed.</summary>
    public void Done()
    {
        if (next <= height) return;

        var info = new Win32.ScrollInfo
        {
            Size = (uint)sizeof(Win32.ScrollInfo),
            Mask = Win32.SifRange | Win32.SifPage | Win32.SifPos,
            Max = next - 1,
            Page = (uint)height,
        };
        Win32.SetScrollInfo(Window, Win32.SbVert, &info, true);
    }

    public nint? Handle(nint window, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            case Win32.WmEraseBackground:
                Win32.Rect all;
                Win32.GetClientRect(window, &all);
                Win32.FillRect(wParam, &all, Win32.GetSysColorBrush(Win32.ColourWindow));
                return 1;

            // The window the panel is in has the colours.
            case Win32.WmControlColourStatic or Win32.WmControlColourButton:
                return Win32.SendMessage(owner, message, wParam, lParam);

            case Win32.WmCommand when Windows.HighWord(wParam) == Win32.BnSetFocus:
                Reveal(lParam);
                return 0;

            case Win32.WmVScroll:
                Scroll(Windows.LowWord(wParam));
                return 0;

            case Win32.WmMouseWheel:
                ScrollTo(position - (short)Windows.HighWord(wParam) * look.Px(40) / 120);
                return 0;

            default:
                return null;
        }
    }

    private void Scroll(int request)
    {
        var info = new Win32.ScrollInfo { Size = (uint)sizeof(Win32.ScrollInfo), Mask = Win32.SifTrackPos };
        Win32.GetScrollInfo(Window, Win32.SbVert, &info);

        ScrollTo(request switch
        {
            Win32.SbLineUp => position - look.Px(20),
            Win32.SbLineDown => position + look.Px(20),
            Win32.SbPageUp => position - height,
            Win32.SbPageDown => position + height,
            Win32.SbTop => 0,
            Win32.SbBottom => next,
            Win32.SbThumbTrack => info.TrackPosition,
            _ => position,
        });
    }

    private void ScrollTo(int wanted)
    {
        var to = Math.Clamp(wanted, 0, Math.Max(0, next - height));
        if (to == position) return;

        Win32.ScrollWindowEx(Window, 0, position - to, 0, 0, 0, 0, Win32.SwScrollChildren | Win32.SwInvalidate | Win32.SwErase);
        position = to;

        var info = new Win32.ScrollInfo { Size = (uint)sizeof(Win32.ScrollInfo), Mask = Win32.SifPos, Position = position };
        Win32.SetScrollInfo(Window, Win32.SbVert, &info, true);
    }

    /// <summary>Scrolls so that the control that has the keyboard is in sight.</summary>
    private void Reveal(nint control)
    {
        Win32.Rect rect;
        Win32.GetWindowRect(control, &rect);
        Win32.MapWindowPoints(0, Window, &rect, 2);

        var top = Math.Min(rect.Top, rect.Bottom);
        var bottom = Math.Max(rect.Top, rect.Bottom);
        if (top < 0) ScrollTo(position + top);
        else if (bottom > height) ScrollTo(position + bottom - height);
    }
}
