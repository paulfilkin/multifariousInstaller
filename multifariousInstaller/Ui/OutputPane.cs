using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The compiler's output, below the script editor (TDD 8.5).  Its lines are the ones the command-line compiler
/// prints (<see cref="CompileOutput"/>), a line to a row in the code font.  Enter or a double-click on an error or a
/// warning asks to go to it; Ctrl+C copies the rows selected, and Copy all of them.  The header shows how far a compile has got
/// with a way to stop it, then what can be done with the installer it made.
/// </summary>
public sealed class OutputPane : Border
{
    private readonly ListBox _list = new() { Style = UiKit.Res<Style>("OutputList"), SelectionMode = SelectionMode.Extended };
    private readonly ProgressBar _bar = new() { Style = UiKit.Res<Style>("Progress"), Width = 180, Minimum = 0, Maximum = 100, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _percent = new() { Style = UiKit.Res<Style>("Caption"), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _progress = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0), Visibility = Visibility.Collapsed };
    private readonly Button _stop, _run, _folder;

    public OutputPane()
    {
        Visibility = Visibility.Collapsed;
        BorderThickness = new Thickness(0, 1, 0, 0);
        this.Themed(BackgroundProperty, "Surface");
        this.Themed(BorderBrushProperty, "Border");

        var title = new TextBlock { Text = Strings.Output_Title, Style = UiKit.Res<Style>("SectionLabel"), Margin = new Thickness(0), VerticalAlignment = VerticalAlignment.Center };

        AutomationProperties.SetName(_bar, Strings.Output_Progress);
        _progress.Children.Add(_bar);
        _progress.Children.Add(_percent);

        _stop = Action(Strings.Output_Stop, "Stop", () => StopAsked?.Invoke());
        _run = Action(Strings.Output_Run, "Play", () => RunAsked?.Invoke());
        _folder = Action(Strings.Output_ShowInFolder, "Open", () => FolderAsked?.Invoke());
        var copy = UiKit.IconButton("Copy", Strings.Output_Copy, (_, _) => Copy(everything: true));
        var close = UiKit.IconButton("Close", Strings.Output_Close, (_, _) => Close(), 14);

        // What can be done comes first, and Close is at the far side and last in the Tab order.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var button in new[] { _stop, _run, _folder, copy, close }) buttons.Children.Add(button);

        var header = new Grid();
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition());
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.Children.Add(title);
        Grid.SetColumn(_progress, 1);
        header.Children.Add(_progress);
        Grid.SetColumn(buttons, 3);
        header.Children.Add(buttons);

        var top = new Border { Padding = new Thickness(12, 4, 6, 4), BorderThickness = new Thickness(0, 0, 0, 1), Child = header };
        top.Themed(BackgroundProperty, "SurfaceAlt");
        top.Themed(BorderBrushProperty, "Border");

        AutomationProperties.SetName(_list, Strings.Output_Lines);
        _list.Margin = new Thickness(4, 4, 0, 4);
        _list.PreviewKeyDown += OnKey;
        _list.MouseDoubleClick += (_, e) =>
        {
            if (Selected() is not { Error: { } error } || !Leads(error)) return;
            ErrorChosen?.Invoke(error);
            e.Handled = true;
        };

        var panel = new DockPanel();
        DockPanel.SetDock(top, Dock.Top);
        panel.Children.Add(top);
        panel.Children.Add(_list);
        Child = new NamedGroup(Strings.Output_Name) { Content = panel };

