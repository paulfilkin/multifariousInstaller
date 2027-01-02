namespace MultifariousInstaller.Setup.Script;

/// <summary>
/// Every error the script reader and the compiler give, and the compiler's warnings, each with its id and its text.
/// The texts are English and are all here, so they can move to resources in one step when they are translated.  Each
/// names the feature, and its <see cref="Origin"/> the file and line.  Ids: 0xx the file, 1xx the preprocessor, 2xx
/// sections and parameters, 3xx <c>[Setup]</c>, 4xx constants, 5xx <c>Tasks</c> and <c>Check</c>, 6xx message files
/// and languages, 7xx the compiler.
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

    // The compiler (TDD 7)

    public static ScriptError SourceNotFound(Origin at, string source) =>
        new("MI701", at, $"Source: the file '{source}' was not found.");

    public static ScriptError SourceNoMatch(Origin at, string source) =>
        new("MI702", at, $"Source: no file matches '{source}'.");

    public static ScriptError SourceWildcardInFolder(Origin at, string source) =>
        new("MI703", at, $"Source: '{source}' has a wildcard in a folder's name, which is not supported. A wildcard goes in the last part of the path.");

    public static ScriptError CreateAllSubdirsAlone(Origin at) =>
        new("MI704", at, "Flags: createallsubdirs needs recursesubdirs.");

    public static ScriptError SourceNotRead(Origin at, string file, string reason) =>
        new("MI705", at, $"Source: '{file}' could not be read. {reason}");

    public static ScriptError OutputAmongSources(Origin at, string file) =>
        new("MI706", at, $"Source: this takes in '{file}', which is the installer being made.");

    public static ScriptError MissingDirective(string file, string name) =>
        new("MI707", new Origin(file, 0), $"[Setup] has no {name}, which an installer needs.");

    public static ScriptError MissingVersion(string file) =>
        new("MI708", new Origin(file, 0), "[Setup] has neither AppVersion nor AppVerName. An installer needs one of them.");

    public static ScriptError IconNotFound(Origin at, string name) =>
        new("MI709", at, $"SetupIconFile: the file '{name}' was not found.");

    public static ScriptError IconNotAnIcon(Origin at, string name) =>
        new("MI710", at, $"SetupIconFile: '{name}' is not an icon file (.ico).");

    public static ScriptError OutputDirNotSupported(Origin at, string value) =>
        new("MI711", at, $"OutputDir: '{value}' is not supported. It takes a folder, relative to the script's or with its full path.");

    public static ScriptError OutputNameNotAFileName(Origin at, string value) =>
        new("MI712", at, $"OutputBaseFilename: '{value}' is not a file name.");

    public static ScriptError EngineNotFound(string engine) =>
        new("MI713", new Origin(engine, 0), "The setup engine, which every installer is made from, was not found.");

    public static ScriptError EngineNotUsable(string engine) =>
        new("MI714", new Origin(engine, 0), "This is not the setup engine: it is not a Windows program, or it has something after its image that is not a signature.");

    public static ScriptError ResourcesNotSet(string program, string reason) =>
        new("MI715", new Origin(program, 0), $"The program's icon and version details could not be set. {reason}");

    public static ScriptError OutputNotWritten(string installer, string reason) =>
        new("MI716", new Origin(installer, 0), $"The installer could not be written. {reason}");

    public static ScriptError InstallModeNotSupported(string file) =>
        new("MI717", new Origin(file, 0), "[Setup] has no ArchitecturesInstallIn64BitMode, which makes an installer that installs in 32-bit mode. That is not supported. Add ArchitecturesInstallIn64BitMode=x64compatible.");

    public static ScriptError PreviousPrivilegesWithConstants(Origin at) =>
        new("MI718", at, "AppId has a constant in it and PrivilegesRequiredOverridesAllowed allows dialog, so setup can't look for an earlier installation before it asks. Add UsePreviousPrivileges=no.");

    public static ScriptError SignedUninstallerNotRead(string uninstaller, string reason) =>
        new("MI719", new Origin(uninstaller, 0), $"The signed uninstaller could not be read. {reason}");

    public static ScriptError UninstallerNotSigned(string uninstaller) =>
        new("MI720", new Origin(uninstaller, 0), "The uninstaller has no signature. Sign it, then make the installer with it.");

    public static ScriptError UninstallerDiffers(string uninstaller) =>
        new("MI721", new Origin(uninstaller, 0), "This is not the uninstaller of this script and this setup engine: more than its signature is different. Write the uninstaller again, sign it, then make the installer with it.");

    public static ScriptError UninstallerNotWritten(string uninstaller, string reason) =>
        new("MI722", new Origin(uninstaller, 0), $"The uninstaller could not be written. {reason}");

    public static ScriptError UninstallerOverOther(string uninstaller) =>
        new("MI723", new Origin(uninstaller, 0), "The uninstaller can't be written over this file: it is the script, a file the script installs, the setup engine or the installer.");

    /// <summary>A warning: the installer is made.</summary>
    public static ScriptError NoPublisher(Origin at) =>
        new("MI724", at, "[Setup] has no AppPublisher. The installer's version details have no company name.");

    // [Code] (TDD 4.6)

    public static ScriptError CodeSyntax(Origin at, string expected, string found) =>
        new("MI801", at, $"[Code]: {expected} was expected here, and '{found}' was found.");

    /// <param name="what">The construct, starting with a capital: it starts the sentence.</param>
    public static ScriptError CodeNotSupported(Origin at, string what) =>
        new("MI802", at, $"[Code]: {what} is not supported.");

    public static ScriptError CodeUnknownName(Origin at, string name) =>
        new("MI803", at, $"[Code]: '{name}' is not known. It is not declared above this line, and it is not one of the support functions, constants and types that are supported.");

    public static ScriptError CodeDuplicateName(Origin at, string name) =>
        new("MI804", at, $"[Code]: '{name}' is declared already, or is a support function, a constant or a type.");

    public static ScriptError CodeArgumentCount(Origin at, string name, int takes, int given) =>
        new("MI805", at, $"[Code]: '{name}' takes {Count(takes, "argument")}, and {(given == 1 ? "1 is" : given + " are")} given.");

    /// <param name="what">What has the wrong type, starting with a capital.</param>
    /// <param name="wanted">The type that is needed, with its article: "a Boolean".</param>
    public static ScriptError CodeWrongType(Origin at, string what, string wanted, string found) =>
        new("MI806", at, $"[Code]: {what} is {found}, where {wanted} is needed.");

    public static ScriptError CodeEventDeclaration(Origin at, string name, string declaration) =>
        new("MI807", at, $"[Code]: the event '{name}' must be declared as '{declaration}'");

    public static ScriptError CodeEventNotSupported(Origin at, string name) =>
        new("MI808", at, $"[Code]: the event '{name}' is not supported. Nothing would call it.");

    public static ScriptError CheckNotAFunction(Origin at, string name) =>
        new("MI809", at, $"Check: '{name}' is not a function in [Code] that takes nothing and gives a Boolean.");

    public static ScriptError CodeImport(Origin at, string text) =>
        new("MI810", at, $"[Code]: the import '{text}' is not supported. An import is 'Name@library.dll stdcall': a function of a library in Windows' system folder, named without a path.");

    /// <param name="what">What the import has that can't be passed, as the object of "has".</param>
    public static ScriptError CodeImportType(Origin at, string name, string what) =>
        new("MI811", at, $"[Code]: the import '{name}' has {what}, which is not supported. An import takes whole numbers, Booleans, handles and strings, and gives a whole number, a Boolean, a handle or nothing.");

    /// <param name="what">What needs the variable, starting with a capital.</param>
    public static ScriptError CodeNotAVariable(Origin at, string what) =>
        new("MI812", at, $"[Code]: {what} needs a variable here.");

    public static ScriptError CodeTextNotClosed(Origin at) =>
        new("MI813", at, "[Code]: a string on this line has no closing quote.");

    public static ScriptError CodeCommentNotClosed(Origin at) =>
        new("MI814", at, "[Code]: the comment that starts on this line is never closed.");

    public static ScriptError CodeCharacter(Origin at, char character) =>
        new("MI815", at, $"[Code]: the character '{character}' is not part of anything here.");

    public static ScriptError CodeNumber(Origin at, string text) =>
        new("MI816", at, $"[Code]: '{text}' is not a number that is supported. A number has up to 32 bits.");

    public static ScriptError CodeBreakOutsideLoop(Origin at) =>
        new("MI817", at, "[Code]: 'Break' is outside a loop.");

    public static ScriptError CodeNotConstant(Origin at, string name) =>
        new("MI818", at, $"[Code]: the constant '{name}' is given a value that is not worked out from numbers, strings and other constants.");

    public static ScriptError CodeDivisionByZero(Origin at) =>
        new("MI819", at, "[Code]: this divides by zero.");

    public static ScriptError CodeNotCallable(Origin at, string name) =>
        new("MI820", at, $"[Code]: '{name}' is not a function or a procedure, so it can't be given arguments.");

    private static string Count(int count, string noun) => count == 1 ? $"1 {noun}" : $"{count} {noun}s";
}
