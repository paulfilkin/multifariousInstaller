using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MultifariousInstaller.Resources;

namespace MultifariousInstaller.Ui;

/// <summary>
/// The program's own message box (TDD 8.1), in place of Windows' one: its buttons in the interface language (Windows
/// words Yes and No in its own), the theme's colours, right to left in a right-to-left language, and the zoom.  Enter presses
/// the default button and Esc the one that changes nothing; Ctrl+C copies the title and message, as in Windows' box.
/// Screen readers hear the message with each button, as they do for Windows' box.  A question can word its own
/// buttons, "Save" and "Don't save" for one about unsaved changes, in place of Yes and No.
/// </summary>
public sealed class MessageDialog : Window
{
    private MessageBoxResult _result;

    /// <param name="owner">The window it opens over, whose monitor it is kept to (TDD 8.3); with none it opens in the
    /// middle of the screen and is kept to the main monitor.</param>
    private MessageDialog(Window? owner, string text, string title, IReadOnlyList<(MessageBoxResult Result, string Label)> buttons, MessageBoxImage image, MessageBoxResult defaultResult)
    {
        Title = title;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        if (owner is not null) Owner = owner;
        WindowStartupLocation = owner is not null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
        ShowInTaskbar = owner is null;
        UseLayoutRounding = true;
        UiKit.Typeface(this);
        this.Themed(BackgroundProperty, "Surface");
        this.Themed(ForegroundProperty, "Ink");
        ThemeManager.ApplyTitleBar(this);
        LanguageManager.Prepare(this);
        AutomationProperties.SetHelpText(this, text);

        // Closed without a button (the title bar, Alt+F4): the answer that changes nothing.
        var cancel = buttons.Any(b => b.Result == MessageBoxResult.Cancel) ? MessageBoxResult.Cancel
            : buttons.Any(b => b.Result == MessageBoxResult.No) ? MessageBoxResult.No
            : buttons[^1].Result;
        _result = cancel;

        var message = new TextBlock
        {
            Text = text,
            TextWrapping = TextWrapping.Wrap,
            // A line no wider than reads easily, and never wider than the monitor the box opens on at the zoom in use.
            MaxWidth = Math.Min(440, Zoom.Limit(owner).Width * 0.8 / Zoom.Transform.ScaleX),
            VerticalAlignment = VerticalAlignment.Center,
        };
        message.SetResourceReference(TextBlock.StyleProperty, "Body");

        var body = new DockPanel { Margin = new Thickness(24, 22, 24, 0), LastChildFill = true };
        if (IconOf(image) is { } icon)
        {
            var (geometry, colour) = icon;
            var path = UiKit.Icon(geometry, 30);
            path.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, colour);
            path.VerticalAlignment = VerticalAlignment.Top;
            path.Margin = new Thickness(0, 0, 16, 0);
            DockPanel.SetDock(path, Dock.Left);
            body.Children.Add(path);
        }
        body.Children.Add(message);

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(24, 22, 24, 20) };
        Button? first = null, chosen = null;
        foreach (var (result, label) in buttons)
        {
            var isDefault = result == defaultResult;
            var button = UiKit.Button(isDefault ? "PrimaryButton" : "SecondaryButton", label, (_, _) => { _result = result; Close(); });
            button.MinWidth = 90;
            button.IsDefault = isDefault;
            button.IsCancel = result == cancel;
            if (row.Children.Count > 0) button.Margin = new Thickness(8, 0, 0, 0);
            // Read out with the button, as screen readers do with Windows' own box.
            AutomationProperties.SetHelpText(button, text);
            row.Children.Add(button);
            first ??= button;
            if (isDefault) chosen = button;
        }
        // No default among the buttons (a caller's mistake): the first one is.
        if (chosen is null && first is not null)
        {
            first.IsDefault = true;
            first.Style = UiKit.Res<Style>("PrimaryButton");
            chosen = first;
        }

        // The window is held to its monitor (Zoom.Prepare), so a long message at a high zoom can be taller than it:
        // the message scrolls, and the buttons stay below it.
        var panel = new Grid();
        panel.RowDefinitions.Add(new RowDefinition());
        panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var area = UiKit.Scrolling(body, title);
        Grid.SetRow(row, 1);
        panel.Children.Add(area);
        panel.Children.Add(row);
        Content = panel;
        Zoom.Prepare(this);

        Loaded += (_, _) => chosen?.Focus();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                try { Clipboard.SetText(title + Environment.NewLine + Environment.NewLine + text); }
                catch (System.Runtime.InteropServices.ExternalException) { /* the clipboard is busy: nothing copied */ }
                e.Handled = true;
            }
        };
    }

    /// <summary>
    /// Shows a message and waits for the answer, like <see cref="MessageBox.Show(Window, string, string, MessageBoxButton, MessageBoxImage, MessageBoxResult)"/>.
    /// Centred on <paramref name="owner"/>, or on the main window when there is none, or on the screen.
    /// </summary>
    public static MessageBoxResult Show(Window? owner, string text, string title, MessageBoxButton buttons = MessageBoxButton.OK,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) =>
        Show(owner, text, title, [.. ButtonsOf(buttons)], image, defaultResult);

    /// <summary>
    /// Shows a message whose buttons have words of their own, in the order given, and waits for the answer: the result
    /// of the button pressed.  Closing the box without a button answers Cancel where there is one, or else No, or
    /// else the last button.
    /// </summary>
    public static MessageBoxResult Show(Window? owner, string text, string title, IReadOnlyList<(MessageBoxResult Result, string Label)> buttons,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None)
    {
        // The owner is settled before the box is made: its monitor gives the box its limits.
        owner ??= Application.Current?.MainWindow is { IsVisible: true } main ? main : null;
        var dialog = Make(owner, text, title, buttons, image, defaultResult);
        dialog.ShowDialog();
        return dialog._result;
    }

    /// <summary>The box for a message, not yet shown: what Show shows, and what a check's picture is of (TDD 9.2).</summary>
    public static MessageDialog Make(Window? owner, string text, string title, IReadOnlyList<(MessageBoxResult Result, string Label)> buttons,
        MessageBoxImage image = MessageBoxImage.None, MessageBoxResult defaultResult = MessageBoxResult.None) =>
        new MessageDialog(owner, text, title, buttons, image, defaultResult);

    /// <summary>The buttons, in Windows' order (the interface mirrors them right to left).</summary>
    private static IEnumerable<(MessageBoxResult, string)> ButtonsOf(MessageBoxButton buttons) => buttons switch
    {
        MessageBoxButton.OKCancel => [(MessageBoxResult.OK, Strings.Common_OK), (MessageBoxResult.Cancel, Strings.Common_Cancel)],
        MessageBoxButton.YesNo => [(MessageBoxResult.Yes, Strings.Common_Yes), (MessageBoxResult.No, Strings.Common_No)],
        MessageBoxButton.YesNoCancel => [(MessageBoxResult.Yes, Strings.Common_Yes), (MessageBoxResult.No, Strings.Common_No), (MessageBoxResult.Cancel, Strings.Common_Cancel)],
        _ => [(MessageBoxResult.OK, Strings.Common_OK)],
    };

    /// <summary>The icon and its colour; none for <see cref="MessageBoxImage.None"/>.</summary>
    private static (string, string)? IconOf(MessageBoxImage image) => image switch
    {
        MessageBoxImage.Warning => ("Warning", "Warning"),
        MessageBoxImage.Error => ("Warning", "Danger"),
        MessageBoxImage.Question => ("Question", "Brand"),
        MessageBoxImage.Information => ("Info", "Brand"),
        _ => null,
    };
}
