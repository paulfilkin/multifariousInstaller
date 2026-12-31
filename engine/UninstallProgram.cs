using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using MultifariousInstaller.Engine.Ui;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The engine as an uninstaller (TDD 5.3): a copy of it with no installer's data, beside an installation's record.
/// A program can't delete its own file, so the uninstaller in the installation folder asks its question, copies
/// itself to the temporary folder and starts the copy.  The copy removes the installation, tells the uninstaller how
/// that ended, waits for it to end, and then removes it, the record and the folder.  So whoever started the
/// uninstaller gets its exit code when the work is done, as from one Inno Setup made (TDD 6.7).
/// </summary>
internal static class UninstallProgram
{
    /// <summary>How long the copy waits for the uninstaller that started it to end.</summary>
    private static readonly TimeSpan WaitForStarter = TimeSpan.FromSeconds(10);

    /// <summary>How often, and how many times, the copy tries again to remove the uninstaller and the folder: five
    /// seconds in all.</summary>
    private static readonly TimeSpan FinishPause = TimeSpan.FromMilliseconds(100);

    private const int FinishTries = 50;

    /// <summary>
    /// The uninstaller this program is: itself, when it is beside a record or has the uninstaller's name, or the
    /// one it is a copy of.  Null for a program that is no uninstaller.
    /// </summary>
    public static string? Find(SetupCommandLine line)
    {
        if (line.CopyOf is { } original) return original;

        var own = Environment.ProcessPath;
        var folder = Path.GetDirectoryName(own);
        if (own is null || folder is null) return null;

        // An uninstaller whose record has gone is still an uninstaller, and reports that it can't uninstall.
        return File.Exists(Path.Combine(folder, Installer.RecordName)) ||
               Path.GetFileName(own).Equals(Installer.UninstallerName, StringComparison.OrdinalIgnoreCase)
            ? own
            : null;
    }

    /// <returns>The uninstaller's exit code (TDD 6.7).</returns>
    public static int Run(string uninstaller, SetupCommandLine line, string[] arguments)
    {
        var copy = line.CopyOf is not null;
        var record = UninstallRecord.Read(Path.Combine(Path.GetDirectoryName(uninstaller) ?? "", Installer.RecordName));
        if (record is null)
        {
            // Without a record there is nothing to go by, and no text in the installation's language.
            if (copy) Report(UninstallExit.NotStarted);
            else if (!line.SuppressMessageBoxes) Win32.MessageBox(0, EngineTexts.CannotUninstall, EngineTexts.Title, Win32.MbOk | Win32.MbIconError);
            return UninstallExit.NotStarted;
        }

        if (line.CheckPages is not null) return PagePictures.Run(record, line);

        return copy ? Second(record, line) : First(record, uninstaller, line, arguments);
    }

    /// <summary>The uninstaller in the installation folder: the question, then the copy.</summary>
    private static int First(UninstallRecord record, string uninstaller, SetupCommandLine line, string[] arguments)
    {
        var temporary = Path.GetTempPath();
        Uninstaller.ClearCopies(temporary);

        if (!line.Silent && !Yes(record)) return UninstallExit.Cancelled;

        Process? started = null;
        try
        {
            // The copy starts in the temporary folder: a program that started in the installation folder would
            // keep that folder from being removed.
            var start = new ProcessStartInfo(Uninstaller.Copy(uninstaller, temporary))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                WorkingDirectory = temporary,
            };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.ArgumentList.Add($"/{SetupCommandLine.CopyOfSwitch}={uninstaller}");
            start.ArgumentList.Add(string.Create(CultureInfo.InvariantCulture, $"/{SetupCommandLine.StartedBySwitch}={Environment.ProcessId}"));
            started = Process.Start(start);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException)
        {
            // No copy: the work is done from here, below.
        }

        if (started is null) return InPlace(record, line);

