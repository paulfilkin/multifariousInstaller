using System.Diagnostics;
using MultifariousInstaller.Setup.Compile;

namespace MultifariousInstaller.Cli;

/// <summary>The command-line compiler's exit codes (TDD 7.3), which are those of Inno Setup's.</summary>
internal static class ExitCode
{
    /// <summary>An installer was made, or <c>/?</c> printed the switches.</summary>
    public const int Made = 0;

    /// <summary>The command line can't be used, the setup engine isn't there, or the compiler itself failed.</summary>
    public const int NotRun = 1;

    /// <summary>The script doesn't compile, or the compile was cancelled.  No installer is made.</summary>
    public const int NotCompiled = 2;
}

/// <summary>
/// One run of the command-line compiler (TDD 7.3): reads the command line, compiles the script with the library's
/// compiler, and prints as it goes.  Progress and the installer go to the output, and errors to the error output, a
/// script's as <c>file(line): message</c> lines.
/// </summary>
internal static class CompilerRun
{
    /// <summary>The published setup engine's file name.  The program looks for it beside itself.</summary>
    public const string EngineName = "multifariousInstaller.Engine.exe";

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

        if (!File.Exists(engine))
        {
            errors.WriteLine(CliTexts.EngineMissing(engine));
            return ExitCode.NotRun;
        }

        var everything = line.Printing == Printing.Everything;
        if (everything) output.WriteLine(CliTexts.Compiling(script));

        var request = new CompileRequest(script, engine)
        {
            Defines = line.Defines,
            CompilerFolder = compilerFolder,
            OutputFolder = line.OutputFolder,
            OutputName = line.OutputName,
        };
        var progress = line.Printing == Printing.Errors ? null : new Tenths(output);
        var taken = Stopwatch.StartNew();

        CompileResult result;
        try
        {
            result = SetupCompiler.Compile(request, progress, cancelled);
        }
        catch (OperationCanceledException)
        {
            errors.WriteLine(CliTexts.Cancelled);
            return ExitCode.NotCompiled;
        }
        catch (Exception error)
        {
            // Not the script's fault, and not one the compiler knows how to report.
            errors.WriteLine(CliTexts.Failed(error.Message));
            return ExitCode.NotRun;
        }

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) errors.WriteLine(error);
            errors.WriteLine(CliTexts.NotMade(result.Errors.Count));
            return ExitCode.NotCompiled;
        }

        if (everything) output.WriteLine(CliTexts.Made(result.Installer!, new FileInfo(result.Installer!).Length, taken.Elapsed));
        return ExitCode.Made;
    }

    /// <summary>
    /// Prints how far the compressing has got each time it passes another tenth.  The compiler reports from more than
    /// one thread, one report at a time.
    /// </summary>
    private sealed class Tenths(TextWriter output) : IProgress<CompileProgress>
    {
        private readonly Lock gate = new();
        private int printed;

        public void Report(CompileProgress value)
        {
            var tenth = (int)(value.Fraction * 10);
            lock (gate)
            {
                if (tenth <= printed) return;
                printed = tenth;
                output.WriteLine(CliTexts.Progress(tenth * 10));
            }
        }
    }
}
