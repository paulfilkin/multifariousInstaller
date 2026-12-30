using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using MultifariousInstaller.Resources;

namespace MultifariousInstaller.Ui;

/// <summary>Menu › About: the name, version, copyright and support link.</summary>
public sealed class AboutWindow : Window
{
    private const string SupportUrl = "https://multifarious.filkin.com/";

    public AboutWindow()
    {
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

        var panel = new StackPanel { Margin = new Thickness(32, 28, 32, 24) };
        panel.Children.Add(new TextBlock { Text = Strings.App_Name, Style = UiKit.Res<Style>("H1"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 2) });
        panel.Children.Add(new TextBlock { Text = string.Format(Strings.About_Version, MainWindow.Version), Style = UiKit.Res<Style>("Caption"), HorizontalAlignment = HorizontalAlignment.Center });
        panel.Children.Add(new TextBlock { Text = Strings.App_Description, Style = UiKit.Res<Style>("Body"), TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 18, 0, 18) });

        var link = new Hyperlink(new Run(Strings.About_Support)) { NavigateUri = new Uri(SupportUrl) };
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
        panel.Children.Add(close);

        Content = panel;
        // Zoom (TDD 8.3): this window follows the zoom the person has chosen.
        Zoom.Prepare(this);
    }
}
