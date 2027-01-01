using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// What finds the programs using files, closes them and starts them again (TDD 6.3).  Setup's is Windows' Restart
/// Manager (<see cref="RestartManager"/>); a test gives its own.  One is used for one installation: found, then
/// closed, then started again.
/// </summary>
public interface IProgramCloser : IDisposable
{
    /// <summary>The programs using any of these files, by the names Windows has for them.  Empty when there is
    /// none, and when the ones there are can't be closed this way.</summary>
    /// <param name="log">Takes a line for the log when something goes wrong.</param>
    IReadOnlyList<string> Find(IReadOnlyList<string> files, Action<string>? log);

    /// <summary>Closes the programs last found.</summary>
    /// <param name="force">Close a program that doesn't close when asked.</param>
    /// <returns>False when a program is still running.</returns>
    bool Close(bool force);

    /// <summary>Starts again the programs that were closed and had asked Windows to be started again.</summary>
    /// <returns>False when one of them could not be started.</returns>
    bool Restart();
}

/// <summary>What setup does about programs using the files it replaces or deletes (TDD 6.3).</summary>
/// <param name="Look">Look for them, and close the ones found.</param>
/// <param name="Force">Close a program that doesn't close when asked.</param>
/// <param name="Restart">Start the closed programs again once the installation has ended.</param>
public readonly record struct ClosingChoice(bool Look, bool Force, bool Restart);

/// <summary>The programs an installation closes before it writes anything (TDD 5.2).</summary>
/// <param name="Closer">What found them, and closes and starts them.</param>
/// <param name="Names">The programs, by the names Windows has for them.</param>
/// <param name="Force">Close a program that doesn't close when asked.</param>
/// <param name="Restart">Start the closed programs again once the installation has ended.</param>
public sealed record ProgramsToClose(IProgramCloser Closer, IReadOnlyList<string> Names, bool Force, bool Restart);

/// <summary>
/// Running programs that use files an installation replaces or deletes (TDD 6.3): which files are looked at, and
/// what the script and the command line have setup do about the programs found.  The finding, closing and starting
/// is an <see cref="IProgramCloser"/>'s.
/// </summary>
[SupportedOSPlatform("windows")]
public static class RunningPrograms
{
    /// <summary>The kinds of file looked at: Inno Setup's default for <c>CloseApplicationsFilter</c>, which a
    /// script can't change here.</summary>
    public static readonly IReadOnlyList<string> Extensions = [".exe", ".dll", ".chm"];

    /// <summary>
    /// What a script and a command line ask for.  The script's <c>CloseApplications</c> is <c>yes</c> unless it has
    /// <c>no</c>, and <c>force</c> is <c>yes</c> without waiting.  A switch changes what the script has, and of two
    /// switches for the same thing the one that turns it on is the one followed, which is how the command line
    /// gives them (<see cref="Wizard.SetupCommandLine"/>).  Closed programs are started again unless
    /// <c>/NORESTARTAPPLICATIONS</c> is given: a script can't change that here.
    /// </summary>
    /// <param name="directive">The script's <c>CloseApplications</c>; null for a script without it.</param>
    /// <param name="close"><c>/CLOSEAPPLICATIONS</c> (true), <c>/NOCLOSEAPPLICATIONS</c> (false), or neither.</param>
    /// <param name="force"><c>/FORCECLOSEAPPLICATIONS</c> (true), <c>/NOFORCECLOSEAPPLICATIONS</c> (false), or neither.</param>
    /// <param name="restart"><c>/RESTARTAPPLICATIONS</c> (true), <c>/NORESTARTAPPLICATIONS</c> (false), or neither.</param>
    public static ClosingChoice Choice(string? directive, bool? close, bool? force, bool? restart)
    {
        var no = string.Equals(directive, "no", StringComparison.OrdinalIgnoreCase);
        var forced = string.Equals(directive, "force", StringComparison.OrdinalIgnoreCase);
        return new ClosingChoice(close ?? !no, force ?? forced, restart ?? true);
    }

    /// <summary>Whether a file is of a kind that is looked at.</summary>
    public static bool IsLookedAt(string path) => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The files an installation replaces or deletes that a running program could be using: where the
    /// <c>[Files]</c> entries' files go, and the files the <c>[InstallDelete]</c> entries name, of the kinds looked
    /// at and there already.  A file that isn't there yet is used by nothing.
    /// </summary>
    public static IReadOnlyList<string> Files(InstallRequest request)
    {
        var script = request.Package.Script;
        var constants = new SetupConstants(request.Places, request.Language, request.Parameters)
        {
            AppFolder = Path.GetFullPath(request.AppFolder),
            GroupName = request.GroupName,
        };

        var files = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path)
        {
            if (IsLookedAt(path) && File.Exists(path) && seen.Add(path)) files.Add(path);
        }

        // A constant that can't be worked out is the installation's to report.
        string? Expanded(string text)
        {
            try
            {
                return Path.GetFullPath(constants.Expand(text));
            }
            catch (Exception error) when (error is InvalidOperationException or ArgumentException or NotSupportedException or PathTooLongException)
            {
                return null;
            }
        }

