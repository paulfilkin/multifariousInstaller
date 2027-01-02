using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using MultifariousInstaller.Core;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Edit;
using MultifariousInstaller.Setup.Script;
using MultifariousInstaller.Ui;

namespace MultifariousInstaller;

/// <summary>The main window (TDD 8.5): the top bar, the script editor and compiler output, and the status bar.</summary>
public partial class MainWindow : Window
{
    /// <summary>How many scripts the menu's Recent list keeps.</summary>
    private const int MostRecent = 10;

    /// <summary>The least the compiler's output and the editor above it are left with.</summary>
    private const double LeastHeight = 80;

    private readonly AppSettings _settings;
    private readonly ScriptEditor _editor = new();
    private readonly FindBar _bar;
    private readonly OutputPane _pane = new();
    private readonly GridSplitter _splitter;
    private readonly RowDefinition _paneRow = new() { Height = new GridLength(0) };

    /// <summary>The compile that is running, or null with none.</summary>
    private CancellationTokenSource? _compiling;

    /// <summary>The installer the last compile made, which Run and Show in folder are for.</summary>
    private string? _installer;

    /// <summary>The height the output was opened at, to tell whether the splitter has changed it since.</summary>
    private double _opened;

    /// <summary>The errors the last compile found.</summary>
    private IReadOnlyList<ScriptError> _errors = [];

    /// <summary>The window was closed while a compile ran: it closes once the compile has ended.</summary>
    private bool _leaving;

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

        // The editor, with its bar above it and the compiler's output below it, which takes no room until a compile
        // opens it.  The window opens on a script not yet saved, as New leaves it.
        _bar = new FindBar(_editor);
        _splitter = new GridSplitter
        {
            Height = 5,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            // What an arrow key moves it by, once F6 or Tab has brought the keyboard to it.
            KeyboardIncrement = 16,
            Visibility = Visibility.Collapsed,
            FocusVisualStyle = UiKit.Res<Style>("KeyboardFocusFrame"),
        };
        _splitter.SetResourceReference(Control.BackgroundProperty, "Border");
        AutomationProperties.SetName(_splitter, Strings.Output_Resize);
        var view = new Grid();
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(new RowDefinition { MinHeight = LeastHeight });
        view.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        view.RowDefinitions.Add(_paneRow);
        Grid.SetRow(_editor, 1);
        Grid.SetRow(_splitter, 2);
        Grid.SetRow(_pane, 3);
        view.Children.Add(_bar);
        view.Children.Add(_editor);
        view.Children.Add(_splitter);
        view.Children.Add(_pane);
        Host.Content = view;
        _editor.Changed += ShowScript;
        _editor.CaretMoved += ShowCaret;
        _pane.StopAsked += StopCompile;
        _pane.RunAsked += RunInstaller;
        _pane.FolderAsked += ShowInFolder;
        _pane.Closed += () => ShowPane(false);
        _pane.ErrorChosen += GoToError;
        _pane.GoesTo = CanGoTo;
        _pane.Copied += copied => SetStatus(copied ? Strings.Status_Copied : Strings.Output_CopyFailed);
        Shortcuts.Show(OpenButton, "Script.Open", Strings.Script_Open);
        Shortcuts.Show(SaveButton, "Script.Save", Strings.Script_Save);
        ShowCompiling();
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

        // Zoom (TDD 8.3): the area between the top bar and the status bar, at the level saved; Ctrl+wheel over it
        // changes the level.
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
            ("Script.Compile", Compile),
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
    /// editor when it is open, then to the compiler's output when that is, then back to the editor.  Tab can't do it,
    /// as Tab types in the editor (TDD 8.4).
    /// </summary>
    private void NextPanel()
    {
        if (_editor.HasKeyboard) OpenButton.Focus();
        else if (TopBar.IsKeyboardFocusWithin && _bar.IsOpen) _bar.FocusFirst();
        else if ((TopBar.IsKeyboardFocusWithin || _bar.IsKeyboardFocusWithin) && _pane.IsOpen) _pane.FocusList();
        else _editor.FocusText();
    }

    private void OnOpen(object sender, RoutedEventArgs e) => OpenScript();

    private void OnSave(object sender, RoutedEventArgs e) => Save(choosePlace: false);

    // ---- compiling (TDD 8.5) ----

    /// <summary>The setup engine named on the command line (<c>--engine</c>, TDD 9.2), for a build that has none
    /// beside it.</summary>
    public string? Engine { get; init; }

