using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using MultifariousInstaller.Resources;
using MultifariousInstaller.Setup.Edit;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The script editor (TDD 8.5): WPF's own text box, with the script's colouring drawn over it and line numbers
/// beside it.  The caret, the selection, undo, the clipboard, input methods and what a screen reader is given are
/// the text box's.  The box draws its text in no colour at all, and a layer over it draws the same characters where
/// the box places each, in the colours the library gives (<see cref="ScriptColours"/>).  So the two can't drift
/// apart: every run is placed by the box, not measured here.  Selected text is drawn in the plain colour, which reads
/// on the selection as the script's colours don't.
/// </summary>
public sealed class ScriptEditor : AdornerDecorator
{
    /// <summary>What Tab types.  No script in use has a tab character.</summary>
    private const string Indent = "  ";

    private readonly TextBox _box;
    private readonly Layer _colours = new();
    private readonly Layer _numbers = new();
    private readonly Border _gutter;

    /// <summary>The text's lines, where each starts, and each one's runs: made again when the text changes.</summary>
    private string[] _lines = [""];
    private int[] _starts = [0];
    private IReadOnlyList<ColourSpan>[] _spans = [[]];
    private bool _read;

    /// <summary>The layers are drawn again once the layout that follows a change is done, when the box knows
    /// where its characters are.</summary>
    private bool _stale = true;

    /// <summary>The selection as the layer was last asked to draw it, and the colour of selected text.</summary>
    private int _selectionStart, _selectionEnd;
    private bool _hadSelection;
    private Brush _selected = Brushes.Transparent;

    /// <summary>The match the find bar found last, marked for as long as it is the selection: -1 with none.</summary>
    private int _matchStart = -1, _matchLength;

    /// <summary>The line of the error last gone to, counted from 0, marked for as long as the caret is on it: -1
    /// with none.</summary>
    private int _errorLine = -1;

