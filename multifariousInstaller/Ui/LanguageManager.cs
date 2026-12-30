using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using MultifariousInstaller.Resources;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The interface language (TDD 8.2).  Set once at start-up, before any window is made.  Only the interface culture
/// changes; dates and numbers keep following Windows' regional settings (<see cref="CultureInfo.CurrentCulture"/> is
/// left alone).  A right-to-left language lays the interface out right to left.
/// </summary>
public static class LanguageManager
{
    /// <summary>
    /// The interface languages, each with its own name for itself.  English is the neutral resources, and the only
    /// one so far: a translation is a Strings.&lt;culture&gt;.resx file and a line here.
    /// </summary>
    public static readonly (string Code, string Name)[] Languages =
    [
        ("en", "English"),
    ];

    /// <summary>The interface culture in use.</summary>
    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en");

    public static bool IsRightToLeft => Culture.TextInfo.IsRightToLeft;

    /// <summary>The interface's flow direction.</summary>
    public static FlowDirection Direction => IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

    /// <summary>
    /// Chooses the interface language: <paramref name="choice"/> (a code from <see cref="Languages"/>), or with none
    /// the Windows display language when the program has it, otherwise English.  Call once, before the first window.
    /// </summary>
    public static void Apply(string? choice)
    {
        Culture = Match(choice) ?? Match(CultureInfo.InstalledUICulture.Name) ?? CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentUICulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
        Strings.Culture = Culture;
    }

    /// <summary>
    /// Gives a window the interface's direction and xml:lang (so Windows' font fallback picks the right glyphs for
    /// Japanese and Chinese).  Every window calls it in its constructor; menus and tooltips take the direction of the
    /// element they belong to.
    /// </summary>
    public static void Prepare(Window window)
    {
        window.FlowDirection = Direction;
        window.Language = XmlLanguage.GetLanguage(Culture.IetfLanguageTag);
        // Digits as Windows formats them (its regional settings), not replaced with the interface language's own.
        System.Windows.Media.NumberSubstitution.SetSubstitution(window, System.Windows.Media.NumberSubstitutionMethod.European);
    }

    /// <summary>The interface language for a culture name: the same language.</summary>
    public static CultureInfo? Match(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        CultureInfo culture;
        try
        {
            culture = CultureInfo.GetCultureInfo(name.Trim());
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
        foreach (var (code, _) in Languages)
        {
            var candidate = CultureInfo.GetCultureInfo(code);
            if (candidate.TwoLetterISOLanguageName == culture.TwoLetterISOLanguageName) return candidate;
        }
        return null;
    }

    /// <summary>
    /// A file path, a web address or script text, which reads left to right in any interface.  Placed at the start of
    /// its row (Left in a mirrored parent is the right-hand side), so it lines up with the text around it.
    /// </summary>
    public static T LeftToRight<T>(this T element) where T : FrameworkElement
    {
        element.FlowDirection = FlowDirection.LeftToRight;
        if (element is TextBlock) element.HorizontalAlignment = HorizontalAlignment.Left;
        return element;
    }
}