    /// <summary>The settings file named on the command line (<c>--settings</c>), which a window this one opens is
    /// given too.</summary>
    public string? SettingsFile { get; init; }

    /// <summary>Every installer is a copy of the setup engine, which is beside the program as it is beside the
    /// command-line compiler (TDD 7.3).</summary>
    private string EnginePath => Engine ?? Path.Combine(AppContext.BaseDirectory, SetupCompiler.EngineName);

    private bool IsCompiling => _compiling is not null;

    /// <summary>The top bar's button is Compile, and Stop while a compile runs.</summary>
    private void OnCompile(object sender, RoutedEventArgs e)
    {
        if (IsCompiling) StopCompile();
        else Compile();
    }

    /// <summary>Compiles the script; what goes wrong unexpectedly is reported as any other command's is.</summary>
    private async void Compile() => await CompileAsync();

    /// <summary>
    /// Compiles the script in the editor and shows the compiler's output below it.  The compiler reads the script's
    /// file, so the script is saved first, asking where for one never saved; nothing is compiled when that is
    /// cancelled.  The compile runs on another thread, and the editor stays usable.
    /// </summary>
    public async Task CompileAsync()
    {
        if (IsCompiling) return;
        if ((_path is null || HasUnsavedChanges) && !Save(choosePlace: false)) return;
        var path = _path!;

        var source = _compiling = new CancellationTokenSource();
        _installer = null;
        ShowPane(true);
        _pane.Start();
        ShowCompiling();
        SetStatus(string.Format(Strings.Status_Compiling, Path.GetFileName(path)));
        Log.Info($"Compiling {path}.");

        // The compiler's lines and its progress come from its threads, and are shown from the window's.
        var request = new CompileRequest(path, EnginePath);
        var progress = new Percent(percent => Dispatcher.BeginInvoke(() => _pane.ShowProgress(percent)));
        CompileRun run;
        try
        {
            run = await Task.Run(() => CompileOutput.Run(request, line => Dispatcher.BeginInvoke(() => _pane.Add(line)), progress, source.Token));
        }
        finally
        {
            _compiling = null;
            source.Dispose();
        }

        // The last lines may still be waiting their turn on this thread: what follows comes after them.
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Normal);

        _installer = run.Installer;
        _errors = run.Errors;
        _pane.End(run);
        ShowCompiling();
        Log.Info($"The compile ended: {run.End}.");
        SetStatus(run.End switch
        {
            CompileEnd.Made => string.Format(run.Warnings.Count > 0 ? Strings.Status_MadeWithWarnings : Strings.Status_Made, Path.GetFileName(run.Installer)),
            CompileEnd.NotCompiled when run.Errors.Count == 1 => Strings.Status_OneError,
            CompileEnd.NotCompiled => string.Format(CultureInfo.CurrentCulture, Strings.Status_Errors, run.Errors.Count),
            CompileEnd.Cancelled => Strings.Status_Stopped,
            _ => Strings.Status_NotCompiled,
        });

