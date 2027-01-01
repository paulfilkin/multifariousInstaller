using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using MultifariousInstaller.Engine.Ui;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine;

/// <summary>
/// Administrator rights (TDD 5.4).  The engine's manifest asks for none, so a setup or an uninstaller that needs
/// them starts itself again with Windows' "run as" verb, which has Windows ask the person, and stays until that
/// copy has ended, to give its exit code.  A setup and its copy talk over a pipe (<see cref="ElevatedSetup"/>): the
/// copy is told the language and handed the log, and has the first setup start the programs that are to run as the
/// person who started it.
/// </summary>
internal static class Elevation
{
    /// <summary>Windows' error for a request the person refused.</summary>
    private const int Cancelled = 1223;

    /// <summary>How long a setup started with administrator rights waits to reach the one that started it.</summary>
    private const int JoinMilliseconds = 10000;

    /// <summary>How long a setup gives what serves its pipe to end, once the copy it started has.</summary>
    private static readonly TimeSpan ServeEnds = TimeSpan.FromSeconds(5);

    /// <summary>Starts a program again with administrator rights, with the same command line and the switch that
    /// marks it as started that way.</summary>
    /// <param name="by">The switch's value: a setup's pipe, or an uninstaller's process.</param>
    /// <param name="refused">The person refused Windows' question.</param>
    /// <returns>The program started; null when it was not.</returns>
    public static Process? Start(string program, IReadOnlyList<string> arguments, string by, out bool refused)
    {
        refused = false;
        try
        {
            // Started in the folder this one is in, so a path on the command line means the same to it.
            var start = new ProcessStartInfo(program) { UseShellExecute = true, Verb = "runas", WorkingDirectory = Environment.CurrentDirectory };
            foreach (var argument in arguments) start.ArgumentList.Add(argument);
            start.ArgumentList.Add($"/{SetupCommandLine.ElevatedBySwitch}={by}");
            return Process.Start(start);
        }
        catch (Win32Exception error)
        {
            refused = error.NativeErrorCode == Cancelled;
            return null;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// A setup that installs for all users and has no administrator rights: it starts itself again with them, and
    /// serves the copy until it ends.  The log goes to the copy.  When the person refuses Windows' question setup
    /// ends as cancelled, having changed nothing; when the copy can't be started at all, as not started.
    /// </summary>
    /// <returns>Setup's exit code (TDD 6.4): the copy's, when there was one.</returns>
    public static int Setup(string program, SetupCommandLine line, Language language, SetupLog log)
    {
        log.Line("An installation for all users needs administrator rights: setup starts itself again with them, and Windows asks");

        NamedPipeServerStream pipe;
        var name = "multifariousInstaller-" + Guid.NewGuid().ToString("N");
        try
        {
            pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return NotStarted(line, language, log);
        }

        using (pipe)
        {
            var handOver = new SetupHandOver(language.Name, log.HandOver());
            using var started = Start(program, line.Arguments, name, out var refused);
            if (started is null)
            {
                log.TakeBack();
                if (!refused) return NotStarted(line, language, log);

                log.Line("Administrator rights were refused, so nothing is installed");
                return SetupExit.CancelledBefore;
            }

            using var stop = new CancellationTokenSource();
            var serving = Task.Run(async () =>
            {
                try
                {
                    await pipe.WaitForConnectionAsync(stop.Token).ConfigureAwait(false);
                }
                catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException)
                {
                    // The copy ended without a word.
                    return;
                }

                ElevatedSetup.Serve(pipe, handOver);
            });

            started.WaitForExit();
            stop.Cancel();
            try
            {
                // A program it is still waiting for, on the copy's behalf, is left to itself.
                serving.Wait(ServeEnds);
            }
            catch (AggregateException)
            {
                // Nothing more to serve.
            }

            return started.ExitCode;
        }
    }

    /// <summary>The setup that started this one with administrator rights, reached over its pipe; null when it
    /// can't be reached, or tells something else than a setup does.</summary>
    public static OriginalSetup? Join(string pipeName)
    {
        NamedPipeClientStream? pipe = null;
        try
        {
            pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None);
            pipe.Connect(JoinMilliseconds);
            return new OriginalSetup(pipe);
        }
        catch (Exception error) when (error is IOException or TimeoutException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            pipe?.Dispose();
            return null;
        }
    }

    /// <summary>Reports that setup has no administrator rights and can get none, in setup's language, unless
    /// message boxes are not shown.</summary>
    /// <returns>Setup's exit code for not starting.</returns>
    public static int NoRights(SetupCommandLine line, Language language, SetupLog log)
    {
        log.Line("Setup has no administrator rights, which an installation for all users needs, so nothing is installed");
        if (!line.SuppressMessageBoxes)
        {
            Win32.MessageBox(0, language.Message("AdminPrivilegesRequired"), language.Message("SetupAppTitle"),
                Win32.MbOk | Win32.MbIconError | Win32.MbSetForeground | SilentUi.Reading(language));
        }

        return SetupExit.NotStarted;
    }

    private static int NotStarted(SetupCommandLine line, Language language, SetupLog log)
    {
        log.Line("Setup could not be started again with administrator rights");
        return NoRights(line, language, log);
    }
}
