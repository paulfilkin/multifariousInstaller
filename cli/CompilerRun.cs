using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Cli;

/// <summary>The command-line compiler's exit codes (TDD 7.3), which are those of Inno Setup's.</summary>
internal static class ExitCode
{
    /// <summary>An installer was made, the uninstaller was written to be signed, or <c>/?</c> printed the switches.</summary>
    public const int Made = 0;

    /// <summary>The command line can't be used, the setup engine isn't there, or the compiler itself failed.</summary>
    public const int NotRun = 1;

    /// <summary>The script doesn't compile, or the compile was cancelled.  No installer is made.</summary>
    public const int NotCompiled = 2;
}

/// <summary>
/// One run of the command-line compiler (TDD 7.3): reads the command line, compiles the script with the library's
/// compiler, and prints as it goes.  Progress, warnings and the installer go to the output, and errors to the error
/// output, a script's as <c>file(line): message</c> lines.  The lines of a compile are the library's
/// (<see cref="CompileOutput"/>), so the application shows the same.
/// </summary>
internal static class CompilerRun
{
    /// <summary>The published setup engine's file name.  The program looks for it beside itself.</summary>
    public const string EngineName = SetupCompiler.EngineName;

    /// <param name="engine">The setup engine every installer is made from.</param>
    /// <param name="compilerFolder">The folder that holds the bundled message files.  Left out, the folder the
    /// program is in.</param>
    /// <param name="cancelled">Ctrl+C.  A compile that is cancelled leaves no installer, whole or part.</param>
    /// <returns>The exit code.</returns>
    public static int Run(IReadOnlyList<string> arguments, TextWriter output, TextWriter errors, string engine,
        string? compilerFolder = null, CancellationToken cancelled = default)
    {
        var (line, wrong) = CommandLine.Read(arguments);
        if (line is null)
        {
            errors.WriteLine(wrong);
            errors.WriteLine(CliTexts.SeeUsage);
            return ExitCode.NotRun;
        }

        if (line.Help || line.Script is null)
        {
            output.WriteLine(CliTexts.Usage);
            return ExitCode.Made;
        }

        // A script named without a folder is in the folder the program was started in.  What the script names is
        // found from the script's own folder, wherever that is.
        string script;
        try
        {
            script = Path.GetFullPath(line.Script);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            errors.WriteLine(CliTexts.ScriptNotAPath(line.Script));
            return ExitCode.NotRun;
        }

        var request = new CompileRequest(script, engine)
        {
            Defines = line.Defines,
            CompilerFolder = compilerFolder,
            OutputFolder = line.OutputFolder,
            OutputName = line.OutputName,
            WriteUninstaller = line.WriteUninstaller,
            SignedUninstaller = line.SignedUninstaller,
        };

        // The lines are the library's, which the application shows too.  Here each goes to one output or the other,
        // or is left out: /Q prints nothing to the output, and /Qp the progress alone.
        var run = CompileOutput.Run(request, printed =>
        {
            if (printed.IsProblem) errors.WriteLine(printed.Text);
            else if (line.Printing == Printing.Everything || (line.Printing == Printing.Progress && printed.Kind == OutputKind.Progress))
                output.WriteLine(printed.Text);
        }, cancelled: cancelled);

        return run.End switch
        {
            CompileEnd.Made => ExitCode.Made,
            CompileEnd.NotCompiled or CompileEnd.Cancelled => ExitCode.NotCompiled,
            _ => ExitCode.NotRun,
        };
    }
}
