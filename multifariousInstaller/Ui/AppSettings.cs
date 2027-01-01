using System.Text.Json;
using System.Text.Json.Serialization;
using MultifariousInstaller.Core;

namespace MultifariousInstaller.Ui;

/// <summary>
/// A window's place in screen pixels, the one measure every monitor shares, with the scaling of the monitor it was
/// on (1.5 for 150 %): on a monitor whose scaling has changed since, the window keeps its size in scaled units.
/// </summary>
public sealed record SavedPlace(int Left, int Top, int Width, int Height, double Scale);

/// <summary>
/// Preferences, kept in %AppData%\multifariousInstaller\settings.json, or in the file named with <c>--settings</c>
/// (TDD 9.2).
/// </summary>
public sealed class AppSettings
{
    public static readonly string Folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "multifariousInstaller");

    /// <summary>The file read and written; <c>--settings</c> names another, so a check never touches the person's own.</summary>
    public static string FilePath { get; set; } = Path.Combine(Folder, "settings.json");

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    /// <summary>The interface language's code (de, ja, ar…), or null to match Windows' display language.</summary>
    public string? Language { get; set; }

    /// <summary>
    /// The main window's last place when it was neither maximised nor minimised (TDD 8.1); null until first saved.
    /// A file written before this kept the place in WPF's units, under other names: those are read past, and the
    /// window opens where a first run puts it.
    /// </summary>
    public SavedPlace? WindowPlace { get; set; }
    public bool WindowMaximised { get; set; }

    /// <summary>The height of the compiler's output below the editor, before zoom (TDD 8.5).</summary>
    public double OutputHeight { get; set; } = 220;

    /// <summary>Scripts opened recently, most recent first.</summary>
    public List<string> RecentScripts { get; set; } = [];

    /// <summary>The zoom of the area between the top bar and the status bar, as a factor (1.25 for 125 %; TDD 8.3).</summary>
    public double Zoom { get; set; } = Ui.Zoom.Normal;

    /// <summary>Windows' text size multiplies into the zoom (Settings › Accessibility; TDD 8.3).</summary>
    public bool FollowTextSize { get; set; } = true;

    /// <summary>Keyboard shortcuts changed from the defaults, by command id ("" for none; TDD 8.4).</summary>
    public Dictionary<string, string> Shortcuts { get; set; } = [];

    /// <summary>Screenshot mode: settings are neither read nor written.</summary>
    [JsonIgnore]
    public bool ReadOnly { get; set; }

    /// <summary>
    /// How settings.json is written and read.  A number that isn't finite (a position not yet known is NaN) is written as
    /// a name, "NaN", rather than failing the whole save.
    /// </summary>
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        AllowTrailingCommas = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Options) ?? new AppSettings();
        }
        catch (Exception ex)
        {
            // A damaged settings file is replaced with defaults.
            Log.Warn("Settings could not be read and defaults are used: " + ex.Message);
        }
        return new AppSettings();
    }

    public void Save()
    {
        if (ReadOnly) return;
        try
        {
            if (Path.GetDirectoryName(FilePath) is { Length: > 0 } folder) Directory.CreateDirectory(folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex)
        {
            // Preferences are a convenience; failing to save them must not stop the program.
            Log.Warn("Settings could not be saved: " + ex.Message);
        }
    }
}
