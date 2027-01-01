using System.Globalization;
using System.Text;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// <c>/CHECKPAGES="folder"</c> (TDD 9.2): every page the wizard has, made from the installer's own script and
/// languages, with a picture of each saved in the folder and <c>pages.txt</c> beside them listing each page's
/// controls in the order Tab takes, with the name a screen reader is given.  Nothing is installed, and the pages are
/// as a first installation shows them, whatever is on the computer.  Before them come the language dialog, for an
/// installer with several languages, and the question of who to install for, for a script that has it asked.  The
/// last picture is the window of a <c>/SILENT</c> installation.  <c>/LANG</c> chooses the language and <c>/CHECKSCALE</c> the scale.  Given to an
/// uninstaller, it saves a picture of the uninstaller's window, in the language of its record.
/// </summary>
internal static class PagePictures
{
    /// <summary>How long a window is given to be drawn before its picture is taken.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(150);

    /// <returns>0 when every picture and the list were saved, 1 otherwise.</returns>
    public static int Run(InstallerPackage package, SetupCommandLine line, string program)
    {
        try
        {
            if (!Windows.Register()) return 1;

            var pictures = new Pictures(line.CheckPages!);
            // The pages are those of the script's own way of installing, for all users or for one person (TDD 5.4).
            var allUsers = InstallMode.ScriptsOwn(package.Script);
            using var places = new WindowsPlaces(allUsers, program);
            var choice = SetupLanguage.Choose(package.Script, package.Languages, line.Language, previous: null, Win32.GetUserDefaultUILanguage());

            if (package.Languages.Count > 1)
            {
                var dialog = new LanguageDialog(choice.DialogLanguage, package.Languages, choice.Language, line.CheckScale);
                pictures.Take(dialog.Window, "language");
                dialog.Close();
            }

            // The question of who to install for, where the script has it asked, as someone without administrator
            // rights meets it, whoever takes the picture.
            if (InstallMode.AllowsQuestion(package.Script))
            {
                var name = new WizardTexts(package.Script, choice.Language, new SetupConstants(places, choice.Language, line.Parameters)).AppName;
                var question = new InstallModeDialog(choice.Language, name, allUsers, elevates: true, line.CheckScale);
                pictures.Take(question.Window, "installmode");
                question.Close();
            }

            var wizard = new WizardWindow(package, places, choice.Language, previous: null, line, program, log: null, WizardPages.All, line.CheckScale);
            foreach (var page in WizardPages.All)
            {
                wizard.Preview(page);
                pictures.Take(wizard.Window, page.ToString().ToLowerInvariant());
            }

            Win32.DestroyWindow(wizard.Window);

            // A /SILENT installation's window: the Installing page alone (TDD 6.2).
            var silent = new WizardWindow(package, places, choice.Language, previous: null, line, program, log: null, [WizardPage.Installing], line.CheckScale);
            silent.Preview(WizardPage.Installing);
            pictures.Take(silent.Window, "silent");
            Win32.DestroyWindow(silent.Window);

            return pictures.Finish(choice.Language);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 1;
        }
    }

    /// <summary>The uninstaller's window, from an installation's record.  Nothing is removed.</summary>
    /// <returns>0 when the picture and the list were saved, 1 otherwise.</returns>
    public static int Run(UninstallRecord record, SetupCommandLine line)
    {
        try
        {
            if (!Windows.Register()) return 1;

            var pictures = new Pictures(line.CheckPages!);
            var window = new UninstallWindow(record, line.CheckScale);
            window.Preview();
            pictures.Take(window.Window, "uninstalling");
            Win32.DestroyWindow(window.Window);
            return pictures.Finish(record.Language);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return 1;
        }
    }

    /// <summary>The pictures of one run, numbered in the order they are taken, and the list that goes with them.</summary>
    private sealed class Pictures
    {
        private readonly string folder;
        private readonly StringBuilder report = new();
        private int number;
        private int unnamed;
        private bool saved = true;

        public Pictures(string folder)
        {
            this.folder = Path.GetFullPath(folder);
            Directory.CreateDirectory(this.folder);
        }

        public void Take(nint window, string name)
        {
            Win32.ShowWindow(window, Win32.SwShowNoActivate);
            Win32.SetWindowPos(window, Win32.HwndBottom, 0, 0, 0, 0, Win32.SwpNoMove | Win32.SwpNoSize | Win32.SwpNoActivate);
            Win32.RedrawWindow(window, 0, 0, Win32.RdwInvalidate | Win32.RdwErase | Win32.RdwAllChildren | Win32.RdwUpdateNow);
            Windows.Pump();
            Thread.Sleep(Settle);
            Windows.Pump();

            var file = string.Create(CultureInfo.InvariantCulture, $"{number:00}-{name}.png");
            saved &= Picture.Save(window, Path.Combine(folder, file));
            report.Append("== ").Append(file).Append("\r\n");
            unnamed += PageReport.Write(window, report);
            report.Append("\r\n");
            number++;
        }

