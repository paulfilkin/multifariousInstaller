using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MultifariousInstaller.Setup.Compile;
using MultifariousInstaller.Ui;

namespace MultifariousInstaller.Core;

/// <summary>
/// <c>--check</c> (TDD 9.2): the published application checks itself and what is beside it, with no window shown, for
/// the release, which waits for its exit code.  It draws its main window to memory, compiles a small script of its own
/// with the setup engine and again with <c>mic.exe</c>, and has each installer read itself back with <c>/CHECK</c>.
/// Nothing is installed.  It works in a folder of its own in the temporary folder and removes it, and reads no settings
/// and writes no log.  What it prints is English and is for whoever reads the release's output.
/// </summary>
public static class SelfCheck
{
    private const string Compiler = "mic.exe";

    /// <summary>How long a program it starts may take.  The release gives the whole check a minute.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    /// <summary>A language from Languages\ as well as the default, so both places are looked in.</summary>
    private const string Script = """
        [Setup]
        AppName=Self-check
        AppVersion=1.0.0
        AppPublisher=multifarious
        DefaultDirName={autopf}\multifariousInstaller self-check
        ArchitecturesInstallIn64BitMode=x64compatible
        PrivilegesRequired=lowest
        OutputDir=.

        [Languages]
        Name: "en"; MessagesFile: "compiler:Default.isl"
        Name: "nl"; MessagesFile: "compiler:Languages\Dutch.isl"

        [Files]
        Source: "Notes.txt"; DestDir: "{app}"
        """;

    /// <returns>The exit code: 0 when everything worked, 1 when a part didn't, with the reason printed.</returns>
    public static int Run()
    {
        var folder = Path.Combine(Path.GetTempPath(), "multifariousInstaller-check-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(folder);
            var script = Path.Combine(folder, "Check.iss");
            File.WriteAllText(script, Script);
            File.WriteAllText(Path.Combine(folder, "Notes.txt"), "A file to install.");

            DrawTheWindow();
            Print("The main window was drawn.");

            CompileHere(script);
            Start(Path.Combine(folder, "Application.exe"), "/CHECK");
            Print("The application compiled a script, and the installer read itself back.");

            Start(Path.Combine(AppContext.BaseDirectory, Compiler), "/FCompiler", script);
            Start(Path.Combine(folder, "Compiler.exe"), "/CHECK");
            Print($"{Compiler} compiled it, and the installer read itself back.");
            return 0;
        }
        catch (Exception error)
        {
            Print($"The check failed. {error.Message}");
            return 1;
        }
        finally
        {
            Remove(folder);
        }
    }

    /// <summary>The main window measured, laid out and drawn without being shown, which loads WPF's own libraries.</summary>
    private static void DrawTheWindow()
    {
        // As the program starts, with the settings of a first start.
        var settings = new AppSettings { ReadOnly = true };
        LanguageManager.Apply(settings.Language);
        ThemeManager.Apply(settings.Theme);
        Shortcuts.Load(settings.Shortcuts);

        var window = new MainWindow(settings);
        var content = window.Content as FrameworkElement ?? throw new InvalidOperationException("The main window has nothing in it.");
        var size = new Size(1180, 760);
        content.Measure(size);
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32).Render(content);
    }

    private static void CompileHere(string script)
    {
        var request = new CompileRequest(script, Path.Combine(AppContext.BaseDirectory, SetupCompiler.EngineName)) { OutputName = "Application" };
        var lines = new StringBuilder();
        var run = CompileOutput.Run(request, line => { lock (lines) lines.AppendLine(line.Text); });
        if (run.End != CompileEnd.Made) throw new InvalidOperationException($"The application could not compile a script.{Environment.NewLine}{lines}");
    }

    /// <summary>Runs a program to its end, and throws unless its exit code is 0.</summary>
    private static void Start(string program, params string[] arguments)
    {
        var name = Path.GetFileName(program);
        if (!File.Exists(program)) throw new FileNotFoundException($"{name} is not there: {program}");

        var start = new ProcessStartInfo(program)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException($"{name} could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(Limit))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{name} did not end within {Limit.TotalSeconds:0} seconds.");
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{name} ended with exit code {process.ExitCode}.{Environment.NewLine}{output.Result}{errors.Result}");
    }

    private static void Remove(string folder)
    {
        // Windows can hold an ended program's file for a moment.
        for (var tries = 0; tries < 10 && Directory.Exists(folder); tries++)
        {
            try
            {
                Directory.Delete(folder, recursive: true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(200);
            }
        }
    }

    /// <summary>A Windows program has an output only where whoever started it reads one.</summary>
    private static void Print(string text) => Console.Out.WriteLine(text);
}
