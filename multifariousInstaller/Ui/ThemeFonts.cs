namespace MultifariousInstaller.Ui;

/// <summary>
/// The roles text has (TDD 8.1), each with its family key, family and size, and the size keys of its steps.  No WPF:
/// <c>ThemeManager</c> puts the values in the resources, and styles reach them through DynamicResource.
/// </summary>
public static class ThemeFonts
{
    /// <summary>Segoe UI Variable is the Windows 11 interface face; Segoe UI is there on Windows 10.</summary>
    public const string TextFamily = "Segoe UI Variable Text, Segoe UI", DisplayFamily = "Segoe UI Variable Display, Segoe UI";

    /// <summary>The script editor and the compiler's output: Cascadia comes with Windows 11, Consolas with Windows 10.</summary>
    public const string CodeFamily = "Cascadia Mono, Consolas";

    public sealed record Role(string Name, string FamilyKey, string Family, (string Key, double Size)[] Steps);

    public static readonly Role[] Roles =
    [
        new("interface", "UiFont", TextFamily, [("UiFontSize", 13), ("CaptionSize", 12), ("LabelSize", 11), ("TabSize", 13.5)]),
        new("headings", "DisplayFont", DisplayFamily, [("H1Size", 26), ("H2Size", 18), ("H3Size", 14)]),
        new("code", "CodeFont", CodeFamily, [("CodeSize", 13.5), ("OutputSize", 12.5)]),
    ];
}
