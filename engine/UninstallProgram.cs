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
/// A program can't delete its own file, so the uninstaller in the installation folder copies itself to the temporary
/// folder and starts the copy.  The copy tells the script's code that the uninstaller has started (TDD 4.6), asks
/// the question, removes the installation, tells the uninstaller how that ended, waits for it to end, and then
/// removes it, the record and the folder.  So whoever started the uninstaller gets its exit code when the work is
/// done, as from one Inno Setup made (TDD 6.7).  The code runs in the one program from start to end, so what one of
/// its events keeps in a variable a later one reads.  With <c>/HELP</c> or <c>/?</c> it lists its switches and
/// removes nothing.  The uninstaller of an installation for all users needs administrator rights, and one without
/// them starts itself again with them first (TDD 5.4).
/// </summary>
internal static class UninstallProgram
{
    /// <summary>How long the copy waits for the uninstaller that started it to end.</summary>
    private static readonly TimeSpan WaitForStarter = TimeSpan.FromSeconds(10);

    /// <summary>How often, and how many times, the copy tries again to remove the uninstaller and the folder: five
    /// seconds in all.</summary>
    private static readonly TimeSpan FinishPause = TimeSpan.FromMilliseconds(100);

    private const int FinishTries = 50;

    /// <summary>This program is the copy an uninstaller started from the temporary folder.</summary>
    private static bool copy;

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
        // Before the record is read and before a copy is made: nothing is removed, and nothing is left in the
        // temporary folder.
        if (line.Help) return Help(line);

        copy = line.CopyOf is not null;
        var record = UninstallRecord.Read(Path.Combine(Path.GetDirectoryName(uninstaller) ?? "", Installer.RecordName));
        if (record is null)
        {
            // Without a record there is nothing to go by, and no text in the installation's language.
            if (copy) Report(UninstallExit.NotStarted);
            else if (!line.SuppressMessageBoxes) Win32.MessageBox(0, EngineTexts.CannotUninstall, EngineTexts.Title, Win32.MbOk | Win32.MbIconError);
            return UninstallExit.NotStarted;
        }

        if (line.CheckPages is not null) return PagePictures.Run(record, line);

        // An installation for all users is removed with administrator rights (TDD 5.4).  An uninstaller without
        // them starts itself again with them before it makes its copy, and gives that one's exit code.
        if (!copy && record.AllUsers && !Environment.IsPrivilegedProcess)
        {
            return line.ElevatedBy is null ? Elevated(record, uninstaller, line, arguments) : NoRights(record, line);
        }

