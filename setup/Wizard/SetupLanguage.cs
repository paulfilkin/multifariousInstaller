using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Wizard;

/// <summary>Setup's language, and whether to ask.</summary>
/// <param name="Language">The language setup runs in, or the one the language dialog starts on.</param>
/// <param name="Ask">Show the language dialog.</param>
/// <param name="DialogLanguage">The language the dialog itself is in: the one matching Windows', which an earlier
/// installation's language doesn't change.</param>
public sealed record LanguageChoice(Language Language, bool Ask, Language DialogLanguage);

/// <summary>
/// Which of an installer's languages setup runs in (TDD 4.5): the one <c>/LANG</c> names, else the earlier
/// installation's, else the one matching Windows' display language, else the first in <c>[Languages]</c>.  The
/// dialog is shown when there are several languages, <c>/LANG</c> named none of them, and <c>ShowLanguageDialog</c>
/// is <c>yes</c>, which is Inno Setup's default, or <c>auto</c> with no language matching Windows'.
/// </summary>
public static class SetupLanguage
{
    /// <param name="asked">The name after <c>/LANG=</c>, or null.  A name that is none of the languages' is passed over.</param>
    /// <param name="previous">The language the earlier installation records, or null.</param>
    /// <param name="windowsLanguage">Windows' display language, as its language identifier.</param>
    public static LanguageChoice Choose(ScriptModel script, IReadOnlyList<Language> languages, string? asked, string? previous,
        int windowsLanguage)
    {
        if (Named(languages, asked) is { } named) return new LanguageChoice(named, false, named);

        var matching = Matching(languages, windowsLanguage);
        var start = Named(languages, previous) ?? matching ?? languages[0];
        var ask = languages.Count > 1 && (script.Directive("ShowLanguageDialog") ?? "yes").ToLowerInvariant() switch
        {
            "no" => false,
            "auto" => matching is null,
            _ => true,
        };

        return new LanguageChoice(start, ask, matching ?? languages[0]);
    }

    /// <summary>
    /// The language whose <c>LanguageID</c> is Windows' language, else the first with the same language whatever
    /// its country (the identifier's low ten bits); null when there is neither.
    /// </summary>
    public static Language? Matching(IReadOnlyList<Language> languages, int windowsLanguage)
    {
        if (windowsLanguage == 0) return null;

        return languages.FirstOrDefault(language => language.Options.Id == windowsLanguage)
               ?? languages.FirstOrDefault(language => language.Options.Id != 0 && (language.Options.Id & 0x3FF) == (windowsLanguage & 0x3FF));
    }

    private static Language? Named(IReadOnlyList<Language> languages, string? name) =>
        name is null ? null : languages.FirstOrDefault(language => language.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
}