    public ScriptEditor()
    {
        // A script reads left to right in every interface language.
        FlowDirection = FlowDirection.LeftToRight;
        Focusable = false;

        _box = new TextBox
        {
            Style = UiKit.Res<Style>("ScriptBox"),
            AcceptsReturn = true,
            // Tab is taken below, so that Shift+Tab still leaves the editor.
            AcceptsTab = false,
            TextWrapping = TextWrapping.NoWrap,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            // A match shows while the keyboard is in the find bar.
            IsInactiveSelectionHighlightEnabled = true,
            // The box draws no text of its own, selected or not: the layer does.
            Foreground = Brushes.Transparent,
            SelectionTextBrush = Brushes.Transparent,
            SelectionOpacity = 0.35,
        };
        _box.SetResourceReference(Control.FontFamilyProperty, "CodeFont");
        _box.SetResourceReference(Control.FontSizeProperty, "CodeSize");
        _box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "Ink");
        _box.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "Brand");
        AutomationProperties.SetName(_box, Strings.Editor_Name);

        _gutter = new Border { BorderThickness = new Thickness(0, 0, 1, 0), Child = _numbers };
        _gutter.SetResourceReference(Border.BackgroundProperty, "SurfaceAlt");
        _gutter.SetResourceReference(Border.BorderBrushProperty, "Border");

        var grid = new Grid();
        grid.SetResourceReference(Panel.BackgroundProperty, "Surface");
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(_gutter);
        Grid.SetColumn(_box, 1);
        grid.Children.Add(_box);
        Grid.SetColumn(_colours, 1);
        grid.Children.Add(_colours);
        Child = grid;

        _box.TextChanged += (_, _) =>
        {
            _read = false;
            _matchStart = -1;
            _errorLine = -1;
            Stale();
            Changed?.Invoke();
        };
        _box.SelectionChanged += (_, _) =>
        {
            // An error's line is marked only while the caret is on it.
            if (_errorLine >= 0 && Place(_box.CaretIndex).Line != _errorLine)
            {
                _errorLine = -1;
                Stale();
            }

            // A match is marked only while it is the selection.
            if (_matchStart >= 0 && (_box.SelectionStart != _matchStart || _box.SelectionLength != _matchLength)) ClearMatch();

            // Selected text has a colour of its own, so the layer follows the selection.
            var has = _box.SelectionLength > 0;
            if (has || _hadSelection) Stale();
            _hadSelection = has;
            CaretMoved?.Invoke();
        };
        _box.SizeChanged += (_, _) => Stale();
        _box.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Stale()));
        _box.PreviewKeyDown += OnKey;
        LayoutUpdated += (_, _) =>
        {
            if (!_stale || !IsLoaded) return;
            _stale = false;
            Draw();
        };
        Loaded += (_, _) => Stale();

        // The brushes are looked up when the layers are drawn, so a change of theme draws them again.
        void OnTheme() => Stale();
        Loaded += (_, _) => ThemeManager.Changed += OnTheme;
        Unloaded += (_, _) => ThemeManager.Changed -= OnTheme;
    }

    /// <summary>The text changed, by typing or by anything else.</summary>
    public event Action? Changed;

    /// <summary>The caret moved or the selection changed.</summary>
    public event Action? CaretMoved;

    /// <summary>The text, each line ending as the text box writes one (<see cref="ScriptFile.EditorEnding"/>).</summary>
    public string Text => _box.Text;

    /// <summary>
    /// For the check picture of the layer (<c>--show layer</c>, TDD 9.2): the box draws its own text in the colour for
    /// errors, under the layer.  Where the layer is in step, none of it shows.
    /// </summary>
    public bool ShowsBoxText
    {
        set
        {
            if (value) _box.SetResourceReference(Control.ForegroundProperty, "Danger");
            else _box.Foreground = Brushes.Transparent;
        }
    }

    /// <summary>Puts a script's text in the editor, with nothing to undo and the caret at the start.</summary>
    public void Load(string text)
    {
        _box.Text = text;
        // Opening a script is not a change to take back.
        _box.IsUndoEnabled = false;
        _box.IsUndoEnabled = true;
        _box.Select(0, 0);
        _box.ScrollToHome();
    }

    public void FocusText() => _box.Focus();

    /// <summary>
    /// For a check picture, whose window never has the keyboard: has the box draw its selection as it does with the
    /// keyboard in it, or as it does once the keyboard has gone from it to the bar above.
    /// </summary>
    public void ShowSelectionForCheck(bool keyboardInEditor)
    {
        _box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, null, _box) { RoutedEvent = Keyboard.GotKeyboardFocusEvent });
        if (!keyboardInEditor)
            _box.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, Environment.TickCount, _box, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
    }

    public bool HasKeyboard => _box.IsKeyboardFocusWithin;

    // ---- the caret and the selection ----

    /// <summary>The caret's line and column, counted from 1.</summary>
    public (int Line, int Column) Caret
    {
        get
        {
            var (line, column) = Place(_box.CaretIndex);
            return (line + 1, column + 1);
        }
    }

    public int LineCount
    {
        get
        {
            Lines();
            return _lines.Length;
        }
    }

    public int SelectionStart => _box.SelectionStart;

    public int SelectionLength => _box.SelectionLength;

    public string SelectedText => _box.SelectedText;

    /// <summary>Puts the caret at the start of a line, counted from 1, and shows the line.  A number past either end
    /// is the first line or the last.</summary>
    public void GoToLine(int line)
    {
        Lines();
        var index = Math.Clamp(line, 1, _starts.Length) - 1;
        Select(_starts[index], 0);
    }

    /// <summary>
    /// Goes to the line of an error the compiler found, counted from 1, and marks it: a pointer beside its number in
    /// the colour for errors, as a match the find bar found has one in the colour for matches.  The mark lasts while
    /// the caret is on the line and the text is as it was.
    /// </summary>
    public void ShowError(int line)
    {
        GoToLine(line);
        _errorLine = Place(_box.CaretIndex).Line;
        Stale();
    }

    /// <summary>Selects a run of the text and brings it into view.</summary>
    public void Select(int start, int length)
    {
        start = Math.Clamp(start, 0, _box.Text.Length);
        length = Math.Clamp(length, 0, _box.Text.Length - start);
        _box.Select(start, length);
        Reveal(start, length);
    }

    /// <summary>
    /// Selects a match the find bar found and marks it, so that it stands out as a plain selection doesn't: a fill
    /// behind it in the palette's colour for matches, and a pointer beside its line's number.  The mark lasts until
    /// the selection is anything else or the text changes.
    /// </summary>
    public void ShowMatch(int start, int length)
    {
        Select(start, length);
        _matchStart = _box.SelectionLength > 0 ? _box.SelectionStart : -1;
        _matchLength = _box.SelectionLength;
        Stale();
    }

    /// <summary>Takes the mark off the match, and leaves the selection as it is.</summary>
    public void ClearMatch()
    {
        if (_matchStart < 0) return;
        _matchStart = -1;
        Stale();
    }

    /// <summary>Puts a text in place of the selection, as typing it would, and leaves the caret after it.</summary>
    public void ReplaceSelection(string with)
    {
        var start = _box.SelectionStart;
        _box.SelectedText = with;
        _box.Select(start + with.Length, 0);
    }

    /// <summary>Puts a new text in place of the whole one as one change, which Undo takes back in one step.</summary>
    public void ReplaceAll(string text)
    {
        var caret = Math.Min(_box.CaretIndex, text.Length);
        _box.BeginChange();
        try
        {
            _box.SelectAll();
            _box.SelectedText = text;
            _box.Select(caret, 0);
        }
        finally
        {
            _box.EndChange();
        }
    }

    /// <summary>Scrolls so that a run of the text can be seen, with a little of the line before it.</summary>
    private void Reveal(int start, int length)
    {
        if (!IsLoaded) return;

        var line = _box.GetLineIndexFromCharacterIndex(start);
        if (line < 0) return;
        if (line < _box.GetFirstVisibleLineIndex() || line > _box.GetLastVisibleLineIndex())
        {
            // A few lines above it, so that the line isn't at the very edge.
            _box.ScrollToLine(Math.Max(0, line - 3));
            _box.UpdateLayout();
        }

        var view = View();
        if (view.IsEmpty) return;
        var from = _box.GetRectFromCharacterIndex(start);
        var to = _box.GetRectFromCharacterIndex(start + length);
        if (from.IsEmpty || to.IsEmpty) return;
        if (from.Left < view.Left || to.Right > view.Right)
            _box.ScrollToHorizontalOffset(Math.Max(0, _box.HorizontalOffset + from.Left - view.Left - 40));
    }

    // ---- typing ----

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (Keyboard.Modifiers != ModifierKeys.None || _box.IsReadOnly) return;

        if (e.Key == Key.Tab)
        {
            ReplaceSelection(Indent);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            // The new line starts where the one it was made from does.
            var (line, column) = Place(_box.SelectionStart);
            var text = _lines[line];
            var indent = 0;
            while (indent < column && indent < text.Length && text[indent] is ' ' or '\t') indent++;
            ReplaceSelection(ScriptFile.EditorEnding + text[..indent]);
            e.Handled = true;
        }
    }

    // ---- the text's lines ----

    /// <summary>Reads the text's lines and their runs again, when the text has changed since they were read.</summary>
    private void Lines()
    {
        if (_read) return;
        (_lines, _starts) = ScriptFile.Lines(_box.Text);
        _spans = ScriptColours.Of(_lines);
        _read = true;
    }

    /// <summary>The line a character is in and how far along it, both counted from 0.</summary>
    private (int Line, int Column) Place(int index)
    {
        Lines();
        var line = Array.BinarySearch(_starts, index);
        if (line < 0) line = ~line - 1;
        line = Math.Clamp(line, 0, _starts.Length - 1);
        return (line, Math.Min(index - _starts[line], _lines[line].Length));
    }

    // ---- drawing ----

    private void Stale()
    {
        _stale = true;
        // LayoutUpdated comes only after a layout, and a change of theme alone causes none.
        InvalidateArrange();
    }

    /// <summary>Where the box shows its text, in the box's own measure: inside its scroll bars.</summary>
    private Rect View()
    {
        if (Find<ScrollContentPresenter>(_box) is not { } presenter) return Rect.Empty;
        return new Rect(presenter.TranslatePoint(new Point(0, 0), _box), presenter.RenderSize);
    }

    private static T? Find<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T found) return found;
            if (Find<T>(child) is { } deeper) return deeper;
        }

        return null;
    }

    /// <summary>Draws the lines in view: their characters in colour over the box, and their numbers beside it.</summary>
    private void Draw()
    {
        Lines();
        var view = View();
        var first = _box.GetFirstVisibleLineIndex();
        var last = _box.GetLastVisibleLineIndex();

        var typeface = new Typeface(_box.FontFamily, _box.FontStyle, _box.FontWeight, _box.FontStretch);
        var size = _box.FontSize;
        var mode = TextOptions.GetTextFormattingMode(_box);
        var perDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var culture = _box.Language.GetEquivalentCulture();
        FormattedText Words(string text, Brush brush) =>
            new(text, culture, FlowDirection.LeftToRight, typeface, size, brush, null, mode, perDip);

        var plain = UiKit.Res<Brush>("Ink");
        var numbers = UiKit.Res<Brush>("Muted");
        _selectionStart = _box.SelectionStart;
        _selectionEnd = _selectionStart + _box.SelectionLength;

        // A match the find bar found has the palette's colours for matches; any other selection has the plain
        // colour on the box's own selection.
        var marked = _matchStart >= 0 && _selectionStart == _matchStart && _selectionEnd == _matchStart + _matchLength;
        var mark = UiKit.Res<Brush>("Highlight");
        _selected = marked ? UiKit.Res<Brush>("OnHighlight") : plain;

        // Wide enough for the last line's number, and for two digits at least, with room before the numbers for
        // the pointer to a match: the strip is as wide with no match as with one.
        var digits = Math.Max(2, _starts.Length.ToString(CultureInfo.InvariantCulture).Length);
        var digit = Words("0", numbers).WidthIncludingTrailingWhitespace;
        const double pad = 10;
        const double lead = 6;
        var pointer = Math.Round(digit * 0.8);
        _numbers.Width = Math.Ceiling(lead + pointer + lead + digits * digit + pad);

        using var colours = _colours.Open();
        using var gutter = _numbers.Open();
        if (view.IsEmpty || first < 0 || last < first) return;

        _colours.ClipTo(view);
        _numbers.ClipTo(new Rect(0, view.Top, _numbers.Width, view.Height));

        for (var boxLine = first; boxLine <= last; boxLine++)
        {
            var start = _box.GetCharacterIndexFromLineIndex(boxLine);
            if (start < 0) continue;
            var edge = _box.GetRectFromCharacterIndex(start);
            if (edge.IsEmpty) continue;

            // The box's lines are the library's, unless the text has one of the rarer characters the box breaks a
            // line at; then the box's line is part of one of the library's, and is found by where it starts.
            var (line, column) = Place(start);
            var text = _lines[line];
            var end = Math.Min(text.Length, column + _box.GetLineLength(boxLine));

            if (column == 0)
            {
                var number = Words((line + 1).ToString(CultureInfo.InvariantCulture), numbers);
                gutter.DrawText(number, new Point(_numbers.Width - pad - number.Width, edge.Top));
                // The line of an error gone to.  A match on the same line draws its own pointer over this one.
                if (line == _errorLine) Pointer(gutter, UiKit.Res<Brush>("Danger"), edge, lead, pointer);
            }

            // The match: its fill, drawn before the line's characters, and the pointer where it starts.
            var matchFrom = Math.Max(_selectionStart, start);
            var matchTo = Math.Min(_selectionEnd, start - column + end);
            if (marked && matchFrom < matchTo)
            {
                var left = _box.GetRectFromCharacterIndex(matchFrom);
                var right = _box.GetRectFromCharacterIndex(matchTo - 1, true);
                if (!left.IsEmpty && !right.IsEmpty)
                    // Square, so that none of the box's own selection shows at its corners.
                    colours.DrawRectangle(mark, null, new Rect(left.TopLeft, right.BottomRight));

                if (matchFrom == _selectionStart) Pointer(gutter, mark, edge, lead, pointer);
            }

            var position = column;
            foreach (var span in _spans[line])
            {
                if (span.End <= position) continue;
                if (span.Start >= end) break;
                Run(colours, text, position, Math.Min(span.Start, end), plain, start - column, Words);
                Run(colours, text, Math.Max(span.Start, position), Math.Min(span.End, end), UiKit.Res<Brush>(BrushKey(span.Kind)), start - column, Words);
                position = Math.Min(span.End, end);
            }

            Run(colours, text, position, end, plain, start - column, Words);
        }
    }

    /// <summary>Draws the pointer before a line's number: a triangle that points at the line, as wide as
    /// <paramref name="width"/> and <paramref name="left"/> from the strip's edge.</summary>
    private static void Pointer(DrawingContext gutter, Brush brush, Rect line, double left, double width)
    {
        var middle = line.Top + line.Height / 2;
        var half = Math.Round(width * 0.75);
        var shape = new StreamGeometry();
        using (var figure = shape.Open())
        {
            figure.BeginFigure(new Point(left, middle - half), true, true);
            figure.LineTo(new Point(left + width, middle), true, false);
            figure.LineTo(new Point(left, middle + half), true, false);
        }

        shape.Freeze();
        gutter.DrawGeometry(brush, null, shape);
    }

    /// <summary>Draws a run of one line in its colour, and the part of it that is selected in the colour of selected
    /// text: the plain one, or a match's.</summary>
    private void Run(DrawingContext context, string line, int from, int to, Brush brush, int lineStart, Func<string, Brush, FormattedText> words)
    {
        if (from >= to) return;
        var selected = Math.Clamp(_selectionStart - lineStart, from, to);
        var unselected = Math.Clamp(_selectionEnd - lineStart, selected, to);
        Piece(context, line, from, selected, brush, lineStart, words);
        Piece(context, line, selected, unselected, _selected, lineStart, words);
        Piece(context, line, unselected, to, brush, lineStart, words);
    }

    /// <summary>Draws a run of one line where the box has its first character.  A tab is not drawn: what
    /// follows it is placed by the box again, so the width of a tab is the box's business alone.</summary>
    private void Piece(DrawingContext context, string line, int from, int to, Brush brush, int lineStart, Func<string, Brush, FormattedText> words)
    {
        while (from < to)
        {
            if (line[from] == '\t')
            {
                from++;
                continue;
            }

            var tab = line.IndexOf('\t', from, to - from);
            var until = tab < 0 ? to : tab;
            var piece = line[from..until];
            if (!string.IsNullOrWhiteSpace(piece))
            {
                var at = _box.GetRectFromCharacterIndex(lineStart + from);
                if (!at.IsEmpty) context.DrawText(words(piece, brush), at.TopLeft);
            }

            from = until;
        }
    }

    /// <summary>The palette's key for a kind of run: every one is in all three palettes (TDD 8.1).</summary>
    public static string BrushKey(ColourKind kind) => "Code" + kind;

    /// <summary>A layer the editor draws on: nothing in it takes the mouse or the keyboard.</summary>
    private sealed class Layer : FrameworkElement
    {
        private readonly DrawingVisual _visual = new();

        public Layer()
        {
            IsHitTestVisible = false;
            AddVisualChild(_visual);
        }

        protected override int VisualChildrenCount => 1;

        protected override Visual GetVisualChild(int index) => _visual;

        public DrawingContext Open() => _visual.RenderOpen();

        public void ClipTo(Rect area) => _visual.Clip = new RectangleGeometry(area);
    }
}
