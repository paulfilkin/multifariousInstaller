using System.Globalization;

namespace MultifariousInstaller.Cli;

/// <summary>
/// What the command-line compiler prints, in English (TDD 7.3).  A script's errors are not here: they are the
/// library's, in <c>ScriptErrors</c>.
/// </summary>
internal static class CliTexts
{
    /// <summary>The program's name, as a person types it.</summary>
    public const string Program = "mic";

    public const string Usage = """
        Usage:  mic [switches] script.iss

        Switches, with - or / before them, in any case:
          /D<name>[=<value>]   Defines a name before the script is read
          /O<folder>           The folder for the installer, in place of the script's OutputDir
          /F<name>             The installer's file name without .exe, in place of the script's OutputBaseFilename
          /Q                   Prints errors only
          /Qp                  Prints errors and progress
          /?                   Prints this

        The same in full:
          --define=<name>[=<value>]  --output-dir=<folder>  --output-filename=<name>
          --quiet  --quiet-progress  --help

        Exit codes: 0 an installer was made, 1 the command line can't be used or the compiler failed,
        2 the script doesn't compile.
        """;

    public const string SeeUsage = "mic /? lists the switches.";

    public const string NoScript = "No script is named.";

    public const string Cancelled = "Cancelled. No installer is made.";

    // What a switch that is refused asks for.
    public const string SignTool = "a sign tool";
    public const string NoSignTools = "leaving out the sign tools of Inno Setup's own program";
    public const string NoCompression = "compiling without compression";
    public const string NoSigning = "compiling without signing";
    public const string NoSignCheck = "leaving out the check of signatures";
    public const string JsonMessages = "messages as JSON lines";
    public const string PreprocessOnly = "the preprocessor's output alone";
    public const string OutputOnOrOff = "turning the output on or off";
    public const string PreprocessorOption = "a preprocessor option";
    public const string ParserOption = "a preprocessor parser option";
    public const string IncludeFolders = "folders to look for included files in";
    public const string IncludeFile = "a file to include";
    public const string InlineMarks = "another mark for inline expressions";
    public const string VerboseLevel = "the preprocessor's verbose level";
    public const string VersionAlone = "printing the compiler's version";
    public const string StandardInput = "a script from standard input";

    // What a switch needs after it.
    public const string AName = "a name";
    public const string AFolder = "a folder";
    public const string AFileName = "a file name";

    public static string UnknownSwitch(string argument) => $"{argument}: this switch is not known.";

    public static string Refused(string argument, string feature) => $"{argument}: {feature} is not supported.";

    public static string NeedsValue(string argument, string what) => $"{argument}: this needs {what} after it.";

    public static string TwoScripts(string first, string second) =>
        $"More than one script is named: '{first}' and '{second}'. One is compiled at a time.";

    public static string ScriptNotAPath(string script) => $"'{script}' is not a path Windows can use.";

    public static string EngineMissing(string engine) =>
        $"The setup engine, {Path.GetFileName(engine)}, is not beside this program in {Path.GetDirectoryName(engine)}. Every installer is made from it.";

    public static string Compiling(string script) => $"Compiling {script}";

    public static string Progress(int percent) => $"Compressing: {percent} %";

    public static string Made(string installer, long bytes, TimeSpan taken) =>
        string.Create(CultureInfo.InvariantCulture, $"Installer: {installer} ({bytes:N0} bytes, {taken.TotalSeconds:0.0} s)");

    public static string NotMade(int errors) =>
        errors == 1 ? "1 error. No installer is made." : $"{errors} errors. No installer is made.";

    public static string Failed(string reason) => $"The compiler failed. {reason}";
}
