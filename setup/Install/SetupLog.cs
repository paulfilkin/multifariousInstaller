using System.Globalization;
using System.Runtime.Versioning;
using System.Text;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// The log (TDD 6.5): what a person looking into a failed deployment needs, one thing a line with the time before
/// it.  The lines are English whatever setup's language, as an Inno Setup log is.  <c>/LOG</c> writes a file in the
/// temporary folder named as Inno Setup names its own, <c>Setup Log 2026-12-31 #001.txt</c> with the first number
/// not taken, so no log is replaced; <c>/LOG="file"</c> writes that file, over one that is there.  A silent
/// installation with no <c>/LOG</c> keeps its lines, and writes them to a file in the temporary folder only when
/// it fails.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SetupLog : IDisposable
{
    /// <summary>What a setup's log is named for.</summary>
    public const string Setup = "Setup";

    /// <summary>What an uninstaller's log is named for.</summary>
    public const string Uninstall = "Uninstall";

    private readonly object gate = new();
    private readonly Func<DateTime> clock;
    private StreamWriter? writer;
    private List<string>? kept;

    private SetupLog(Func<DateTime>? clock) => this.clock = clock ?? (() => DateTime.Now);

    /// <summary>The log's file, once there is one.</summary>
    public string? Path { get; private set; }

    /// <summary>A log that takes its lines and writes nothing.</summary>
    public static SetupLog None() => new(null);

    /// <summary>A log that keeps its lines until <see cref="Save"/> writes them, or it is let go.</summary>
    public static SetupLog Kept(Func<DateTime>? clock = null) => new(clock) { kept = [] };

    /// <summary>Opens a log's file.</summary>
    /// <param name="file">The file to write, over one that is there; null for a new one in the temporary folder.</param>
    /// <param name="kind"><see cref="Setup"/> or <see cref="Uninstall"/>.</param>
    /// <exception cref="IOException">The file could not be made.  Its message is Windows' own words for why.</exception>
    public static SetupLog Open(string? file, string temporaryFolder, string kind, Func<DateTime>? clock = null)
    {
        var log = new SetupLog(clock);
        log.Start(file, temporaryFolder, kind);
        return log;
    }

    /// <summary>Adds a line.  Safe from any thread.</summary>
    public void Line(string text)
    {
        var line = clock().ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + "   " + OneLine(text);
        lock (gate)
        {
            kept?.Add(line);
            try
            {
                writer?.WriteLine(line);
            }
            catch (Exception error) when (error is IOException or ObjectDisposedException)
            {
                // The disk is full or the file has gone: the installation matters more than its log.
            }
        }
    }

    /// <summary>
    /// Writes the lines a kept log holds to a new file in the temporary folder, and goes on writing there.  Does
    /// nothing for a log that already has a file, or keeps nothing.
    /// </summary>
    /// <returns>The file, or null when none was written.</returns>
    public string? Save(string temporaryFolder, string kind)
    {
        lock (gate)
        {
            if (kept is null || writer is not null) return Path;

            try
            {
                Start(null, temporaryFolder, kind);
                foreach (var line in kept) writer!.WriteLine(line);
            }
            catch (IOException)
            {
                return null;
            }

            kept = null;
            return Path;
        }
    }

    public void Dispose()
    {
        lock (gate)
        {
            try
            {
                writer?.Dispose();
            }
            catch (IOException)
            {
                // Nothing more can be written.
            }

            writer = null;
        }
    }

    /// <summary>A text of several lines as one, with a space where a line ended.</summary>
    public static string OneLine(string text) =>
        text.Contains('\n') || text.Contains('\r')
            ? string.Join(" ", text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            : text;

    private void Start(string? file, string temporaryFolder, string kind)
    {
        try
        {
            var stream = file is not null
                ? new FileStream(System.IO.Path.GetFullPath(file), FileMode.Create, FileAccess.Write, FileShare.Read)
                : New(temporaryFolder, kind);
            Path = stream.Name;
            writer = new StreamWriter(stream, new UTF8Encoding(false)) { AutoFlush = true };
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            // A name Windows can't use.
            throw new IOException(error.Message, error);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // With Windows' own words, which are what setup shows: it has no text of its own for this.
            throw new IOException(Native.ErrorText(error), error);
        }
    }

    /// <summary>A new file in the temporary folder, with the first number of the day that no file has.</summary>
    private FileStream New(string temporaryFolder, string kind)
    {
        var day = clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        for (var number = 1; ; number++)
        {
            var path = System.IO.Path.Combine(temporaryFolder, string.Create(CultureInfo.InvariantCulture, $"{kind} Log {day} #{number:000}.txt"));
            try
            {
                return new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read);
            }
            catch (IOException) when (File.Exists(path) && number < 9999)
            {
                // Taken: the next number.
            }
        }
    }
}
