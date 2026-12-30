namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// Every error the script reader gives, with its id and its text.  The texts are English and are all here, so they can
/// move to resources in one step when they are translated.  Each names the feature, and its <see cref="Origin"/> the
/// file and line.  Ids: 0xx the file, 1xx the preprocessor, 2xx sections and parameters, 3xx <c>[Setup]</c>, 4xx
/// constants, 5xx <c>Tasks</c> and <c>Check</c>, 6xx message files and languages.
/// </summary>
internal static class ScriptErrors
{
    // The file

    public static ScriptError ScriptNotFound(string file) =>
        new("MI001", new Origin(file, 0), "The script was not found.");

    public static ScriptError NotUtf8(string file) =>
        new("MI002", new Origin(file, 0), "The file is not valid UTF-8. Save it as UTF-8.");

    public static ScriptError Utf16(string file) =>
        new("MI003", new Origin(file, 0), "The file is UTF-16, which is not supported. Save it as UTF-8.");

    // The preprocessor (TDD 4.1)

    public static ScriptError UnknownPreprocessorLine(Origin at, string text) =>
        new("MI101", at, $"The preprocessor line '{text}' is not supported. Supported: #define, #ifndef, #endif and #include.");

    public static ScriptError DefineSyntax(Origin at) =>
        new("MI102", at, "#define takes a name, or a name and a value in double quotes. Expressions are not supported.");

    public static ScriptError IfndefSyntax(Origin at) =>
        new("MI103", at, "#ifndef takes one name.");

    public static ScriptError EndifSyntax(Origin at) =>
        new("MI104", at, "#endif takes nothing after it.");

    public static ScriptError EndifWithoutIfndef(Origin at) =>
        new("MI105", at, "#endif has no #ifndef before it in this file.");

    public static ScriptError IfndefNotClosed(Origin at) =>
        new("MI106", at, "#ifndef has no #endif in this file.");

    public static ScriptError IncludeSyntax(Origin at) =>
        new("MI107", at, "#include takes a file name in double quotes.");

    public static ScriptError IncludePrefix(Origin at, string name) =>
        new("MI108", at, $"#include \"{name}\": a file name starting 'compiler:' or 'userdocs:' is not supported in #include.");

    public static ScriptError IncludeNotFound(Origin at, string name) =>
        new("MI109", at, $"#include \"{name}\": the file was not found.");

    public static ScriptError IncludeLoop(Origin at, string name) =>
        new("MI110", at, $"#include \"{name}\": the file includes itself.");

    public static ScriptError UndefinedName(Origin at, string name) =>
        new("MI111", at, $"{{#{name}}}: the name '{name}' is not defined.");

    public static ScriptError SubstitutionSyntax(Origin at) =>
        new("MI112", at, "'{#' takes one name and a closing '}'. Expressions are not supported.");

    // Sections and parameters (TDD 4.2)

    public static ScriptError UnknownSection(Origin at, string name) =>
        new("MI201", at, $"The [{name}] section is not supported.");

    public static ScriptError TextBeforeSection(Origin at) =>
        new("MI202", at, "This line is before the first section. Only comments and preprocessor lines can be there.");

    public static ScriptError ParameterSyntax(Origin at, string text) =>
        new("MI203", at, $"'{text}' is not a parameter. A parameter is written Name: value, with ';' between parameters.");

    public static ScriptError QuoteNotClosed(Origin at, string parameter) =>
        new("MI204", at, $"The value of '{parameter}' starts with a double quote and has no closing one.");

    public static ScriptError TextAfterQuote(Origin at, string parameter) =>
        new("MI205", at, $"The value of '{parameter}' has text after its closing double quote. Write a double quote inside a value as \"\".");

    public static ScriptError UnknownParameter(Origin at, string section, string parameter) =>
        new("MI206", at, $"The parameter '{parameter}' is not supported in [{section}].");

    public static ScriptError DuplicateParameter(Origin at, string parameter) =>
        new("MI207", at, $"The parameter '{parameter}' is given twice.");

    public static ScriptError MissingParameter(Origin at, string section, string parameter) =>
        new("MI208", at, $"A [{section}] entry needs the parameter '{parameter}'.");

    public static ScriptError UnknownFlag(Origin at, string section, string flag) =>
        new("MI209", at, $"The flag '{flag}' is not supported in [{section}].");

    public static ScriptError UnknownValue(Origin at, string section, string parameter, string value, string accepted) =>
        new("MI210", at, $"'{value}' is not supported for '{parameter}' in [{section}]. Supported: {accepted}.");