        using (started)
        {
            // The copy writes one line when the installation is removed: the exit code.  A copy that ends without
            // one has failed.
            var answer = started.StandardOutput.ReadLine();
            return int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var code) ? code : UninstallExit.NotStarted;
        }
    }

    /// <summary>The copy in the temporary folder: the work, the report, and then what the uninstaller itself
    /// could not remove.</summary>
    private static int Second(UninstallRecord record, SetupCommandLine line)
    {
        using var log = Log(record, line);
        if (log is null)
        {
            Report(UninstallExit.NotStarted);
            return UninstallExit.NotStarted;
        }

        var removed = Remove(record, line, log);
        Report(UninstallExit.Uninstalled);

        if (line.Parameters.TryGetValue(SetupCommandLine.StartedBySwitch, out var text) &&
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            try
            {
                using var starter = Process.GetProcessById(id);
                starter.WaitForExit(WaitForStarter);
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
            {
                // It has ended already.
            }
        }

        // Windows keeps a program's file from being deleted for as long as anything holds the ended program, and
        // whoever started the uninstaller holds it while it reads the exit code.  So the last step is tried again
        // for a while.
        var last = Uninstaller.Finish(record);
        for (var tries = 0; tries < FinishTries && last.LeftBehind.Count > 0; tries++)
        {
            Thread.Sleep(FinishPause);
            last = Uninstaller.Finish(record);
        }

        if (last.LeftBehind.Count == 0) log.Line($"Removed the uninstaller, the installation's record and {record.AppFolder}");
        foreach (var left in last.LeftBehind) log.Line($"Left behind: {left}");
        log.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {UninstallExit.Uninstalled}"));

        if (!line.Silent) Closing(record, all: removed.LeftBehind.Count == 0 && last.LeftBehind.Count == 0);
        return UninstallExit.Uninstalled;
    }

    /// <summary>
    /// The uninstaller doing the work itself, when no copy could be made or started.  It can't remove its own file,
    /// so that, the record and the installation folder stay, and the closing message has it that not everything
    /// went.
    /// </summary>
    private static int InPlace(UninstallRecord record, SetupCommandLine line)
    {
        using var log = Log(record, line);
        if (log is null) return UninstallExit.NotStarted;

        log.Line("No copy of the uninstaller could be started, so the uninstaller, the record and the folder stay");
        Remove(record, line, log);
        log.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {UninstallExit.Uninstalled}"));
        if (!line.Silent) Closing(record, all: false);
        return UninstallExit.Uninstalled;
    }

    /// <summary>
    /// The log <c>/LOG</c> asks for (TDD 6.5), with its first lines written; one that keeps nothing without the
    /// switch.  Null when its file can't be made, which is reported unless message boxes are not shown: nothing is
    /// uninstalled then, as from an uninstaller Inno Setup made.
    /// </summary>
    private static SetupLog? Log(UninstallRecord record, SetupCommandLine line)
    {
        var temporary = Path.GetTempPath();
        try
        {
            var log = SetupStart.OpenLog(line, temporary, SetupLog.Uninstall);
            SetupStart.Begin(log, SetupLog.Uninstall, line.CopyOf ?? Environment.ProcessPath ?? "", line);
            return log;
        }
        catch (IOException error)
        {
            // The file and Windows' own words for what went wrong.
            if (!line.SuppressMessageBoxes)
            {
                Win32.MessageBox(0, (line.LogFile ?? temporary) + "\r\n\r\n" + error.Message, record.Text("UninstallAppFullTitle"),
                    Win32.MbOk | Win32.MbIconError | Win32.MbSetForeground | Reading(record));
            }

            return null;
        }
    }

    /// <summary>Removes the installation, with the window unless the uninstallation is very silent.</summary>
    private static UninstallResult Remove(UninstallRecord record, SetupCommandLine line, SetupLog log)
    {
        using var places = new WindowsPlaces(record.AllUsers, Environment.ProcessPath ?? "");
        return !line.VerySilent && Windows.Register()
            ? new UninstallWindow(record).Run(places, log.Line)
            : Uninstaller.Run(record, places, progress: null, log.Line);
    }

    /// <summary>Tells the uninstaller that started this copy how the uninstallation ended: its exit code, on a
    /// line.</summary>
    private static void Report(int code)
    {
        try
        {
            using var output = Console.OpenStandardOutput();
            output.Write(Encoding.ASCII.GetBytes(code.ToString(CultureInfo.InvariantCulture) + "\r\n"));
            output.Flush();
        }
        catch (IOException)
        {
            // Nobody is reading.
        }
    }

    /// <summary>A right-to-left language's message boxes read right to left too.</summary>
    private static uint Reading(UninstallRecord record) =>
        record.Language.Options.RightToLeft ? Win32.MbRtlReading | Win32.MbRight : 0;

    private static bool Yes(UninstallRecord record) =>
        Win32.MessageBox(0, record.Text("ConfirmUninstall"), record.Text("UninstallAppFullTitle"),
            Win32.MbYesNo | Win32.MbIconQuestion | Win32.MbDefaultButton2 | Win32.MbSetForeground | Reading(record)) == Win32.IdYes;

    private static void Closing(UninstallRecord record, bool all) =>
        Win32.MessageBox(0, record.Text(all ? "UninstalledAll" : "UninstalledMost"), record.Text("UninstallAppFullTitle"),
            Win32.MbOk | Win32.MbIconInformation | Win32.MbSetForeground | Reading(record));
}
