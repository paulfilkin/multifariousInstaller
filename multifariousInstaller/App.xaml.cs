using System.Globalization;
using System.Windows;
using MultifariousInstaller.Core;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Ui;

namespace MultifariousInstaller;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var args = CommandLine.Parse(e.Args);

        // --check: the program checks itself and what is beside it, and shows nothing, a message box included.
        if (args.Check)
        {
            Log.Enabled = false;
            Shutdown(SelfCheck.Run());
            return;
        }

        // The accessibility report runs like a screenshot, writing its file instead of a picture.
        var output = args.Screenshot ?? args.Report;
        var screenshot = output is not null;

        // --settings file: the preferences are read from and written to that file, not the person's own (TDD 9.2).
        if (args.Settings is { } file) AppSettings.FilePath = Path.GetFullPath(file);

        // Screenshot mode reads and writes nothing: no settings, no log.
        Log.Enabled = !screenshot;
        Log.Prune();
        Log.Info($"multifariousInstaller {MultifariousInstaller.MainWindow.Version} starting.");

        DispatcherUnhandledException += (_, ex) =>
        {
            ex.Handled = true;
            if (screenshot)
            {
                // Keep going: one failed redraw must not stop the picture being taken.
                File.WriteAllText(Path.GetFullPath(output!) + ".error.txt", ex.Exception.ToString());
                return;
            }
            Log.Error("Unhandled exception.", ex.Exception);
            Report(ex.Exception);
        };

        try
        {
            var settings = screenshot ? new AppSettings { ReadOnly = true } : AppSettings.Load();
            // The language first: it decides the strings and the direction of every window made after it.
            LanguageManager.Apply(args.Language ?? settings.Language);
            ThemeManager.Apply(args.Theme ?? settings.Theme);
            // The keyboard shortcuts, before any window shows them (TDD 8.4).
            Shortcuts.Load(settings.Shortcuts);

            var window = new MainWindow(settings)
            {
                Engine = args.Engine is { } engine ? Path.GetFullPath(engine) : null,
                SettingsFile = args.Settings is { } named ? Path.GetFullPath(named) : null,
            };
            MainWindow = window;
            if (args.Zoom is { } zoom) window.ShowZoom(zoom);
            // A script named on the command line opens in the window (TDD 8.5), at a line when one is named.
            if (args.Files.Count > 0)
            {
                window.OpenAtStart(args.Files[0]);
                if (args.Line is { } line) window.GoToLineAtStart(line);
            }

            // A check of the About window pictures it in place of the main one, which is made and never shown.
            if (screenshot && args.Show == "about")
            {
                var about = new AboutWindow();
                ScreenshotRunner.Prepare(about, output!, args.Width, args.Height, args.Scale, report: args.Report is not null, dialog: "About window");
                about.Show();
                return;
            }

            // And one of a message box: the question asked about unsaved changes, for a script with no name yet.
            if (screenshot && args.Show == "message")
            {
                var box = MessageDialog.Make(null, string.Format(Strings.Script_SaveQuestion, Strings.Script_Untitled), Strings.App_Name,
                    [(MessageBoxResult.Yes, Strings.Script_Save), (MessageBoxResult.No, Strings.Script_DontSave), (MessageBoxResult.Cancel, Strings.Common_Cancel)],
                    MessageBoxImage.Question, MessageBoxResult.Yes);
                ScreenshotRunner.Prepare(box, output!, args.Width, args.Height, args.Scale, report: args.Report is not null, dialog: "Message box");
                box.Show();
                return;
            }

            if (args.Show is { } show) window.ShowForCheck(show);
            if (screenshot)
            {
                window.HideVersion();
                ScreenshotRunner.Prepare(window, output!, args.Width, args.Height, args.Scale, report: args.Report is not null);
            }
            window.Show();
        }
        catch (Exception ex)
        {
            // The program can't start: write why, and end with a failing exit code.
            if (screenshot) File.WriteAllText(Path.GetFullPath(output!) + ".error.txt", ex.ToString());
            else
            {
                Log.Error("Start-up failed.", ex);
                Report(ex);
            }
            Shutdown(1);
        }
    }

    /// <summary>Tells the person about an unexpected error; the details are in the log.</summary>
    private static void Report(Exception error)
    {
        var text = string.Format(Strings.Error_Unexpected, error.Message);
        try
        {
            MessageDialog.Show(null, text, Strings.App_Name, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
        }
        catch (Exception)
        {
            // Too early or too broken for the program's own box (no theme yet): Windows' one.
            MessageBox.Show(text, Strings.App_Name, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);
        }
    }
}