        return copy ? Second(record, line) : First(record, uninstaller, line, arguments);
    }

    /// <summary>The uninstaller started again with administrator rights, which Windows asks the person for.  When
    /// they are refused nothing is removed, and the uninstaller ends as it does for No to its own question.</summary>
    private static int Elevated(UninstallRecord record, string uninstaller, SetupCommandLine line, string[] arguments)
    {
        using var started = Elevation.Start(uninstaller, arguments, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), out var refused);
        if (started is not null)
        {
            started.WaitForExit();
            return started.ExitCode;
        }

        if (!refused) return NoRights(record, line);

        using var log = Log(record, line);
        log?.Line("Administrator rights were refused, so nothing is removed");
        log?.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {UninstallExit.Cancelled}"));
        return UninstallExit.Cancelled;
    }

    /// <summary>An uninstaller that has no administrator rights and can get none: it reports that, in the
    /// installation's language, and removes nothing.</summary>
    private static int NoRights(UninstallRecord record, SetupCommandLine line)
    {
        using var log = Log(record, line);
        log?.Line("The uninstaller has no administrator rights, which an installation for all users needs, so nothing is removed");
        log?.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {UninstallExit.NotStarted}"));
        if (!line.SuppressMessageBoxes)
        {
            Win32.MessageBox(0, record.Text("OnlyAdminCanUninstall"), record.Text("UninstallAppFullTitle"),
                Win32.MbOk | Win32.MbIconError | Win32.MbSetForeground | Reading(record));
        }

        return UninstallExit.NotStarted;
    }

    /// <summary>
    /// <c>/HELP</c> and <c>/?</c>: the uninstaller's own switches, in English, and exit code 0 as setup's gives
    /// (TDD 6.7).  With a silent switch and <c>/SUPPRESSMSGBOXES</c> nothing is shown.  An uninstaller Inno Setup made
    /// passes the switch over and uninstalls, asking first unless it is silent (checked 1 January 2027); this one
    /// differs by choice.
    /// </summary>
    private static int Help(SetupCommandLine line)
    {
        if (!line.SuppressMessageBoxes) Win32.MessageBox(0, EngineTexts.UninstallHelp, EngineTexts.Title, Win32.MbOk | Win32.MbIconInformation);

        // 0 has no other name among the uninstaller's codes.  Nothing was removed.
        return UninstallExit.Uninstalled;
    }

    /// <summary>The uninstaller in the installation folder: it starts the copy, and gives the exit code the copy
    /// reports.</summary>
    private static int First(UninstallRecord record, string uninstaller, SetupCommandLine line, string[] arguments)
    {
        var temporary = TemporaryFolders.ForThisProgram;
        Uninstaller.ClearCopies(temporary);

        Process? started = null;
        try
        {
            // The copy starts in its own folder: a program that started in the installation folder would keep that
            // folder from being removed, and anybody can put files in the temporary folder.
            var copied = Uninstaller.Copy(uninstaller, temporary);
            var start = new ProcessStartInfo(copied)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                WorkingDirectory = Path.GetDirectoryName(copied),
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
            // The copy writes one line when the installation is removed, or when it is not going to be: the exit
            // code.  A copy that ends without one has failed.
            var answer = started.StandardOutput.ReadLine();
            return int.TryParse(answer, NumberStyles.None, CultureInfo.InvariantCulture, out var code) ? code : UninstallExit.NotStarted;
        }
    }

    /// <summary>The copy in the temporary folder: the question, the work, the report, and then what the
    /// uninstaller itself could not remove.</summary>
    private static int Second(UninstallRecord record, SetupCommandLine line)
    {
        using var log = Log(record, line);
        if (log is null)
        {
            Report(UninstallExit.NotStarted);
            return UninstallExit.NotStarted;
        }

        if (Removed(record, line, log) is not { } removed)
        {
            // Nothing is removed, so the uninstaller, the record and the folder stay too.
            return UninstallExit.NotStarted;
        }

        if (removed.Code != UninstallExit.Uninstalled) return removed.Code;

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

        if (!line.Silent) Closing(record, all: removed.Result.LeftBehind.Count == 0 && last.LeftBehind.Count == 0);
        return UninstallExit.Uninstalled;
    }

    /// <summary>
    /// What both ways of uninstalling share, in the order an uninstaller Inno Setup made keeps (checked 31 December
    /// 2026, and 1 January 2027 for the running application): the script's code is told the uninstaller has started
    /// (<c>InitializeUninstall</c>), which can stop it; the question; the look for the running application by the
    /// script's <c>AppMutex</c>, where OK looks again and Cancel, or nothing to ask, ends with exit code 1; the
    /// removal, with the code told of its steps.  The exit code is reported to the uninstaller that started this
    /// copy as soon as it is known.
    /// </summary>
    /// <returns>The exit code and what the removal gave; null when the record's code can't be read.</returns>
    private static (int Code, UninstallResult Result)? Removed(UninstallRecord record, SetupCommandLine line, SetupLog log)
    {
        (int, UninstallResult) Ended(int code, string why)
        {
            log.Line(why);
            log.Line(string.Create(CultureInfo.InvariantCulture, $"Exit code {code}"));
            Report(code);
            return (code, new UninstallResult([]));
        }

        using var places = new WindowsPlaces(record.AllUsers, Environment.ProcessPath ?? "");
        var boxes = new CodeBoxes(record.Text("UninstallAppFullTitle"), Reading(record));
        SetupCode? code;
        try
        {
            code = SetupStart.UninstallCode(record, places, line, line.CopyOf ?? Environment.ProcessPath ?? "", log, boxes.Ask,
                line.SuppressMessageBoxes ? null : boxes.Failure);
        }
        catch (InvalidDataException error)
        {
            log.Line("The record's [Code] can't be read: " + SetupLog.OneLine(error.Message));
            if (!line.SuppressMessageBoxes) Win32.MessageBox(0, EngineTexts.CannotUninstall, EngineTexts.Title, Win32.MbOk | Win32.MbIconError);
            Report(UninstallExit.NotStarted);
            return null;
        }

        if (code is not null && !code.InitializeUninstall()) return Ended(UninstallExit.NotStarted, "InitializeUninstall did not give True, so nothing is removed");
        if (!line.Silent && !Yes(record)) return Ended(UninstallExit.Cancelled, "Answered No to the uninstaller's question");

        // AppMutex (TDD 6.3): the application is running while a mutex the script named is there.
        Func<string, string, bool>? ask = line.SuppressMessageBoxes
            ? null
            : (text, caption) => Win32.MessageBox(0, text, caption, Win32.MbOkCancel | Win32.MbIconError | Win32.MbSetForeground | Reading(record)) == Win32.IdOk;
        if (!SetupStart.NoCopyRuns(record.Mutexes, record.Text("UninstallAppRunningError"), record.Text("UninstallAppFullTitle"), "the uninstaller", ask, log))
            return Ended(UninstallExit.NotStarted, "Nothing was removed");

        UninstallResult result;
        if (!line.VerySilent && Windows.Register())
        {
            var window = new UninstallWindow(record);
            boxes.Owner = window.Window;
            result = window.Run(places, log.Line, code);
            boxes.Owner = 0;
        }
        else
        {
            result = Uninstaller.Run(record, places, progress: null, log.Line, code);
        }

        if (result.StoppedByCode) return Ended(UninstallExit.NotStarted, "Nothing was removed");

        Report(UninstallExit.Uninstalled);
        return (UninstallExit.Uninstalled, result);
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
        if (Removed(record, line, log) is not { } removed) return UninstallExit.NotStarted;
        if (removed.Code != UninstallExit.Uninstalled) return removed.Code;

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

    /// <summary>Tells the uninstaller that started this copy how the uninstallation ended: its exit code, on a
    /// line.  An uninstaller that does the work itself has nobody to tell.</summary>
    private static void Report(int code)
    {
        if (!copy) return;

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
