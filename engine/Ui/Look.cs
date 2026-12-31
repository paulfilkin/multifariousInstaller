using System.Globalization;
using MultifariousInstaller.Setup.Messages;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// How the wizard looks at one scale (TDD 5.1): its fonts, the header's colours, and sizes worked out from the
/// monitor's dots per inch.  A new one is made when the window moves to a monitor with another scale.
/// </summary>
internal sealed unsafe class Look : IDisposable
{
    /// <summary>The font when the language's <c>[LangOptions]</c> names none: Windows' own for its interface.</summary>
    private const string Face = "Segoe UI";

    private const int Points = 9;

    // The application's palette (Ui\Themes\Light.xaml): the top bar, its text and its quieter text, as Windows
    // writes a colour, blue first.
    private const uint TopBar = 0x00222313, TopBarText = 0x00EDEEE6, TopBarMuted = 0x00AEB19D;

    private readonly nint ownBrush;

    public Look(uint dpi, LanguageOptions options)
    {
        Dpi = dpi;

        var face = options.Fonts.TryGetValue("DialogFontName", out var named) && named.Length > 0 ? named : Face;
        var points = options.Fonts.TryGetValue("DialogFontSize", out var size) &&
                     int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out var given) && given is >= 6 and <= 24
            ? given
            : Points;
        Text = Font(face, points, bold: false);
        Bold = Font(face, points, bold: true);
        Heading = Font(face, points + 2, bold: true);
        Line = Measure("Ag", 10000, Text).Height;

        // With a contrast theme on, the header takes Windows' colours like everything else.
        var contrast = new Win32.HighContrast { Size = (uint)sizeof(Win32.HighContrast) };
        Contrast = Win32.SystemParametersInfo(Win32.SpiGetHighContrast, contrast.Size, &contrast, 0) &&
                   (contrast.Flags & Win32.HighContrastOn) != 0;
        if (Contrast)
        {
            HeaderBack = Win32.GetSysColor(Win32.ColourWindow);
            HeaderText = HeaderMuted = Win32.GetSysColor(Win32.ColourWindowText);
            HeaderBrush = Win32.GetSysColorBrush(Win32.ColourWindow);
        }
        else
        {
            HeaderBack = TopBar;
            HeaderText = TopBarText;
            HeaderMuted = TopBarMuted;
            HeaderBrush = ownBrush = Win32.CreateSolidBrush(TopBar);
        }
    }

    public uint Dpi { get; }

    /// <summary>The font of the pages' text, its bold, and the larger bold of the header's title.</summary>
    public nint Text { get; }

    public nint Bold { get; }

    public nint Heading { get; }

    /// <summary>The height of one line of the pages' text.</summary>
    public int Line { get; }

    public bool Contrast { get; }

    public uint HeaderBack { get; }

    public uint HeaderText { get; }

    public uint HeaderMuted { get; }

    public nint HeaderBrush { get; }

    /// <summary>A size given for a monitor at 100 %, in this look's pixels.</summary>
    public int Px(int size) => (int)((long)size * Dpi / 96);

    /// <summary>The room a text takes in a font when it wraps at a width.</summary>
    /// <param name="keys">The text marks keys with <c>&amp;</c>, which take no room.</param>
    public (int Width, int Height) Measure(string text, int width, nint font, bool keys = false)
    {
        if (text.Length == 0) return (0, Line);

        var dc = Win32.GetDC(0);
        var before = Win32.SelectObject(dc, font);
        var rect = new Win32.Rect { Right = Math.Max(1, width) };
        Win32.DrawText(dc, text, text.Length, &rect, Win32.DtCalcRect | Win32.DtWordBreak | (keys ? 0 : Win32.DtNoPrefix));
        Win32.SelectObject(dc, before);
        Win32.ReleaseDC(0, dc);
        return (rect.Width, rect.Height);
    }

    public void Dispose()
    {
        Win32.DeleteObject(Text);
        Win32.DeleteObject(Bold);
        Win32.DeleteObject(Heading);
        if (ownBrush != 0) Win32.DeleteObject(ownBrush);
    }

    private nint Font(string face, int points, bool bold) =>
        Win32.CreateFont(-(int)((long)points * Dpi / 72), 0, 0, 0, bold ? 700 : 400, 0, 0, 0, 1, 0, 0, 5, 0, face);
}