        /// <summary>Writes the list.  Gives 0 when it and every picture were saved, 1 otherwise.</summary>
        public int Finish(Language language)
        {
            report.Append("Language: ").Append(language.Name).Append(language.Options.RightToLeft ? ", right to left" : "").Append("\r\n");
            report.Append("Controls a person can reach that have no name: ").Append(unnamed.ToString(CultureInfo.InvariantCulture)).Append("\r\n");
            File.WriteAllText(Path.Combine(folder, "pages.txt"), report.ToString(), new UTF8Encoding(false));
            return saved ? 0 : 1;
        }
    }
}

/// <summary>
/// What a window holds, for <c>pages.txt</c>: each control that is shown, in the order Tab takes, with its kind, the
/// name a screen reader is given, the key marked in its text, and whether Tab stops at it.  A box, a list or a
/// progress bar has no text of its own, and is named by the text before it, which is Windows' own rule.
/// </summary>
internal static class PageReport
{
    /// <returns>How many controls Tab stops at have no name.</returns>
    public static int Write(nint window, StringBuilder report)
    {
        report.Append("Window \"").Append(Windows.Text(window)).Append("\"\r\n");
        var lastText = "";
        return Children(window, report, "  ", ref lastText);
    }

    private static int Children(nint parent, StringBuilder report, string indent, ref string lastText)
    {
        var unnamed = 0;
        for (var child = Win32.GetWindow(parent, Win32.GwChild); child != 0; child = Win32.GetWindow(child, Win32.GwNext))
        {
            var style = (uint)Win32.GetWindowLongPtr(child, Win32.GwlStyle);
            if ((style & Win32.WsVisible) == 0) continue;

            var className = Windows.ClassName(child);
            var text = Windows.Text(child);
            var kind = Kind(className, style);
            if (kind is null) continue;

            if (className == Windows.PanelClass)
            {
                report.Append(indent).Append("Panel\r\n");
                unnamed += Children(child, report, indent + "  ", ref lastText);
                continue;
            }

            var named = kind is "Box" or "Read-only box" or "List" or "Progress bar" ? lastText : WizardTexts.WithoutKey(text);
            if (kind == "Text") lastText = text;

            // Of a group of choices Tab stops at the one chosen, and the arrow keys reach the others.
            var stops = (style & Win32.WsTabStop) != 0 && kind != "Text";
            report.Append(indent).Append(kind.PadRight(14)).Append('"').Append(OneLine(named)).Append('"');
            if (Key(text) is { } key && kind is "Button" or "Tick box" or "Choice") report.Append("  key ").Append(key);
            if (kind == "Tick box") report.Append(Windows.IsTicked(child) ? "  ticked" : "  not ticked");
            if (kind == "Choice") report.Append(Windows.IsTicked(child) ? "  chosen" : "  not chosen");
            if (stops) report.Append("  tab stop");
            if ((style & Win32.WsDisabled) != 0) report.Append("  disabled");
            if (kind is "Box" or "Read-only box") report.Append("  holds \"").Append(OneLine(text)).Append('"');
            if (stops && named.Length == 0)
            {
                report.Append("  NO NAME");
                unnamed++;
            }

            report.Append("\r\n");
        }

        return unnamed;
    }

    /// <summary>What a control is, in a word or two; null for one that is only drawing.</summary>
    private static string? Kind(string className, uint style) => className.ToUpperInvariant() switch
    {
        "STATIC" => (style & 0x1F) is Win32.SsIcon or Win32.SsEtchedHorz ? null : "Text",
        "BUTTON" => (style & 0xF) switch
        {
            Win32.BsAutoCheckBox => "Tick box",
            Win32.BsAutoRadioButton => "Choice",
            _ => "Button",
        },
        "EDIT" => (style & Win32.EsReadOnly) != 0 ? "Read-only box" : "Box",
        "COMBOBOX" => "List",
        "MSCTLS_PROGRESS32" => "Progress bar",
        _ => className == Windows.PanelClass ? "Panel" : className,
    };

    /// <summary>The key a text marks with <c>&amp;</c>, in upper case; null when it marks none.</summary>
    private static string? Key(string text)
    {
        for (var i = 0; i + 1 < text.Length; i++)
        {
            if (text[i] != '&') continue;
            if (text[i + 1] != '&') return text[i + 1].ToString().ToUpperInvariant();

            i++;
        }

        return null;
    }

    private static string OneLine(string text) => text.Replace("\r\n", " / ").Replace('\n', ' ');
}