        ShowButtons(compiling: false, made: false);
    }

    /// <summary>An error or a warning in the list was chosen, with Enter or a double-click.</summary>
    public event Action<ScriptError>? ErrorChosen;

    /// <summary>Whether choosing an error leads anywhere, which the window knows: one about the setup engine or the
    /// installer as a whole names a file that is not a script.</summary>
    public Func<ScriptError, bool>? GoesTo { get; set; }

    private bool Leads(ScriptError error) => GoesTo?.Invoke(error) ?? false;

    public event Action? StopAsked;

    public event Action? RunAsked;

    public event Action? FolderAsked;

    /// <summary>The pane was closed with its own button.</summary>
    public event Action? Closed;

    /// <summary>The output was copied, or couldn't be: another program had the clipboard.</summary>
    public event Action<bool>? Copied;

    public bool IsOpen => Visibility == Visibility.Visible;

    public void Open() => Visibility = Visibility.Visible;

    public void Close()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        Closed?.Invoke();
    }

    /// <summary>Puts the keyboard in the list, on the row selected or the first: where F6 comes to.</summary>
    public void FocusList()
    {
        UpdateLayout();
        var item = _list.SelectedItem as ListBoxItem ?? (_list.Items.Count > 0 ? _list.Items[0] as ListBoxItem : null);
        if (item is null) _list.Focus();
        else item.Focus();
    }

    /// <summary>Every line, as a text to copy.</summary>
    public string Text => string.Join(Environment.NewLine, _list.Items.OfType<ListBoxItem>().Select(item => ((OutputLine)item.Tag).Text));

    // ---- a compile ----

    /// <summary>A compile starts: the pane opens with no lines, and shows its progress and Stop.</summary>
    public void Start()
    {
        Open();
        _list.Items.Clear();
        ShowProgress(0);
        _stop.IsEnabled = true;
        ShowButtons(compiling: true, made: false);
    }

    /// <summary>Adds a line, and keeps the last one in view.</summary>
    public void Add(OutputLine line)
    {
        // A long line wraps, as it does in a console: what is wrong is at its end, after the file's path.
        var item = new ListBoxItem { Content = new TextBlock { Text = line.Text, TextWrapping = TextWrapping.Wrap }, Tag = line };
        item.SetResourceReference(Control.FontFamilyProperty, "CodeFont");
        item.SetResourceReference(Control.FontSizeProperty, "CodeSize");
        // A problem is in the colour for errors and a warning in its own, and their words tell them apart without it.
        var warning = line.Kind == OutputKind.Warning;
        if (line.IsProblem) item.SetResourceReference(Control.ForegroundProperty, "Danger");
        else if (warning) item.SetResourceReference(Control.ForegroundProperty, "Warning");
        AutomationProperties.SetName(item, line.Text);
        if (line.Error is { } error && Leads(error))
        {
            var tip = string.Format(CultureInfo.CurrentCulture, warning ? Strings.Output_GoToWarning : Strings.Output_GoToError, Strings.Key_Enter);
            item.ToolTip = tip;
            AutomationProperties.SetHelpText(item, tip);
        }

        _list.Items.Add(item);
        _list.ScrollIntoView(item);
    }

    /// <summary>How far the compressing has got, from 0 to 100.</summary>
    public void ShowProgress(int percent)
    {
        _bar.Value = percent;
        _percent.Text = string.Format(CultureInfo.CurrentCulture, Strings.Output_Percent, percent);
    }

    /// <summary>Stop was asked for, and the compile has yet to end.</summary>
    public void Stopping() => _stop.IsEnabled = false;

    /// <summary>The compile ended.  With an installer, Run and Show in folder are there; with errors, the first is
    /// selected, and the keyboard stays where it was.</summary>
    public void End(CompileRun run)
    {
        ShowButtons(compiling: false, made: run.End == CompileEnd.Made);
        if (_list.Items.OfType<ListBoxItem>().FirstOrDefault(item => ((OutputLine)item.Tag).Kind == OutputKind.Error) is not { } first) return;
        _list.SelectedItem = first;
        _list.ScrollIntoView(first);
    }

    private void ShowButtons(bool compiling, bool made)
    {
        _progress.Visibility = compiling ? Visibility.Visible : Visibility.Collapsed;
        _stop.Visibility = compiling ? Visibility.Visible : Visibility.Collapsed;
        _run.Visibility = _folder.Visibility = made ? Visibility.Visible : Visibility.Collapsed;
    }

    // ---- the list ----

    private OutputLine? Selected() => _list.SelectedItem is ListBoxItem { Tag: OutputLine line } ? line : null;

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None && Selected() is { Error: { } error } && Leads(error))
        {
            ErrorChosen?.Invoke(error);
            e.Handled = true;
        }
        else if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Copy(everything: false);
            e.Handled = true;
        }
    }

    /// <summary>Copies every line, or the rows selected in the order they are shown.</summary>
    private void Copy(bool everything)
    {
        var text = everything
            ? Text
            : string.Join(Environment.NewLine, _list.Items.OfType<ListBoxItem>().Where(item => item.IsSelected).Select(item => ((OutputLine)item.Tag).Text));
        if (text.Length == 0) return;
        try
        {
            Clipboard.SetText(text);
            Copied?.Invoke(true);
        }
        catch (COMException)
        {
            // Another program has the clipboard open.
            Copied?.Invoke(false);
        }
    }

    private static Button Action(string text, string icon, Action action)
    {
        var button = UiKit.Button("SecondaryButton", text, (_, _) => action(), icon);
        button.Padding = new Thickness(10, 3, 12, 3);
        button.Margin = new Thickness(0, 0, 6, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }
}
