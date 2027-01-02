using System.Diagnostics;
using System.Globalization;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>What a line of a compile's output is.</summary>
public enum OutputKind
{
    /// <summary>The script being compiled.</summary>
    Compiling,

    /// <summary>How far the compressing has got, at another tenth.</summary>
    Progress,

    /// <summary>The installer that was made, with its size and the time taken.</summary>
    Installer,

    /// <summary>The uninstaller that was written to be signed, in place of an installer, with its size and the time
    /// taken.</summary>
    Uninstaller,

    /// <summary>Something the script leaves out that the installer is made without, as
    /// <c>file(line): Warning: message</c>.</summary>
    Warning,

    /// <summary>One error in the script, as <c>file(line): message</c>.</summary>
    Error,

    /// <summary>Why there is no installer: how many errors there were, a stop, a failure of the compiler itself, or no
    /// setup engine.</summary>
    Problem,
}

/// <summary>A line of a compile's output.  <see cref="Error"/> is the script error an <see cref="OutputKind.Error"/>
/// line is for, or the warning an <see cref="OutputKind.Warning"/> line is for, with its file and line.</summary>
public readonly record struct OutputLine(OutputKind Kind, string Text, ScriptError? Error = null)
{
    /// <summary>Whether a command-line compiler writes the line to its error output.</summary>
    public bool IsProblem => Kind is OutputKind.Error or OutputKind.Problem;
}

/// <summary>How a compile ended.</summary>
public enum CompileEnd
{
    /// <summary>An installer was made, or the uninstaller written where that was asked for.</summary>
    Made,

    /// <summary>The script doesn't compile.</summary>
    NotCompiled,

    /// <summary>The compile was stopped.  No installer is left, whole or part.</summary>
    Cancelled,

    /// <summary>The compiler itself failed: not the script's fault, and not something it knows how to report.</summary>
    Failed,

    /// <summary>The setup engine isn't where it was looked for, so nothing was compiled.</summary>
    NoEngine,
}

/// <summary>A compile as it ended, with the installer's path when one was made and the script's errors when it
/// doesn't compile.</summary>
public sealed record CompileRun(CompileEnd End, string? Installer, IReadOnlyList<ScriptError> Errors)
{
    /// <summary>The uninstaller's path, when that was written in place of an installer.</summary>
    public string? Uninstaller { get; init; }

    /// <summary>The script's warnings, whether it compiles or not.</summary>
    public IReadOnlyList<ScriptError> Warnings { get; init; } = [];
}

/// <summary>
/// A compile with its output (TDD 7.3): the lines the command-line compiler prints and the application shows, which
/// are the same because both come from here.  They are English, as a script's errors are.
/// </summary>
public static class CompileOutput
{
    private const string NoInstaller = "No installer is made.";
    private const string NoUninstaller = "No uninstaller is written.";

    public const string Cancelled = "Cancelled. " + NoInstaller;
    public const string CancelledUninstaller = "Cancelled. " + NoUninstaller;

    public static string EngineMissing(string engine) =>
        $"The setup engine, {Path.GetFileName(engine)}, is not beside this program in {Path.GetDirectoryName(engine)}. Every installer is made from it.";

    public static string Compiling(string script) => $"Compiling {script}";

    public static string Progress(int percent) => $"Compressing: {percent} %";

    public static string Made(string installer, long bytes, TimeSpan taken) =>
        string.Create(CultureInfo.InvariantCulture, $"Installer: {installer} ({bytes:N0} bytes, {taken.TotalSeconds:0.0} s)");

    public static string Written(string uninstaller, long bytes, TimeSpan taken) =>
        string.Create(CultureInfo.InvariantCulture, $"Uninstaller: {uninstaller} ({bytes:N0} bytes, {taken.TotalSeconds:0.0} s)");

