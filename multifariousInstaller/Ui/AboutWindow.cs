using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MultifariousInstaller.Resources;

namespace MultifariousInstaller.Ui;

/// <summary>Menu › About: the mark, the name, version, copyright and support link.</summary>
public sealed class AboutWindow : Window
{
    private const string SupportUrl = "https://multifarious.filkin.com/";

    /// <summary>The program's icon, as the project has it among the interface's resources.</summary>
    private const string IconFile = "pack://application:,,,/Resources/multifariousInstaller.ico";

    private const double MarkSize = 72;

    /// <param name="owner">The window it opens over, whose monitor it is kept to (TDD 8.3); none for a check's
    /// picture.</param>
    public AboutWindow(Window? owner = null)
    {
        if (owner is not null) Owner = owner;
        Title = Strings.About_Title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        UseLayoutRounding = true;
        UiKit.Typeface(this);
        this.Themed(BackgroundProperty, "Surface");
        this.Themed(ForegroundProperty, "Ink");
        ThemeManager.ApplyTitleBar(this);
        LanguageManager.Prepare(this);

        var panel = new StackPanel { Margin = new Thickness(32, 28, 32, 0) };
        panel.Children.Add(Mark());
        panel.Children.Add(new TextBlock { Text = Strings.App_Name, Style = UiKit.Res<Style>("H1"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
        panel.Children.Add(new TextBlock { Text = string.Format(Strings.About_Version, MainWindow.Version), Style = UiKit.Res<Style>("Caption"), HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = Strings.App_Description, Style = UiKit.Res<Style>("Body"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18, 0, 18) });

        var link = new Hyperlink(new Run(Strings.About_Support)) { NavigateUri = new Uri(SupportUrl) };
        // The palette's colour for a link, which a contrast theme takes from Windows' own.  Fluent's colour for a link
        // follows the theme of Windows, not the palette in use.
        link.SetResourceReference(TextElement.ForegroundProperty, "Link");
        link.RequestNavigate += (_, e) =>
        {
            Process.Start(new ProcessStartInfo { FileName = e.Uri.AbsoluteUri, UseShellExecute = true });
            e.Handled = true;
        };
        panel.Children.Add(new TextBlock(link) { HorizontalAlignment = HorizontalAlignment.Center, FlowDirection = FlowDirection.LeftToRight });
        panel.Children.Add(new TextBlock { Text = string.Format(Strings.About_Copyright, DateTime.Now.Year), Style = UiKit.Res<Style>("Caption"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 20) });

        var close = UiKit.Button("PrimaryButton", Strings.About_Close, (_, _) => Close());
        close.IsDefault = true;
        close.IsCancel = true;
        close.MinWidth = 110;
        close.HorizontalAlignment = HorizontalAlignment.Center;
        close.Margin = new Thickness(32, 0, 32, 24);

        // The window is held to its monitor (Zoom.Prepare), so at a high zoom it can be shorter than its content:
        // the content scrolls, and Close stays below it.
        var rows = new Grid();
        rows.RowDefinitions.Add(new RowDefinition());
        rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var area = UiKit.Scrolling(panel, Strings.About_Title);
        Grid.SetRow(close, 1);
        rows.Children.Add(area);
        rows.Children.Add(close);

        // The room round the content is inside a page with the window's background, not a margin outside it, so a
        // check picture, which is of the content, has all of it (TDD 9.2).
        var page = new Border { Child = rows };
        page.Themed(Border.BackgroundProperty, "Surface");
        Content = page;
        // Zoom (TDD 8.3): this window follows the zoom the person has chosen.
        Zoom.Prepare(this);
    }

    /// <summary>
    /// The program's mark (TDD 8.1): the largest picture in the program's icon, so there is one piece of artwork.  It is
    /// decoration beside the program's name, and is drawn as a background, which gives a screen reader no picture
    /// without a name.  It reads the same way round in every language.
    /// </summary>
    private static Border Mark()
    {
        var icon = BitmapDecoder.Create(new Uri(IconFile), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        var largest = icon.Frames.OrderByDescending(frame => frame.PixelWidth).First();
        var mark = new Border
        {
            Width = MarkSize,
            Height = MarkSize,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 14),
            FlowDirection = FlowDirection.LeftToRight,
            Background = new ImageBrush(largest) { Stretch = Stretch.Uniform },
        };
        RenderOptions.SetBitmapScalingMode(mark, BitmapScalingMode.HighQuality);
        return mark;
    }
}