/// <summary>
/// The command line (TDD 9.2).  A script to open, and the switches the checks use:
/// <c>--screenshot file.png</c> and <c>--a11y-report file.txt</c> (run without settings or log, write the file, exit),
/// <c>--size 1280x820</c> and <c>--scale 2</c> for the picture, <c>--theme light|dark|system</c>,
/// <c>--high-contrast</c>, <c>--language code</c>, <c>--zoom 125</c>, and <c>--settings file</c>.  Besides them,
/// <c>--engine file</c> names the setup engine for a build that has none beside it, and <c>--line 12</c> the line to
/// go to in the script named.  <c>--check</c> is for the release: the published program checks itself and ends.
/// </summary>
public sealed record CommandLine
{
    public string? Screenshot { get; init; }
    public string? Report { get; init; }
    public int Width { get; init; } = 1280;
    public int Height { get; init; } = 820;
    public double? Scale { get; init; }
    public ThemeChoice? Theme { get; init; }
    public string? Language { get; init; }

    /// <summary>The zoom as a factor (1.25 for <c>--zoom 125</c>).</summary>
    public double? Zoom { get; init; }

    /// <summary>The settings file to use in place of the person's own.</summary>
    public string? Settings { get; init; }

    /// <summary>What a check picture or report shows besides the window as it opens (TDD 9.2): <c>layer</c>,
    /// <c>find</c>, <c>replace</c>, <c>goto</c>, <c>compile</c> or <c>error</c>; or <c>about</c>, for the About window
    /// in place of the main one, or <c>message</c>, for a message box in its place.</summary>
    public string? Show { get; init; }

    /// <summary>The setup engine to compile with (<c>--engine file</c>), for a build that has none beside it.</summary>
    public string? Engine { get; init; }

    /// <summary>The line to go to in the script named (<c>--line 12</c>), counted from 1.</summary>
    public int? Line { get; init; }

    /// <summary>The program checks itself and ends (<see cref="SelfCheck"/>).</summary>
    public bool Check { get; init; }

    /// <summary>Scripts named on the command line.</summary>
    public IReadOnlyList<string> Files { get; init; } = [];

    public static CommandLine Parse(string[] a)
    {
        var files = new List<string>();
        string? screenshot = null, report = null, language = null, settings = null, show = null, engine = null;
        int? line = null;
        int width = 1280, height = 820;
        double? scale = null, zoom = null;
        ThemeChoice? theme = null;
        var check = false;
        for (var i = 0; i < a.Length; i++)
        {
            var next = i + 1 < a.Length ? a[i + 1] : null;
            switch (a[i])
            {
                case "--screenshot" when next is not null: screenshot = a[++i]; break;
                case "--a11y-report" when next is not null: report = a[++i]; break;
                case "--settings" when next is not null: settings = a[++i]; break;
                case "--show" when next is not null: show = a[++i].ToLowerInvariant(); break;
                case "--engine" when next is not null: engine = a[++i]; break;
                case "--line" when next is not null && int.TryParse(next, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n >= 1:
                    line = n; i++; break;
                case "--check": check = true; break;
                case "--high-contrast": ThemeManager.ForceHighContrast = true; break;
                case "--language" when next is not null: language = a[++i]; break;
                case "--zoom" when next is not null && double.TryParse(next.TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out var z) && z is >= 50 and <= 300:
                    zoom = z / 100; i++; break;
                case "--theme" when next is not null && Enum.TryParse<ThemeChoice>(next, true, out var t) && !int.TryParse(next, out _): theme = t; i++; break;
                case "--scale" when next is not null && double.TryParse(next, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s is >= 0.5 and <= 4:
                    scale = s; i++; break;
                case "--size" when next is not null:
                    var parts = next.Split('x');
                    if (parts.Length == 2 && int.TryParse(parts[0], out var w) && int.TryParse(parts[1], out var h)) (width, height) = (w, h);
                    i++;
                    break;
                default:
                    if (!a[i].StartsWith("--", StringComparison.Ordinal)) files.Add(a[i]);
                    break;
            }
        }
        return new CommandLine { Screenshot = screenshot, Report = report, Width = width, Height = height, Scale = scale, Theme = theme, Language = language, Zoom = zoom, Settings = settings, Show = show, Engine = engine, Line = line, Check = check, Files = files };
    }
}