        if (_leaving) Close();
    }

    /// <summary>For a check picture (<c>--show error</c>, TDD 9.2): compiles, then goes to the first error that has
    /// a line in the script in the editor.</summary>
    private async Task CompileThenGoToError()
    {
        await CompileAsync();
        if (_errors.FirstOrDefault(error => error.Origin.Line > 0 && IsOpenScript(error.Origin.File)) is { } first) GoToError(first);
    }

    /// <summary>Stops the compile that is running.  The compiler leaves no installer, whole or part (TDD 7.1).</summary>
    private void StopCompile()
    {
        if (_compiling is not { } source) return;
        source.Cancel();
        _pane.Stopping();
        CompileButton.IsEnabled = false;
        SetStatus(Strings.Status_Stopping);
    }

    /// <summary>Shows the top bar's button as Compile with its shortcut, or as Stop while a compile runs.</summary>
    private void ShowCompiling()
    {
        var compiling = IsCompiling;
        CompileIcon.Data = UiKit.Res<Geometry>(compiling ? "I.Stop" : "I.Play");
        AutomationProperties.SetName(CompileButton, compiling ? Strings.Script_Stop : Strings.Script_Compile);
        // Stop has no shortcut of its own (TDD 8.4).
        Shortcuts.Show(CompileButton, compiling ? "" : "Script.Compile", compiling ? Strings.Script_Stop : Strings.Script_Compile);
        CompileButton.IsEnabled = true;
    }

    /// <summary>Opens the compiler's output at the height it had, or closes it and keeps that height.</summary>
    private void ShowPane(bool open)
    {
        if (open)
        {
            if (_paneRow.Height.Value > 0) return;
            _pane.Open();
            _splitter.Visibility = Visibility.Visible;
            // Never more than half of what the window has, whatever its size and zoom were when the height was kept:
            // the script stays in view above it.
            var half = Host.ActualHeight / 2;
            _opened = Math.Max(LeastHeight, half > LeastHeight ? Math.Min(_settings.OutputHeight, half) : _settings.OutputHeight);
            _paneRow.MinHeight = LeastHeight;
            _paneRow.Height = new GridLength(_opened);
        }
        else
        {
            if (_paneRow.Height.Value == 0) return;
            KeepPaneHeight();
            _paneRow.MinHeight = 0;
            _paneRow.Height = new GridLength(0);
            _splitter.Visibility = Visibility.Collapsed;
            _pane.Close();
            // The keyboard was in the output, or in the menu that closed it.
            _editor.FocusText();
        }
    }

    /// <summary>Keeps the output's height for the next time it opens, here and after the program is closed, when the
    /// splitter has changed it: a height the window made smaller to fit is not what the person chose.</summary>
    private void KeepPaneHeight()
    {
        if (_paneRow.Height.Value == 0 || _paneRow.ActualHeight < LeastHeight) return;
        if (Math.Abs(_paneRow.ActualHeight - _opened) >= 1) _settings.OutputHeight = _paneRow.ActualHeight;
    }

    /// <summary>Whether choosing an error leads anywhere: it has a line, or it is about the script in the editor.  One
    /// about the setup engine or the installer as a whole names a file that is not a script.</summary>
    private bool CanGoTo(ScriptError error) => error.Origin.Line > 0 || IsOpenScript(error.Origin.File);

    private bool IsOpenScript(string file)
    {
        if (_path is null) return false;
        try
        {
            return string.Equals(Path.GetFullPath(file), _path, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (IsFileProblem(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Goes to an error the compiler found.  In the script in the editor, the caret goes to its line, which is marked.
    /// In another file, one the script includes, the file opens in a window of its own at the line, and the script
    /// that was compiled stays here with its output.
    /// </summary>
    private void GoToError(ScriptError error)
    {
        if (!CanGoTo(error)) return;
        if (IsOpenScript(error.Origin.File))
        {
            if (error.Origin.Line > 0) _editor.ShowError(error.Origin.Line);
            _editor.FocusText();
            return;
        }

        // A check picture's window starts nothing.
        if (_settings.ReadOnly || Environment.ProcessPath is not { } program) return;
        var start = new ProcessStartInfo(program) { UseShellExecute = false };
        start.ArgumentList.Add(error.Origin.File);
        start.ArgumentList.Add("--line");
        start.ArgumentList.Add(error.Origin.Line.ToString(CultureInfo.InvariantCulture));
        if (Engine is not null)
        {
            start.ArgumentList.Add("--engine");
            start.ArgumentList.Add(Engine);
        }

        if (SettingsFile is not null)
        {
            start.ArgumentList.Add("--settings");
            start.ArgumentList.Add(SettingsFile);
        }

        try
        {
            Process.Start(start)?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Tell(string.Format(Strings.Output_WindowFailed, error.Origin.File, ex.Message));
        }
    }

    /// <summary>Goes to a line of the script named on the command line (<c>--line</c>), once the window is there:
    /// how a window opened for an error in an included file starts.</summary>
    public void GoToLineAtStart(int line) => Loaded += (_, _) => _editor.ShowError(line);

    /// <summary>Starts the installer the last compile made, as Windows starts a program, so that one that needs an
    /// administrator can ask for it.</summary>
    private void RunInstaller()
    {
        if (_installer is not { } installer) return;
        try
        {
            Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true })?.Dispose();
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // The person answered No where Windows asked for an administrator.
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Tell(string.Format(Strings.Output_RunFailed, ex.Message));
        }
    }

    /// <summary>Opens the installer's folder in Explorer with the installer selected.</summary>
    private void ShowInFolder()
    {
        if (_installer is not { } installer) return;
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{installer}\"") { UseShellExecute = false })?.Dispose();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            Tell(string.Format(Strings.Output_FolderFailed, ex.Message));
        }
    }

    /// <summary>Passes on how far the compressing has got each time it reaches another whole percent.  The compiler
    /// reports from more than one thread, far more often than that.</summary>
    private sealed class Percent(Action<int> reached) : IProgress<CompileProgress>
    {
        private readonly Lock gate = new();
        private int shown = -1;

        public void Report(CompileProgress value)
        {
            var percent = (int)(value.Fraction * 100);
            lock (gate)
            {
                if (percent <= shown) return;
                shown = percent;
            }

            reached(percent);
        }
    }

    /// <summary>What a check picture or report shows besides the window as it opens (TDD 9.2): the bar above the
    /// editor open for one of its uses, the check of the editor's colouring layer, or a compile of the script.</summary>
    public void ShowForCheck(string what)
    {
        Loaded += (_, _) =>
        {
            switch (what)
            {
                case "find": _bar.OpenForCheck(FindMode.Find); break;
                case "replace": _bar.OpenForCheck(FindMode.Replace); break;
                case "goto": _bar.OpenForCheck(FindMode.GoToLine); break;
                case "compile":
                    // A real compile of the script named, which the picture or the report waits for.
                    ScreenshotRunner.Hold(CompileAsync());
                    break;
                case "error":
                    // The same, and then the first error in the script gone to, as Enter on it does.
                    ScreenshotRunner.Hold(CompileThenGoToError());
                    break;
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

    /// <summary>Draws the area between the top bar and the status bar, and every other window, at a level without
    /// saving it.</summary>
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

        // Compile, which is Stop while a compile runs, and the compiler's output shown or not.
        menu.Items.Add(IsCompiling
            ? Command(Strings.Menu_Stop, "", StopCompile, "Stop")
            : Command(Strings.Menu_Compile, "Script.Compile", Compile, "Play"));
        var output = new MenuItem { Header = Strings.Menu_Output, IsCheckable = true, IsChecked = _pane.IsOpen };
        output.Click += (_, _) => ShowPane(!_pane.IsOpen);
        menu.Items.Add(output);
        menu.Items.Add(new Separator());

        var about = new MenuItem { Header = Strings.Menu_About, Icon = UiKit.Icon("Info", 16) };
        about.Click += (_, _) => new AboutWindow(this).ShowDialog();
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

    /// <summary>The window's place when it was last neither maximised nor minimised, in screen pixels, with the
    /// scaling it was drawn at: what is saved when it closes.</summary>
    private SavedPlace? _place;

    /// <summary>
    /// Opens the window where it was closed (TDD 8.1).  The place is kept in screen pixels and the window is put there
    /// once it has a handle, since WPF's own units are those of the monitor the handle is made on, which need not be
    /// the one the window was closed on.  With nothing saved, or a saved place that can't be used, it opens at the
    /// size the window is given, in the middle of the monitor Windows puts it on, and that too is worked out in
    /// pixels.
    /// </summary>
    private void RestorePlacement()
    {
        if (_settings.ReadOnly) return;
        var closedAt = _place = _settings.WindowPlace;
        var (width, height) = (Width, Height);
        SourceInitialized += (_, _) =>
        {
            if (closedAt is not { } saved || !ScreenPlace.Restore(this, new PixelRect(saved.Left, saved.Top, saved.Width, saved.Height), saved.Scale))
                ScreenPlace.Centre(this, width, height);
        };
        // A window maximised when it closed is maximised on the monitor its place is on.
        if (_settings.WindowMaximised) WindowState = WindowState.Maximized;
        LocationChanged += (_, _) => KeepPlace();
        SizeChanged += (_, _) => KeepPlace();
    }

    /// <summary>Notes where the window is, unless it is maximised or minimised: its place then is the screen's.</summary>
    private void KeepPlace()
    {
        if (ScreenPlace.Of(this) is not { } now) return;
        _place = new SavedPlace(now.Place.Left, now.Place.Top, now.Place.Width, now.Place.Height, now.Scale);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        // Unsaved changes are asked about first; Cancel keeps the window open.  A window that waited for a compile
        // to end has asked already.
        if (!_leaving && !MayLeaveScript())
        {
            e.Cancel = true;
            return;
        }

        // A compile is stopped, and the window closes once it has ended: the compiler takes its part-written
        // installer away as it stops (TDD 7.1).
        if (IsCompiling)
        {
            _leaving = true;
            StopCompile();
            e.Cancel = true;
            return;
        }

        KeepPaneHeight();

        // The place the window had when it was last neither maximised nor minimised: a maximised window's own place
        // is the screen's.
        KeepPlace();
        _settings.WindowPlace = _place;
        _settings.WindowMaximised = WindowState == WindowState.Maximized;
        _settings.Save();
    }
}