        var folders = new Dictionary<int, string?>();
        foreach (var file in request.Package.Files)
        {
            if (!folders.TryGetValue(file.Entry, out var folder)) folders[file.Entry] = folder = Expanded(script.Files[file.Entry].DestDir);
            if (folder is not null) Add(Path.Combine(folder, file.Path));
        }

        foreach (var entry in script.InstallDelete)
        {
            if (entry.Type == DeleteType.DirIfEmpty || Expanded(entry.Name) is not { } name) continue;

            // The last part of the name can have wildcards.
            var folder = Path.GetDirectoryName(name);
            var pattern = Path.GetFileName(name);
            if (folder is null || pattern.Length == 0 || !Directory.Exists(folder)) continue;

            try
            {
                foreach (var found in Directory.GetFiles(folder, pattern)) Add(found);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A folder that can't be read has nothing to look at.
            }
        }

        return files;
    }

    /// <summary>
    /// Looks for the programs using the files an installation replaces or deletes.
    /// </summary>
    /// <param name="closer">What finds them; null to look for none.</param>
    /// <param name="listFiles">Write each file looked at to the log (<c>/LOGCLOSEAPPLICATIONS</c>).</param>
    /// <returns>The programs for the installation to close, or null when none is found or none is looked for.</returns>
    public static ProgramsToClose? Look(InstallRequest request, ClosingChoice choice, IProgramCloser? closer, bool listFiles, Action<string>? log)
    {
        if (!choice.Look)
        {
            log?.Invoke("Running programs are not looked for (CloseApplications)");
            return null;
        }

        if (closer is null) return null;

        var files = Files(request);
        if (listFiles)
        {
            foreach (var file in files) log?.Invoke($"Looked at for a program using it: {file}");
        }

        if (files.Count == 0)
        {
            log?.Invoke("No file that is there already is replaced or deleted, so no running program is looked for");
            return null;
        }

        var names = closer.Find(files, log);
        if (names.Count == 0)
        {
            log?.Invoke("No running program uses a file that is replaced or deleted (CloseApplications)");
            return null;
        }

        foreach (var name in names) log?.Invoke($"A running program uses a file that is replaced or deleted: {name}");
        return new ProgramsToClose(closer, names, choice.Force, choice.Restart);
    }
}

/// <summary>
/// Windows' Restart Manager (TDD 6.3): one session of it, from the look to the start again.  It closes a program as
/// Windows does when it shuts down, and starts again only a program that asked Windows for that
/// (<c>RegisterApplicationRestart</c>).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class RestartManager : IProgramCloser
{
    private uint session;
    private bool open;

    public IReadOnlyList<string> Find(IReadOnlyList<string> files, Action<string>? log)
    {
        End();
        if (files.Count == 0) return [];

        var key = stackalloc char[Native.RmSessionKeyLength + 1];
        var result = Native.RmStartSession(out session, 0, key);
        if (result != 0)
        {
            log?.Invoke($"The Restart Manager could not be started: {Native.ErrorText(result)}");
            return [];
        }

        open = true;
        result = Register(files);
        if (result != 0)
        {
            log?.Invoke($"The Restart Manager could not take the files: {Native.ErrorText(result)}");
            End();
            return [];
        }

        // The list is asked for until it fits: a program can start between the count and the list.
        var programs = Array.Empty<Native.RmProcessInfo>();
        uint count = 0, reasons;
        while (true)
        {
            uint needed;
            fixed (Native.RmProcessInfo* list = programs) result = Native.RmGetList(session, out needed, ref count, list, out reasons);
            if (result != Native.ErrorMoreData) break;

            programs = new Native.RmProcessInfo[needed];
            count = needed;
        }

        if (result != 0)
        {
            log?.Invoke($"The Restart Manager could not list the programs: {Native.ErrorText(result)}");
            End();
            return [];
        }

        if (count == 0)
        {
            End();
            return [];
        }

        // A program Windows can't close this way, such as one of Windows' own or another person's.
        if (reasons != 0)
        {
            log?.Invoke($"The Restart Manager can't close the programs using the files (reason {reasons}), so none is closed");
            End();
            return [];
        }

        var names = new List<string>();
        for (var i = 0; i < count; i++)
        {
            string name;
            fixed (char* text = programs[i].AppName) name = new string(text);
            if (name.Length > 0 && !names.Contains(name)) names.Add(name);
        }

        return names;
    }

    public bool Close(bool force) => open && Native.RmShutdown(session, force ? Native.RmForceShutdown : 0, 0) == 0;

    public bool Restart() => open && Native.RmRestart(session, 0, 0) == 0;

    public void Dispose() => End();

    private int Register(IReadOnlyList<string> files)
    {
        var names = new nint[files.Count];
        try
        {
            for (var i = 0; i < names.Length; i++) names[i] = Marshal.StringToCoTaskMemUni(files[i]);
            fixed (nint* first = names) return Native.RmRegisterResources(session, (uint)names.Length, first, 0, 0, 0, 0);
        }
        finally
        {
            foreach (var name in names) Marshal.FreeCoTaskMem(name);
        }
    }

    private void End()
    {
        if (!open) return;

        open = false;
        Native.RmEndSession(session);
    }
}