    /// <param name="uninstaller">The uninstaller was asked for, and not an installer.</param>
    public static string NotMade(int errors, bool uninstaller = false) =>
        (errors == 1 ? "1 error. " : $"{errors} errors. ") + (uninstaller ? NoUninstaller : NoInstaller);

    public static string Warning(ScriptError warning) => (warning with { Message = "Warning: " + warning.Message }).ToString();

    public static string Failed(string reason) => $"The compiler failed. {reason}";

    /// <summary>
    /// Compiles, and gives each line of the output as it comes: the script, the compressing at each tenth, the
    /// warnings, then the installer, or every error and how many there were.  Where the uninstaller is asked for in
    /// place of an installer, nothing is compressed, and the uninstaller's line comes last.
    /// </summary>
    /// <param name="line">Given each line.  The lines for the compressing come from the threads doing the work, one
    /// at a time; the others from the thread that called.</param>
    /// <param name="progress">Told how far the compressing has got, as the compiler reports it.</param>
    /// <param name="cancelled">Stops the compile.  One that is stopped leaves no installer, whole or part.</param>
    public static CompileRun Run(CompileRequest request, Action<OutputLine> line, IProgress<CompileProgress>? progress = null,
        CancellationToken cancelled = default)
    {
        if (!File.Exists(request.Engine))
        {
            line(new OutputLine(OutputKind.Problem, EngineMissing(request.Engine)));
            return new CompileRun(CompileEnd.NoEngine, null, []);
        }

        line(new OutputLine(OutputKind.Compiling, Compiling(request.Script)));
        var taken = Stopwatch.StartNew();
        var uninstaller = request.WriteUninstaller is not null;

        CompileResult result;
        try
        {
            result = SetupCompiler.Compile(request, new Tenths(line, progress), cancelled);
        }
        catch (OperationCanceledException)
        {
            line(new OutputLine(OutputKind.Problem, uninstaller ? CancelledUninstaller : Cancelled));
            return new CompileRun(CompileEnd.Cancelled, null, []);
        }
        catch (Exception error)
        {
            // Not the script's fault, and not one the compiler knows how to report.
            line(new OutputLine(OutputKind.Problem, Failed(error.Message)));
            return new CompileRun(CompileEnd.Failed, null, []);
        }

        foreach (var warning in result.Warnings) line(new OutputLine(OutputKind.Warning, Warning(warning), warning));

        if (!result.Succeeded)
        {
            foreach (var error in result.Errors) line(new OutputLine(OutputKind.Error, error.ToString(), error));
            line(new OutputLine(OutputKind.Problem, NotMade(result.Errors.Count, uninstaller)));
            return new CompileRun(CompileEnd.NotCompiled, null, result.Errors) { Warnings = result.Warnings };
        }

        if (result.Uninstaller is not null)
        {
            line(new OutputLine(OutputKind.Uninstaller, Written(result.Uninstaller, new FileInfo(result.Uninstaller).Length, taken.Elapsed)));
            return new CompileRun(CompileEnd.Made, null, []) { Uninstaller = result.Uninstaller, Warnings = result.Warnings };
        }

        line(new OutputLine(OutputKind.Installer, Made(result.Installer!, new FileInfo(result.Installer!).Length, taken.Elapsed)));
        return new CompileRun(CompileEnd.Made, result.Installer, []) { Warnings = result.Warnings };
    }

    /// <summary>
    /// Gives a line each time the compressing passes another tenth, and passes every report on.  The compiler reports
    /// from more than one thread, one report at a time.
    /// </summary>
    private sealed class Tenths(Action<OutputLine> line, IProgress<CompileProgress>? next) : IProgress<CompileProgress>
    {
        private readonly Lock gate = new();
        private int printed;

        public void Report(CompileProgress value)
        {
            next?.Report(value);
            var tenth = (int)(value.Fraction * 10);
            lock (gate)
            {
                if (tenth <= printed) return;
                printed = tenth;
                line(new OutputLine(OutputKind.Progress, Progress(tenth * 10)));
            }
        }
    }
}
