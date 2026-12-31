using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>
/// The wizard's texts (TDD 5.1): the messages of setup's language with the application's name put in where a message
/// has <c>[name]</c> or <c>[name/ver]</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class WizardTexts(ScriptModel script, Language language, SetupConstants constants)
{
    private const long Megabyte = 1024 * 1024;

    public Language Language => language;

    /// <summary><c>AppName</c>, for <c>[name]</c>.</summary>
    public string AppName { get; } = constants.Expand(script.Directive("AppName") ?? "");

    /// <summary><c>AppVerName</c>, for <c>[name/ver]</c>; without one, the language's "name version number" text,
    /// which is Inno Setup's default for it.</summary>
    public string AppVerName { get; } = script.Directive("AppVerName") is { Length: > 0 } given
        ? constants.Expand(given)
        : language.CustomMessage("NameAndVersion", constants.Expand(script.Directive("AppName") ?? ""),
            constants.Expand(script.Directive("AppVersion") ?? ""));

    /// <summary>The window's title: "Setup - name".</summary>
    public string WindowTitle => Message("SetupWindowTitle", AppName);

    /// <summary>A message with its arguments and the application's name put in.</summary>
    public string Message(string id, params IReadOnlyList<string> arguments) => Fill(language.Message(id, arguments));

    /// <summary>A text with <c>[name]</c> and <c>[name/ver]</c> replaced.</summary>
    public string Fill(string text) =>
        text.Contains('[') ? text.Replace("[name/ver]", AppVerName).Replace("[name]", AppName) : text;

    /// <summary>The Select Destination Location page's line about the space the installation needs, in megabytes
    /// to one decimal place, or in gigabytes from 1 GB up.</summary>
    public string SpaceNeeded(long bytes)
    {
        var megabytes = Math.Ceiling(bytes * 10.0 / Megabyte) / 10;
        return megabytes >= 1024
            ? Message("DiskSpaceGBLabel").Replace("[gb]", Number(Math.Ceiling(megabytes * 10 / 1024) / 10))
            : Message("DiskSpaceMBLabel").Replace("[mb]", Number(megabytes));
    }

    /// <summary>The Finished page's text: the one about the shortcuts when the installation made any in a Start
    /// menu folder, the plain one otherwise.</summary>
    public string Finished(bool shortcutsMade) => Message(shortcutsMade ? "FinishedLabel" : "FinishedLabelNoIcons");

    /// <summary>
    /// A button's or a tick box's text without the <c>&amp;</c> that marks its key: "&amp;Next >" is "Next >", and
    /// <c>&amp;&amp;</c> is one <c>&amp;</c>.  It is what a screen reader is given, and what the Ready page lists.
    /// </summary>
    public static string WithoutKey(string text)
    {
        if (!text.Contains('&')) return text;

        var result = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] != '&')
            {
                result.Append(text[i]);
            }
            else if (i + 1 < text.Length && text[i + 1] == '&')
            {
                result.Append('&');
                i++;
            }
        }

        return result.ToString();
    }

    private static string Number(double value) => value.ToString("0.0", CultureInfo.InvariantCulture);
}
