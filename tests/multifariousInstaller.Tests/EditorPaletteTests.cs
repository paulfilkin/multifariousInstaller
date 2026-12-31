using System.Globalization;
using System.Xml.Linq;
using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Tests;

/// <summary>
/// The editor's colours in the application's palettes (TDD 8.1 and 8.5), read from the palette files themselves,
/// which are copied beside the tests: a colour for every kind of run in each palette, and each one readable on the
/// editor's background.
/// </summary>
public class EditorPaletteTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>What WCAG asks of text against its background (1.4.3).</summary>
    private const double Readable = 4.5;

    /// <summary>A palette's brushes by key, each with its colour as the file gives it.</summary>
    private static Dictionary<string, string> Palette(string name)
    {
        var file = Path.Combine(AppContext.BaseDirectory, "Palettes", name + ".xaml");
        return XDocument.Load(file).Root!.Elements()
            .Where(e => e.Name.LocalName == "SolidColorBrush")
            .ToDictionary(e => e.Attribute(Xaml + "Key")!.Value, e => e.Attribute("Color")!.Value);
    }

    /// <summary>The palette's key for a kind of run, as the editor asks for it.</summary>
    private static string Key(ColourKind kind) => "Code" + kind;

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    [InlineData("HighContrast")]
    public void EveryPalette_HasAColourForEveryKindOfRun_AndNoOther(string name)
    {
        var keys = Palette(name).Keys.Where(k => k.StartsWith("Code", StringComparison.Ordinal));

        Assert.Equal(Enum.GetValues<ColourKind>().Select(Key).Order(), keys.Order());
    }

    public static TheoryData<string, ColourKind> Colours()
    {
        var data = new TheoryData<string, ColourKind>();
        foreach (var name in new[] { "Light", "Dark" })
        foreach (var kind in Enum.GetValues<ColourKind>())
            data.Add(name, kind);
        return data;
    }

    [Theory]
    [MemberData(nameof(Colours))]
    public void EveryColour_IsReadableOnTheEditorsBackground(string name, ColourKind kind)
    {
        var palette = Palette(name);

        var contrast = Contrast(palette[Key(kind)], palette["Surface"]);

        Assert.True(contrast >= Readable, $"{name}: {Key(kind)} is {contrast:F2}:1 on Surface");
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void PlainTextAndLineNumbers_AreReadableToo(string name)
    {
        var palette = Palette(name);

        Assert.True(Contrast(palette["Ink"], palette["Surface"]) >= Readable);
        // The line numbers, on the strip beside the text.
        Assert.True(Contrast(palette["Muted"], palette["SurfaceAlt"]) >= Readable);
    }

    [Theory]
    [InlineData("Light")]
    [InlineData("Dark")]
    public void AMatchTheFindBarFound_IsReadable_AndItsPointerIsSeen(string name)
    {
        var palette = Palette(name);

        // The match's characters on its fill.
        Assert.True(Contrast(palette["OnHighlight"], palette["Highlight"]) >= Readable);
        // The fill on the editor's background, and the pointer on the strip of line numbers: what WCAG asks of a
        // graphic (1.4.11).
        Assert.True(Contrast(palette["Highlight"], palette["Surface"]) >= 3);
        Assert.True(Contrast(palette["Highlight"], palette["SurfaceAlt"]) >= 3);
    }

    [Fact]
    public void AHighContrastPalette_TakesItsColoursFromWindows()
    {
        var palette = Palette("HighContrast");

        Assert.All(Enum.GetValues<ColourKind>(), kind => Assert.StartsWith("{x:Static SystemColors.", palette[Key(kind)]));
    }

    private static double Contrast(string a, string b)
    {
        var (lighter, darker) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>WCAG's relative luminance of a colour written #RRGGBB.</summary>
    private static double Luminance(string colour)
    {
        Assert.Matches("^#[0-9A-Fa-f]{6}$", colour);
        double Channel(int at)
        {
            var value = int.Parse(colour.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(1) + 0.7152 * Channel(3) + 0.0722 * Channel(5);
    }
}
