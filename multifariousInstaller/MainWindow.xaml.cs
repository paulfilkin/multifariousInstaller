using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Setup.Edit;
using MultifariousInstaller.Ui;

namespace MultifariousInstaller;

/// <summary>The main window (TDD 8.5): the top bar, the script editor and compiler output, and the status bar.</summary>
public partial class MainWindow : Window
{
    /// <summary>How many scripts the menu's Recent list keeps.</summary>
    private const int MostRecent = 10;

    private readonly AppSettings _settings;
    private readonly ScriptEditor _editor = new();
    private readonly FindBar _bar;

    /// <summary>The script's byte-order mark and line ending, which a save keeps (TDD 8.5).</summary>
    private ScriptFile _file = ScriptFile.New();

    /// <summary>The script's file, or null for one not yet saved.</summary>
    private string? _path;

    /// <summary>The text as it was opened or last saved: the script has unsaved changes while the editor's differs.</summary>
    private string _saved = "";

    /// <summary>When the file was last written and how long it was, as it was opened or saved here: a save asks
    /// first when another program has changed it since.</summary>
    private (DateTime Written, long Length)? _stamp;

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

        // The editor, with its bar above it.  The window opens on a script not yet saved, as New leaves it.
        _bar = new FindBar(_editor);
        var view = new DockPanel();
        DockPanel.SetDock(_bar, Dock.Top);
        view.Children.Add(_bar);
        view.Children.Add(_editor);
        Host.Content = view;
        _editor.Changed += ShowScript;
        _editor.CaretMoved += ShowCaret;
        Shortcuts.Show(OpenButton, "Script.Open", Strings.Script_Open);
        Shortcuts.Show(SaveButton, "Script.Save", Strings.Script_Save);
        ShowScript();
        ShowCaret();
        Loaded += (_, _) => _editor.FocusText();

        // A script dragged onto the window opens.  The editor takes a drag of text itself.
        AllowDrop = true;
        PreviewDragOver += OnDragOver;
        PreviewDrop += OnDrop;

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
        // The commands' shortcuts (TDD 8.4), wherever the keyboard is in the window.
        PreviewKeyDown += (_, e) => Shortcuts.Run(e,
        [
            ("Script.New", New),
            ("Script.Open", OpenScript),
            ("Script.Save", () => Save(choosePlace: false)),
            ("Script.SaveAs", () => Save(choosePlace: true)),
            ("Editor.Find", () => _bar.Open(FindMode.Find)),
            ("Editor.Replace", () => _bar.Open(FindMode.Replace)),
            ("Editor.FindNext", _bar.FindNext),
            ("Editor.FindPrevious", _bar.FindPrevious),
            ("Editor.GoToLine", () => _bar.Open(FindMode.GoToLine)),
            ("Window.NextPanel", NextPanel),
        ]);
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

    // ---- the script (TDD 8.5) ----

    /// <summary>The script's name: its file's, or "Untitled" for one not yet saved.</summary>
    private string ScriptTitle => _path is null ? Strings.Script_Untitled : Path.GetFileName(_path);

    private bool HasUnsavedChanges => _editor.Text != _saved;

    /// <summary>Shows the script's name in the top bar and the title bar, marked while it has unsaved changes.</summary>
    private void ShowScript()
    {
        var name = ScriptTitle;
        var changed = HasUnsavedChanges;
        var shown = changed ? string.Format(Strings.Script_Modified, name) : name;
        ScriptName.Text = shown;
        ScriptName.ToolTip = _path;
        // The mark is a shape; a screen reader is given the words.
        AutomationProperties.SetName(ScriptName, changed ? string.Format(Strings.Script_Unsaved, name) : name);
        Title = string.Format(Strings.Window_Title, shown, Strings.App_Name);
    }

    private void ShowCaret()
    {
        var (line, column) = _editor.Caret;
        CaretText.Text = string.Format(CultureInfo.CurrentCulture, Strings.Status_Caret, line, column);
    }