    public static ScriptError CustomMessageSyntax(Origin at) =>
        new("MI211", at, "A [CustomMessages] line is written Name=text, or language.Name=text for one language.");

    public static ScriptError UnknownLanguage(Origin at, string language) =>
        new("MI212", at, $"The language '{language}' is not in [Languages].");

    public static ScriptError UnknownTask(Origin at, string task) =>
        new("MI213", at, $"The task '{task}' is not in [Tasks].");

    // [Setup] (TDD 4.3)

    public static ScriptError DirectiveSyntax(Origin at) =>
        new("MI301", at, "A [Setup] line is written Name=value.");

    public static ScriptError UnknownDirective(Origin at, string name) =>
        new("MI302", at, $"The [Setup] directive '{name}' is not supported.");

    public static ScriptError DuplicateDirective(Origin at, string name, int firstLine) =>
        new("MI303", at, $"The [Setup] directive '{name}' is already set, on line {firstLine}.");

    public static ScriptError DirectiveValue(Origin at, string name, string value, string accepted) =>
        new("MI304", at, $"'{value}' is not supported for the [Setup] directive '{name}'. Supported: {accepted}.");

    // Constants (TDD 4.4)

    public static ScriptError UnknownConstant(Origin at, string constant) =>
        new("MI401", at, $"The constant '{{{constant}}}' is not supported.");

    public static ScriptError ConstantNotClosed(Origin at) =>
        new("MI402", at, "A '{' has no closing '}'. Write a brace that is not a constant as '{{'.");

    public static ScriptError ConstantSyntax(Origin at, string constant) =>
        new("MI403", at, $"The constant '{{{constant}}}' has no name after the colon.");

    // Tasks and Check (TDD 4.2)

    public static ScriptError ConditionSyntax(Origin at, string parameter, string text) =>
        new("MI501", at, $"'{text}' can't be read as a value of '{parameter}'. It takes names with 'not', 'and', 'or' and brackets.");

    public static ScriptError CheckArguments(Origin at, string function) =>
        new("MI502", at, $"Check: the function '{function}' is called with arguments, which is not supported.");

    // Message files and languages (TDD 4.5)

    public static ScriptError MessagesFileNotFound(Origin at, string name) =>
        new("MI601", at, $"MessagesFile: the file '{name}' was not found.");

    public static ScriptError DefaultMessagesNotFound(string file) =>
        new("MI602", new Origin(file, 0), "Default.isl, which every language starts from, was not found in the compiler's folder.");

    public static ScriptError SeveralMessagesFiles(Origin at) =>
        new("MI603", at, "MessagesFile: more than one file for a language is not supported.");

    public static ScriptError MessageFileSection(Origin at, string name) =>
        new("MI604", at, $"The [{name}] section is not supported in a message file. Supported: [LangOptions], [Messages] and [CustomMessages].");

    public static ScriptError MessageLineSyntax(Origin at) =>
        new("MI605", at, "A line of a message file is written Name=text.");

    public static ScriptError MessageBeforeSection(Origin at) =>
        new("MI606", at, "This line is before the first section. Only comments can be there.");

    public static ScriptError UnknownMessage(Origin at, string name) =>
        new("MI607", at, $"The message '{name}' is not one of Default.isl's.");

    public static ScriptError DuplicateMessage(Origin at, string section, string name, int firstLine) =>
        new("MI608", at, $"'{name}' is already set in [{section}], on line {firstLine}.");

    public static ScriptError UnknownLanguageOption(Origin at, string name) =>
        new("MI609", at, $"The [LangOptions] entry '{name}' is not supported.");

    public static ScriptError LanguageOptionValue(Origin at, string name, string value, string accepted) =>
        new("MI610", at, $"'{value}' is not supported for the [LangOptions] entry '{name}'. It takes {accepted}.");

    public static ScriptError CustomMessageMissing(Origin at, string name, IReadOnlyList<string> languages) =>
        new("MI611", at, languages.Count == 1
            ? $"{{cm:{name}}}: the language '{languages[0]}' has no custom message '{name}'."
            : $"{{cm:{name}}}: the languages '{string.Join("', '", languages)}' have no custom message '{name}'.");

    public static ScriptError DuplicateLanguage(Origin at, string name, int firstLine) =>
        new("MI612", at, $"The language '{name}' is already in [Languages], on line {firstLine}.");
}
