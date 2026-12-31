using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Ui;

/// <summary>What the bar above the editor is open for.</summary>
public enum FindMode
{
    Find,
    Replace,
    GoToLine,
}

/// <summary>
/// The bar above the script editor (TDD 8.5): one bar for Find, Replace and Go to line.  A match is selected in the
/// editor as the text to find is typed, with the keyboard left in the bar.  Enter finds the next match and Shift+Enter
/// the one before; Esc closes the bar and gives the keyboard back to the editor.  The searching itself is the
/// library's (<see cref="ScriptSearch"/>).
/// </summary>
public sealed class FindBar : Border
{
    private readonly ScriptEditor _editor;
    private readonly TextBox _what = Box(260, Strings.Find_What);
    private readonly TextBox _with = Box(260, Strings.Find_With);
    private readonly TextBox _line = Box(90, Strings.Find_Line);
    private readonly ToggleButton _matchCase = Chip(Strings.Find_MatchCase);
    private readonly ToggleButton _wholeWord = Chip(Strings.Find_WholeWord);
    private readonly TextBlock _message = Message();
    private readonly TextBlock _lineMessage = Message();
    private readonly FrameworkElement _findRow, _replaceRow, _lineRow;

    public FindBar(ScriptEditor editor)
    {
        _editor = editor;
        Visibility = Visibility.Collapsed;
        BorderThickness = new Thickness(0, 0, 0, 1);
        Padding = new Thickness(12, 6, 6, 6);
        this.Themed(BackgroundProperty, "SurfaceAlt");
        this.Themed(BorderBrushProperty, "Border");

        var previous = UiKit.IconButton("ArrowUp", Strings.Find_Previous, (_, _) => FindPrevious());
        var next = UiKit.IconButton("ArrowDown", Strings.Find_Next, (_, _) => FindNext());
        Shortcuts.Show(previous, "Editor.FindPrevious", Strings.Find_Previous);
        Shortcuts.Show(next, "Editor.FindNext", Strings.Find_Next);
        var replace = Action(Strings.Find_Replace, ReplaceOne);
        var replaceAll = Action(Strings.Find_ReplaceAll, ReplaceEvery);
        var go = Action(Strings.Find_Go, Go);

        var findLabel = Label(Strings.Find_Label);
        var replaceLabel = Label(Strings.Find_ReplaceLabel);
        var lineLabel = Label(Strings.Find_GoToLabel);
        // The two boxes of Replace start at the same place, whatever the language makes of their labels.
        findLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        replaceLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        findLabel.MinWidth = replaceLabel.MinWidth = Math.Max(findLabel.DesiredSize.Width, replaceLabel.DesiredSize.Width);

        _findRow = Row(findLabel, _what, _matchCase, _wholeWord, previous, next, _message);
        _replaceRow = Row(replaceLabel, _with, replace, replaceAll);
        _lineRow = Row(lineLabel, _line, go, _lineMessage);

        var rows = new StackPanel();
        rows.Children.Add(_findRow);
        rows.Children.Add(_replaceRow);
        rows.Children.Add(_lineRow);

        var close = UiKit.IconButton("Close", Strings.Find_Close, (_, _) => Close(), 14);
        close.VerticalAlignment = VerticalAlignment.Top;
        close.ToolTip = string.Format(Strings.Key_Tip, Strings.Find_Close, Strings.Key_Esc);

        // Close is at the far side and last in the Tab order.
        var panel = new Grid();
        panel.ColumnDefinitions.Add(new ColumnDefinition());
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        panel.Children.Add(rows);
        Grid.SetColumn(close, 1);
        panel.Children.Add(close);
        Child = new NamedGroup(Strings.Find_BarName) { Content = panel };

        _what.TextChanged += (_, _) => Seek();
        _matchCase.Click += (_, _) => Seek();
        _wholeWord.Click += (_, _) => Seek();
        _what.KeyDown += (_, e) => OnEnter(e, () =>
        {
            if (Keyboard.Modifiers == ModifierKeys.Shift) FindPrevious();
            else FindNext();
        });
        _with.KeyDown += (_, e) => OnEnter(e, ReplaceOne);
        _line.KeyDown += (_, e) => OnEnter(e, Go);
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            e.Handled = true;
        };
    }

    public bool IsOpen => Visibility == Visibility.Visible;

    private SearchOptions Options => new(_matchCase.IsChecked == true, _wholeWord.IsChecked == true);

    /// <summary>Opens the bar for one of its three uses, with the keyboard in that use's box.  Find and Replace start
    /// from the editor's selection, when it is part of one line.</summary>
    public void Open(FindMode mode)
    {
        _findRow.Visibility = mode == FindMode.GoToLine ? Visibility.Collapsed : Visibility.Visible;
        _replaceRow.Visibility = mode == FindMode.Replace ? Visibility.Visible : Visibility.Collapsed;
        _lineRow.Visibility = mode == FindMode.GoToLine ? Visibility.Visible : Visibility.Collapsed;
        Visibility = Visibility.Visible;

        TextBox box;
        if (mode == FindMode.GoToLine)
        {
            box = _line;
            _line.Text = _editor.Caret.Line.ToString(CultureInfo.CurrentCulture);
            _lineMessage.Text = "";
        }
        else
        {
            box = _what;
            var selected = _editor.SelectedText;
            if (selected.Length > 0 && selected.IndexOfAny(['\r', '\n']) < 0) _what.Text = selected;
            ShowCount();
        }

        // The box can take the keyboard once the bar has been laid out.
        UpdateLayout();
        box.Focus();
        box.SelectAll();
    }

    /// <summary>Closes the bar and gives the keyboard back to the editor.</summary>
    public void Close()
    {
        if (!IsOpen) return;
        Visibility = Visibility.Collapsed;
        _editor.FocusText();
    }

    /// <summary>Puts the keyboard in the bar's first box: where F6 comes to.</summary>
    public void FocusFirst() => (_lineRow.Visibility == Visibility.Visible ? _line : _what).Focus();

    /// <summary>Selects the next match after the selection, going round at the end.  With nothing to find yet, opens
    /// the bar to ask.</summary>
    public void FindNext()
    {
        if (_what.Text.Length == 0) Open(FindMode.Find);
        else Show(ScriptSearch.Next(_editor.Text, _what.Text, _editor.SelectionStart + _editor.SelectionLength, Options));
    }

    /// <summary>Selects the match before the selection, going round at the start.</summary>
    public void FindPrevious()
    {
        if (_what.Text.Length == 0) Open(FindMode.Find);
        else Show(ScriptSearch.Previous(_editor.Text, _what.Text, _editor.SelectionStart, Options));
    }

    /// <summary>As the text to find is typed: the first match from where the selection starts, so that a match
    /// grows with the typing and doesn't jump on.</summary>
    private void Seek()
    {
        if (!IsOpen) return;
        if (_what.Text.Length == 0)
        {
            _message.Text = "";
            _editor.ClearMatch();
        }
        else
        {
            Show(ScriptSearch.Next(_editor.Text, _what.Text, _editor.SelectionStart, Options));
        }
    }

    /// <summary>Selects a match and marks it in the editor, or takes the mark off when there is none.</summary>
    private void Show(int at)
    {
        if (at >= 0) _editor.ShowMatch(at, _what.Text.Length);
        else _editor.ClearMatch();
        ShowCount();
    }

    private void ShowCount() =>
        _message.Text = _what.Text.Length == 0 ? "" : string.Format(CultureInfo.CurrentCulture, Strings.Find_Count, ScriptSearch.Count(_editor.Text, _what.Text, Options));

    /// <summary>Replaces the selection when it is a match, then selects the next match.</summary>
    private void ReplaceOne()
    {
        if (_what.Text.Length == 0) return;
        if (ScriptSearch.IsMatch(_editor.Text, _editor.SelectionStart, _editor.SelectionLength, _what.Text, Options))
            _editor.ReplaceSelection(_with.Text);
        FindNext();
    }

    /// <summary>Replaces every match, as one change that Undo takes back.</summary>
    private void ReplaceEvery()
    {
        if (_what.Text.Length == 0) return;
        var (text, count) = ScriptSearch.ReplaceAll(_editor.Text, _what.Text, _with.Text, Options);
        if (count > 0) _editor.ReplaceAll(text);
        _message.Text = string.Format(CultureInfo.CurrentCulture, Strings.Find_Replaced, count);
    }

    /// <summary>Goes to the line typed and closes the bar, or tells the person which lines there are.</summary>
    private void Go()
    {
        var lines = _editor.LineCount;
        if (int.TryParse(_line.Text.Trim(), NumberStyles.None, CultureInfo.CurrentCulture, out var line) && line >= 1 && line <= lines)
        {
            _editor.GoToLine(line);
            Close();
        }
        else
        {
            _lineMessage.Text = string.Format(CultureInfo.CurrentCulture, Strings.Find_LineRange, lines);
        }
    }

    /// <summary>For a check picture or the accessibility report (TDD 9.2): the bar open with something in it.</summary>
    public void OpenForCheck(FindMode mode)
    {
        Open(mode);
        if (mode == FindMode.GoToLine) return;
        _what.Text = "Name";
        if (mode == FindMode.Replace) _with.Text = "Title";
        _editor.ShowSelectionForCheck(keyboardInEditor: false);
    }

    private static void OnEnter(KeyEventArgs e, Action action)
    {
        if (e.Key != Key.Enter) return;
        action();
        e.Handled = true;
    }

    // ---- the bar's parts ----

    private static TextBox Box(double width, string name)
    {
        var box = new TextBox { Width = width, Margin = new Thickness(0, 2, 8, 2), VerticalAlignment = VerticalAlignment.Center };
        // The palette's colours, as everything else has: in a contrast theme they are Windows' own.
        box.SetResourceReference(Control.BackgroundProperty, "Surface");
        box.SetResourceReference(Control.ForegroundProperty, "Ink");
        box.SetResourceReference(Control.BorderBrushProperty, "BorderStrong");
        box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink");
        AutomationProperties.SetName(box, name);
        return box;
    }

    private static ToggleButton Chip(string text) =>
        new() { Style = UiKit.Res<Style>("ToggleChip"), Content = text, Margin = new Thickness(0, 2, 6, 2), VerticalAlignment = VerticalAlignment.Center };

    private static Button Action(string text, Action action)
    {
        var button = UiKit.Button("SecondaryButton", text, (_, _) => action());
        button.Margin = new Thickness(0, 2, 6, 2);
        button.VerticalAlignment = VerticalAlignment.Center;
        return button;
    }

    private static TextBlock Label(string text)
    {
        var label = new TextBlock { Text = text, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        label.SetResourceReference(StyleProperty, "Caption");
        label.TextTrimming = TextTrimming.None;
        return label;
    }

    /// <summary>What the bar reports: how many matches, how many replaced.  Screen readers read it out when it
    /// changes.</summary>
    private static TextBlock Message()
    {
        var message = new TextBlock { Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        message.SetResourceReference(StyleProperty, "Caption");
        AutomationProperties.SetLiveSetting(message, AutomationLiveSetting.Polite);
        return message;
    }

    /// <summary>A label, then its controls, which go onto a second line in a narrow window.</summary>
    private static FrameworkElement Row(TextBlock label, params UIElement[] controls)
    {
        var row = new DockPanel { Margin = new Thickness(0, 1, 0, 1) };
        DockPanel.SetDock(label, Dock.Left);
        row.Children.Add(label);
        var wrap = new WrapPanel();
        foreach (var control in controls) wrap.Children.Add(control);
        row.Children.Add(wrap);
        return row;
    }
}