    /// <summary>Puts a script in the editor in place of the one there.</summary>
    private void Take(ScriptFile file, string? path)
    {
        _file = file;
        _path = path;
        _stamp = path is null ? null : Stamp(path);
        _saved = file.Text;
        _editor.Load(file.Text);
        _saved = _editor.Text;
        ShowScript();
        ShowCaret();
    }

    /// <summary>When a file was last written and how long it is; null for one that isn't there or can't be asked.</summary>
    private static (DateTime, long)? Stamp(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? (info.LastWriteTimeUtc, info.Length) : null;
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            return null;
        }
    }

    /// <summary>What reading or writing a file can fail with, which the person is told about.</summary>
    private static bool IsFileProblem(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or System.Security.SecurityException;

    private void Tell(string text) =>
        MessageDialog.Show(this, text, Strings.App_Name, MessageBoxButton.OK, MessageBoxImage.Warning, MessageBoxResult.OK);

    /// <summary>
    /// Whether the script in the editor may be replaced or closed: it has no unsaved changes, or the person saved
    /// them, or chose to lose them.
    /// </summary>
    private bool MayLeaveScript()
    {
        // A check picture's window asks nothing.
        if (!HasUnsavedChanges || _settings.ReadOnly) return true;

        var answer = MessageDialog.Show(this, string.Format(Strings.Script_SaveQuestion, ScriptTitle), Strings.App_Name,
            [(MessageBoxResult.Yes, Strings.Script_Save), (MessageBoxResult.No, Strings.Script_DontSave), (MessageBoxResult.Cancel, Strings.Common_Cancel)],
            MessageBoxImage.Question, MessageBoxResult.Yes);
        return answer switch
        {
            MessageBoxResult.Yes => Save(choosePlace: false),
            MessageBoxResult.No => true,
            _ => false,
        };
    }

    /// <summary>A script not yet saved, in place of the one in the editor.</summary>
    private void New()
    {
        if (!MayLeaveScript()) return;
        Take(ScriptFile.New(), null);
        SetStatus(Strings.Status_Ready);
        _editor.FocusText();
    }

    /// <summary>The files Open and Save as show: scripts, or everything.</summary>
    private static string FileFilter =>
        $"{Strings.Script_FilterScripts} (*.iss)|*.iss|{Strings.Script_FilterAll} (*.*)|*.*";

    /// <summary>Asks for a script with Windows' dialog and opens it.</summary>
    private void OpenScript()
    {
        if (!MayLeaveScript()) return;
        var dialog = new Microsoft.Win32.OpenFileDialog { Filter = FileFilter, DefaultExt = ".iss", CheckFileExists = true };
        if (_path is not null && Path.GetDirectoryName(_path) is { } folder) dialog.InitialDirectory = folder;
        if (dialog.ShowDialog(this) == true) Open(dialog.FileName);
    }

    /// <summary>Opens a script in the editor in place of the one there, or tells the person why it can't be.</summary>
    public bool Open(string path)
    {
        if (TryOpen(path, out var problem))
        {
            _editor.FocusText();
            return true;
        }

        Tell(problem);
        return false;
    }

    /// <summary>
    /// Opens the script named on the command line, before the window shows.  One that can't be opened is told about
    /// once the window is there to own the message; a check picture's run fails with it instead (TDD 9.2).
    /// </summary>
    public void OpenAtStart(string path)
    {
        if (TryOpen(path, out var problem)) return;
        if (_settings.ReadOnly) throw new InvalidOperationException(problem);
        Loaded += (_, _) => Tell(problem);
    }

    /// <summary>Reads a script by the compiler's own rule, UTF-8 and nothing else (TDD 4.1), and puts it in the
    /// editor.</summary>
    private bool TryOpen(string path, out string problem)
    {
        problem = "";
        string full;
        byte[] bytes;
        try
        {
            full = Path.GetFullPath(path);
            bytes = File.ReadAllBytes(full);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            problem = string.Format(Strings.Script_OpenFailed, path, ex.Message);
            return false;
        }

        var file = ScriptFile.Read(bytes, full, out var error);
        if (file is null)
        {
            // The compiler's own words for it, which are English.
            problem = string.Format(Strings.Script_OpenFailed, full, error?.Message);
            return false;
        }

        Take(file, full);
        Remember(full);
        SetStatus(string.Format(Strings.Status_Opened, Path.GetFileName(full)));
        return true;
    }

    /// <summary>
    /// Saves the script, asking where for one not yet saved, or when asked to (Save as).  The file keeps its
    /// byte-order mark and its line ending.  False when nothing was saved: the person cancelled, or the file couldn't
    /// be written.
    /// </summary>
    private bool Save(bool choosePlace)
    {
        var path = _path;
        if (path is null || choosePlace)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = FileFilter, DefaultExt = ".iss", AddExtension = true, OverwritePrompt = true };
            if (_path is not null)
            {
                dialog.FileName = Path.GetFileName(_path);
                if (Path.GetDirectoryName(_path) is { } folder) dialog.InitialDirectory = folder;
            }

            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
        }
        else if (_stamp is { } opened && Stamp(path) is { } now && now != opened)
        {
            // Another program has written the file since it was opened or saved here.
            var answer = MessageDialog.Show(this, string.Format(Strings.Script_ChangedOnDisk, Path.GetFileName(path)), Strings.App_Name,
                [(MessageBoxResult.Yes, Strings.Script_Save), (MessageBoxResult.Cancel, Strings.Common_Cancel)],
                MessageBoxImage.Warning, MessageBoxResult.Cancel);
            if (answer != MessageBoxResult.Yes) return false;
        }

        var text = _editor.Text;
        try
        {
            File.WriteAllBytes(path, _file.Write(text));
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            Tell(string.Format(Strings.Script_SaveFailed, path, ex.Message));
            return false;
        }

        _path = path;
        _saved = text;
        _stamp = Stamp(path);
        Remember(path);
        ShowScript();
        SetStatus(string.Format(Strings.Status_Saved, Path.GetFileName(path)));
        return true;
    }

    // ---- recent scripts ----

    /// <summary>Puts a script at the head of the recent list, which keeps the ten opened or saved last.</summary>
    private void Remember(string path)
    {
        var recent = _settings.RecentScripts;
        recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        recent.Insert(0, path);
        if (recent.Count > MostRecent) recent.RemoveRange(MostRecent, recent.Count - MostRecent);
        _settings.Save();
    }

    /// <summary>Opens a script from the recent list.  One that has gone is taken off the list, with a message.</summary>
    private void OpenRecent(string path)
    {
        if (!File.Exists(path))
        {
            _settings.RecentScripts.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
            _settings.Save();
            Tell(string.Format(Strings.Script_RecentMissing, path));
            return;
        }

        if (MayLeaveScript()) Open(path);
    }

    // ---- a script dragged onto the window ----

    private static void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        e.Handled = true;
        var path = files[0];
        // After the drop has ended: the program the file was dragged from waits for it.
        Dispatcher.BeginInvoke(() =>
        {
            Activate();
            if (MayLeaveScript()) Open(path);
        });
    }

    // ---- the keyboard's way round the window ----

    /// <summary>
    /// Moves the keyboard on to the next part of the window: from the editor to the top bar, then to the bar above the
    /// editor when it is open, then back to the editor.  Tab can't do it, as Tab types in the editor (TDD 8.4).
    /// </summary>
    private void NextPanel()
    {
        if (_editor.HasKeyboard) OpenButton.Focus();
        else if (TopBar.IsKeyboardFocusWithin && _bar.IsOpen) _bar.FocusFirst();
        else _editor.FocusText();
    }

    private void OnOpen(object sender, RoutedEventArgs e) => OpenScript();

    private void OnSave(object sender, RoutedEventArgs e) => Save(choosePlace: false);

    /// <summary>What a check picture or report shows besides the window as it opens (TDD 9.2): the bar above the
    /// editor open for one of its uses, or the check of the editor's colouring layer.</summary>
    public void ShowForCheck(string what)
    {
        Loaded += (_, _) =>
        {
            switch (what)
            {
                case "find": _bar.OpenForCheck(FindMode.Find); break;
                case "replace": _bar.OpenForCheck(FindMode.Replace); break;
                case "goto": _bar.OpenForCheck(FindMode.GoToLine); break;
                case "layer":
                    // The box's own text in the colour for errors under the layer, and a selection: where the layer
                    // is in step with the box, none of that colour shows.
                    _editor.ShowsBoxText = true;
                    _editor.ShowSelectionForCheck(keyboardInEditor: true);
                    _editor.Select(_editor.Text.Length / 3, 180);
                    break;
            }
        };
    }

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

    /// <summary>The menu: the script's commands with their shortcuts, the recent scripts, About and Exit (TDD 8.5).</summary>
    private void OnMenu(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = MenuButton, Placement = PlacementMode.Bottom };

        menu.Items.Add(Command(Strings.Menu_New, "Script.New", New));
        menu.Items.Add(Command(Strings.Menu_Open, "Script.Open", OpenScript, "Open"));
        var recent = new MenuItem { Header = Strings.Menu_Recent };
        foreach (var path in _settings.RecentScripts.ToList())
        {
            // An underscore in a menu's text marks its access key; two are one underscore.
            var item = new MenuItem { Header = path.Replace("_", "__") };
            item.Click += (_, _) => OpenRecent(path);
            recent.Items.Add(item);
        }
        if (recent.Items.Count == 0) recent.Items.Add(new MenuItem { Header = Strings.Menu_RecentNone, IsEnabled = false });
        menu.Items.Add(recent);
        menu.Items.Add(new Separator());

        menu.Items.Add(Command(Strings.Menu_Save, "Script.Save", () => Save(choosePlace: false), "Save"));
        menu.Items.Add(Command(Strings.Menu_SaveAs, "Script.SaveAs", () => Save(choosePlace: true)));
        menu.Items.Add(new Separator());

        menu.Items.Add(Command(Strings.Menu_Find, "Editor.Find", () => _bar.Open(FindMode.Find)));
        menu.Items.Add(Command(Strings.Menu_Replace, "Editor.Replace", () => _bar.Open(FindMode.Replace)));
        menu.Items.Add(Command(Strings.Menu_GoToLine, "Editor.GoToLine", () => _bar.Open(FindMode.GoToLine)));
        menu.Items.Add(new Separator());

        var about = new MenuItem { Header = Strings.Menu_About, Icon = UiKit.Icon("Info", 16) };
        about.Click += (_, _) => new AboutWindow { Owner = this }.ShowDialog();
        menu.Items.Add(about);
        menu.Items.Add(new Separator());

        var exit = new MenuItem { Header = Strings.Menu_Exit };
        exit.Click += (_, _) => Close();
        menu.Items.Add(exit);

        menu.IsOpen = true;
    }

    /// <summary>A command in the menu, with its shortcut beside it.</summary>
    private static MenuItem Command(string text, string id, Action action, string? icon = null)
    {
        var item = new MenuItem { Header = text, InputGestureText = Shortcuts.Of(id) is { } shortcut ? Shortcuts.Display(shortcut) : "" };
        if (icon is not null) item.Icon = UiKit.Icon(icon, 16);
        item.Click += (_, _) => action();
        return item;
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
        // Unsaved changes are asked about first; Cancel keeps the window open.
        if (!MayLeaveScript())
        {
            e.Cancel = true;
            return;
        }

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
