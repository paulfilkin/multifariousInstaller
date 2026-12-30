using System.ComponentModel;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Ui;

namespace MultifariousInstaller;

/// <summary>The main window (TDD 8.5): the top bar, the script editor and compiler output, and the status bar.</summary>
public partial class MainWindow : Window
{
    private readonly AppSettings _settings;

    /// <summary>The program's version, as the project file gives it ("0.1.0").</summary>
    public static string Version { get; } =
        typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";

    public MainWindow(AppSettings settings)
    {
        _settings = settings;
        InitializeComponent();
        ThemeManager.ApplyTitleBar(this);
        LanguageManager.Prepare(this);

        VersionText.Text = string.Format(Strings.Status_Version, Version);
        StatusLeft.Text = Strings.Status_Ready;
        Host.Content = UiKit.EmptyState("Script", Strings.Start_Title, Strings.Start_Text);

        RestorePlacement();
        // The window fits the monitor it is on, after a move to one with other scaling and at start-up.
        // Screenshot mode places and sizes the window itself.
        if (!settings.ReadOnly) WindowFit.Attach(this, MinWidth, MinHeight);

        // Zoom (TDD 8.3): the area below the top bar, at the level saved; Ctrl+wheel over it changes the level.
        Body.LayoutTransform = Ui.Zoom.Transform;
        // Windows' text size multiplies into it unless the setting turns that off.
        Ui.Zoom.FollowTextSize = settings.FollowTextSize;
        ShowZoom(settings.Zoom);
        // The zoom keys in other windows (About) save the level as they do here.
        Ui.Zoom.Change = SetZoom;
        PreviewKeyDown += (_, e) =>
        {
            if (Ui.Zoom.FromKey(e) is not { } level) return;
            SetZoom(level);
            e.Handled = true;
        };
        Body.PreviewMouseWheel += (_, e) =>
        {
            if (Ui.Zoom.FromWheel(e) is not { } level) return;
            SetZoom(level);
            e.Handled = true;
        };
    }

    /// <summary>The status bar's text, which screen readers read out when it changes.</summary>
    public void SetStatus(string text) => StatusLeft.Text = text;

    /// <summary>Check pictures leave the version out, so they don't date.</summary>
    public void HideVersion() => VersionText.Visibility = Visibility.Collapsed;

    // ---- zoom (TDD 8.3) ----

    /// <summary>Draws the area below the top bar, and every other window, at a level without saving it.</summary>
    public void ShowZoom(double level) => Ui.Zoom.Set(level);

    /// <summary>Zooms to a level, saves it, and reports it in the status bar.</summary>
    public void SetZoom(double level)
    {
        ShowZoom(level);
        _settings.Zoom = Ui.Zoom.Current;
        _settings.Save();
        SetStatus(string.Format(System.Globalization.CultureInfo.CurrentCulture, Strings.Zoom_Level, Ui.Zoom.Current));
    }

    // ---- menu ----

    /// <summary>The menu: About and Exit, until there are commands for scripts (TDD 8.5).</summary>
    private void OnMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MenuButton, Placement = PlacementMode.Bottom };

        var about = new MenuItem { Header = Strings.Menu_About, Icon = UiKit.Icon("Info", 16) };
        about.Click += (_, _) => new AboutWindow { Owner = this }.ShowDialog();
        menu.Items.Add(about);
        menu.Items.Add(new Separator());

        var exit = new MenuItem { Header = Strings.Menu_Exit };
        exit.Click += (_, _) => Close();
        menu.Items.Add(exit);

        menu.IsOpen = true;
    }

    // ---- window placement ----

    private void RestorePlacement()
    {
        if (_settings.ReadOnly) return;
        Width = Math.Max(MinWidth, _settings.WindowWidth);
        Height = Math.Max(MinHeight, _settings.WindowHeight);
        if (!double.IsNaN(_settings.WindowLeft) && !double.IsNaN(_settings.WindowTop) && IsOnScreen(_settings.WindowLeft, _settings.WindowTop))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = _settings.WindowLeft;
            Top = _settings.WindowTop;
        }
        if (_settings.WindowMaximised) WindowState = WindowState.Maximized;
    }

    /// <summary>True when the window's top-left corner would land on the visible desktop (a monitor may have gone).</summary>
    private static bool IsOnScreen(double left, double top) =>
        left >= SystemParameters.VirtualScreenLeft - 40 && top >= SystemParameters.VirtualScreenTop - 10
        && left < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth - 100
        && top < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight - 60;

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        // A maximised window Windows has no restored size for gives empty bounds, whose numbers are infinite: the last
        // real position and size are kept instead.
        if (!bounds.IsEmpty && double.IsFinite(bounds.Left) && double.IsFinite(bounds.Top) && double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height))
        {
            _settings.WindowLeft = bounds.Left;
            _settings.WindowTop = bounds.Top;
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = bounds.Height;
        }
        _settings.WindowMaximised = WindowState == WindowState.Maximized;
        _settings.Save();
    }
}
