using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Tests;

/// <summary>
/// A script's model, or its languages, as lines of text, so two can be compared whole and a difference shows as the
/// line that differs.
/// </summary>
internal static class ModelText
{
    /// <param name="forData">Write each file's path as an installer's data records it: relative to the script's
    /// folder (TDD 7.2).  For the model a script was read into, to compare with the one an installer carries.</param>
    public static List<string> Lines(ScriptModel script, bool forData)
    {
        var folder = script.Folder;
        string Place(Origin origin) => $"{(forData ? ContentsList.PathInData(origin.File, folder) : origin.File)}({origin.Line})";

        var lines = new List<string> { "File " + (forData ? ContentsList.PathInData(script.File, folder) : script.File) };
        lines.AddRange(script.Setup.Values.OrderBy(directive => directive.Name, StringComparer.OrdinalIgnoreCase)
            .Select(directive => $"Setup {Place(directive.Origin)} {directive.Name}={directive.Value}"));
        lines.AddRange(script.Languages.Select(entry => $"Language {Place(entry.Origin)} {entry.Name}|{entry.MessagesFile}"));
        lines.AddRange(script.CustomMessages.Select(entry => $"CustomMessage {Place(entry.Origin)} {entry.Language ?? "<all>"}|{entry.Name}|{entry.Text}"));
        lines.AddRange(script.Tasks.Select(entry => $"Task {Place(entry.Origin)} {entry.Name}|{entry.Description}|{entry.GroupDescription ?? "<none>"}|{entry.Unchecked}"));
        lines.AddRange(script.Files.Select(entry => $"File {Place(entry.Origin)} {entry.Source}|{entry.DestDir}|{entry.Flags}"));
        lines.AddRange(script.Icons.Select(entry =>
            $"Icon {Place(entry.Origin)} {entry.Name}|{entry.Filename}|{entry.WorkingDir ?? "<none>"}|{entry.IconFilename ?? "<none>"}|{entry.Parameters ?? "<none>"}|{entry.Comment ?? "<none>"}|{entry.Tasks?.ToString() ?? "<none>"}"));
        lines.AddRange(script.Registry.Select(entry =>
            $"Registry {Place(entry.Origin)} {entry.Root}|{entry.Subkey}|{entry.ValueType}|{entry.ValueName ?? "<none>"}|{entry.ValueData ?? "<none>"}|{entry.Flags}|{entry.Tasks?.ToString() ?? "<none>"}"));
        lines.AddRange(script.Run.Select(entry => $"Run {Place(entry.Origin)} {entry.Filename}|{entry.Description ?? "<none>"}|{entry.Flags}|{entry.Check?.ToString() ?? "<none>"}"));
        lines.AddRange(script.InstallDelete.Select(entry => $"InstallDelete {Place(entry.Origin)} {entry.Type}|{entry.Name}"));
        lines.AddRange(script.UninstallDelete.Select(entry => $"UninstallDelete {Place(entry.Origin)} {entry.Type}|{entry.Name}"));
        lines.AddRange(script.Code.Select(line => $"Code {Place(line.Origin)} {line.Text}"));
        lines.AddRange(script.CustomMessageUses.Select(use => $"Use {Place(use.Origin)} {use.Name}"));
        return lines;
    }

    public static List<string> Lines(IReadOnlyList<Language> languages)
    {
        var lines = new List<string>();
        foreach (var language in languages)
        {
            var options = language.Options;
            lines.Add($"Language {language.Name}|{options.Name}|{options.Id}|{options.CodePage}|{options.RightToLeft}");
            lines.AddRange(Sorted(options.Fonts).Select(font => $"  Font {font.Key}={font.Value}"));
            lines.AddRange(Sorted(language.Messages).Select(message => $"  Message {message.Key}={message.Value}"));
            lines.AddRange(Sorted(language.CustomMessages).Select(message => $"  CustomMessage {message.Key}={message.Value}"));
        }

        return lines;
    }

    private static IEnumerable<KeyValuePair<string, string>> Sorted(IReadOnlyDictionary<string, string> texts) =>
        texts.OrderBy(text => text.Key, StringComparer.OrdinalIgnoreCase);
}
