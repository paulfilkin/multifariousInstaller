using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Code;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Install;

/// <summary><c>Exec</c>, as <see cref="ICodeHost.Exec"/> has it.</summary>
public delegate bool CodeExec(string file, string parameters, string folder, int show, bool wait, out int code);

/// <summary>
/// What a script's <c>[Code]</c> has of setup or of the uninstaller (TDD 4.6).  Files are Windows' own, the
/// registry is the places', and the rest is given by whoever runs the code: the engine gives Windows' message boxes
/// and the wizard's choices, a test gives its own.  <see cref="Expand"/>, <see cref="SelectTasks"/> and
/// <see cref="IsTaskSelected"/> are set as setup comes to know what they need.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SetupCodeHost(IInstallPlaces places, string program, IReadOnlyList<string> arguments) : ICodeHost
{
    public bool Uninstalling { get; init; }

    public bool Silent { get; init; }

    /// <summary>Gives a text its constants' values.  It throws <see cref="InvalidOperationException"/> for a
    /// constant that has none.</summary>
    public required Func<string, string> Expand { get; set; }

    /// <summary><c>WizardSelectTasks</c>; null until the wizard's choices are there.</summary>
    public Action<string>? SelectTasks { get; set; }

    /// <summary><c>WizardIsTaskSelected</c>; null until the wizard's choices are there.</summary>
    public Func<string, bool>? IsTaskSelected { get; set; }

    /// <summary><c>MsgBox</c>: the text and Windows' numbers for the buttons, and gives Windows' number for the one
    /// pressed.  It is shown whatever setup's switches (TDD 6.2).</summary>
    public required Func<string, int, int> MessageBox { get; init; }

    /// <summary>Takes what <c>Log</c> is given, and a line for each program <c>Exec</c> starts.</summary>
    public required Action<string> Log { get; init; }

    public required Func<string, bool> MutexExists { get; init; }

    public Action<int> Sleep { get; set; } = Thread.Sleep;

    public CodeExec Exec { get; set; } = Start;

    /// <summary><c>ExecAsOriginalUser</c>.  A setup with administrator rights sets one that has the setup that
    /// started it start the program (TDD 5.4); anywhere else it is <see cref="Exec"/>'s.</summary>
    public CodeExec? ExecAsOriginalUser { get; set; }

    public bool HasWizard => SelectTasks is not null && IsTaskSelected is not null;

    string ICodeHost.Program => program;

    IReadOnlyList<string> ICodeHost.Arguments => arguments;

    void ICodeHost.SelectTasks(string tasks) => SelectTasks?.Invoke(tasks);

    bool ICodeHost.IsTaskSelected(string tasks) => IsTaskSelected?.Invoke(tasks) ?? false;

    string ICodeHost.Expand(string text) => Expand(text);

    int ICodeHost.MessageBox(string text, int buttons)
    {
        Log("MsgBox: " + SetupLog.OneLine(text));
        var answer = MessageBox(text, buttons);
        Log(string.Create(CultureInfo.InvariantCulture, $"MsgBox answered with button {answer}"));
        return answer;
    }

    void ICodeHost.Log(string text) => Log("Log: " + SetupLog.OneLine(text));

    void ICodeHost.Sleep(int milliseconds) => Sleep(milliseconds);

    bool ICodeHost.MutexExists(string name) => MutexExists(name);

    bool ICodeHost.Exec(string file, string parameters, string folder, int show, bool wait, out int code) =>
        Started("Exec", Exec, file, parameters, folder, show, wait, out code);

    bool ICodeHost.ExecAsOriginalUser(string file, string parameters, string folder, int show, bool wait, out int code) =>
        Started("ExecAsOriginalUser", ExecAsOriginalUser ?? Exec, file, parameters, folder, show, wait, out code);

    private bool Started(string name, CodeExec exec, string file, string parameters, string folder, int show, bool wait, out int code)
    {
        var started = exec(file, parameters, folder, show, wait, out code);
        var line = parameters.Length > 0 ? $"{file} {parameters}" : file;
        Log(!started ? string.Create(CultureInfo.InvariantCulture, $"{name} could not start {line}: Windows' error {code}")
            : wait ? string.Create(CultureInfo.InvariantCulture, $"{name} ran {line}: exit code {code}")
            : $"{name} started {line}, not waited for");
        return started;
    }

    public bool FileExists(string path) => File.Exists(path);

    public bool DirExists(string path) => Directory.Exists(path);

    public bool DeleteFile(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;

            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>
    /// <c>DelTree</c>, as an installer Inno Setup made does it (checked 31 December 2026).  For a folder: its files
    /// go when <paramref name="files"/> is true, the folders in it with what they hold when
    /// <paramref name="folders"/> is, and then the folder itself, which only goes when nothing is left in it.  It
    /// gives false for a folder that isn't there and for one that is still there afterwards.  Otherwise the last
    /// part of the path can have wildcards, and the files and folders it matches go.  A link to a folder elsewhere
    /// is removed as a link: what it points at is never gone into.
    /// </summary>
    public bool DelTree(string path, bool isFolder, bool files, bool folders)
    {
        try
        {
            if (isFolder) return RemoveFolder(new DirectoryInfo(path), files, folders);

            var folder = Path.GetDirectoryName(path);
            var pattern = Path.GetFileName(path);
            if (string.IsNullOrEmpty(folder) || pattern.Length == 0 || !Directory.Exists(folder)) return false;

            var all = true;
            var parent = new DirectoryInfo(folder);
            if (files)
            {
                foreach (var file in parent.GetFiles(pattern)) all &= Remove(file);
            }

            if (folders)
            {
                foreach (var child in parent.GetDirectories(pattern)) all &= RemoveFolder(child, files, folders: true);
            }

            return all;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or SecurityException)
        {
            return false;
        }
    }

    private static bool RemoveFolder(DirectoryInfo folder, bool files, bool folders)
    {
        if (!folder.Exists) return false;

        var all = true;
        if (!folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
        {
            if (files)
            {
                foreach (var file in folder.GetFiles()) all &= Remove(file);
            }

            if (folders)
            {
                foreach (var child in folder.GetDirectories()) all &= RemoveFolder(child, files, folders: true);
            }
        }

        return all & Remove(folder);
    }

    /// <summary>Deletes a file, or a folder that has nothing in it, or a link.</summary>
    private static bool Remove(FileSystemInfo what)
    {
        try
        {
            what.Delete();
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
        {
            return false;
        }
    }

    /// <summary>A string in the registry, as it is kept: one with <c>%NAME%</c> in it is given with it.</summary>
    public bool QueryRegistryString(RegistryRoot root, string key, string name, out string value)
    {
        value = "";
        try
        {
            using var opened = places.Root(root).OpenSubKey(key.Trim('\\'));
            if (opened?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string text) return false;

            value = text;
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Starts a program with its parameters and, when asked, waits for it to end.  It is started as a program, not
    /// opened as a document would be, so a file that is no program is not started.
    /// </summary>
    public static bool Start(string file, string parameters, string folder, int show, bool wait, out int code)
    {
        code = 0;
        try
        {
            var start = new ProcessStartInfo(file, parameters)
            {
                UseShellExecute = false,
                WorkingDirectory = folder,
                WindowStyle = show == 0 ? ProcessWindowStyle.Hidden : ProcessWindowStyle.Normal,
                CreateNoWindow = show == 0,
            };
            using var process = Process.Start(start);
            if (process is null) return false;
            if (!wait) return true;

            process.WaitForExit();
            code = process.ExitCode;
            return true;
        }
        catch (Win32Exception error)
        {
            code = error.NativeErrorCode;
            return false;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException)
        {
            return false;
        }
    }
}

/// <summary>The wizard's pages as <c>CurPageChanged</c> is given them: the numbers of the <c>wp</c> constants.</summary>
public static class CodePages
{
    public const long Welcome = CodeSupport.PageWelcome, SelectDir = CodeSupport.PageSelectDir, SelectProgramGroup = CodeSupport.PageSelectProgramGroup,
        SelectTasks = CodeSupport.PageSelectTasks, Ready = CodeSupport.PageReady, Preparing = CodeSupport.PagePreparing,
        Installing = CodeSupport.PageInstalling, Finished = CodeSupport.PageFinished;
}

/// <summary>
/// A script's events (TDD 4.6): what setup and the uninstaller call in <c>[Code]</c>, and when.  Each event the code
/// has gets a line in the log with what it gave.  An event the code doesn't have is not called, and gives what lets
/// setup go on.  What a failure in the code does follows an installer Inno Setup made (checked 31 December 2026):
/// it is logged and, unless message boxes are not shown, reported; in <c>InitializeSetup</c>, in
/// <c>CurStepChanged(ssInstall)</c>, in <c>InitializeUninstall</c> and in <c>CurUninstallStepChanged</c> before
/// anything is removed it ends setup or the uninstaller, which has changed nothing yet; in a <c>Check</c> the entry
/// is left out; anywhere else setup goes on.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SetupCode
{
    private readonly CodeRunner runner;
    private readonly Action<string> log;
    private readonly Action<string>? show;
    private bool began;

    /// <param name="log">Takes a line for the log (TDD 6.5).</param>
    /// <param name="show">Shows a failure in the code, in a message box with an OK button; null when message boxes
    /// are not shown.</param>
    public SetupCode(CodeProgram program, SetupCodeHost host, Action<string> log, Action<string>? show)
    {
        Host = host;
        runner = new CodeRunner(program, host);
        this.log = log;
        this.show = show;
    }

    /// <summary>
    /// The code in the lines an installer's data or an installation's record keeps, ready for its events; null when
    /// the lines hold no code.
    /// </summary>
    /// <exception cref="InvalidDataException">The code has an error.  The compiler makes no installer from such
    /// code, so the lines are not ones it kept.</exception>
    public static SetupCode? From(IReadOnlyList<SourceLine> lines, SetupCodeHost host, Action<string> log, Action<string>? show)
    {
        if (lines.All(line => line.Text.Trim().Length == 0)) return null;

        var read = ScriptCode.Read(lines);
        if (read.Program is null) throw new InvalidDataException(read.Errors[0].ToString());

        return new SetupCode(read.Program, host, log, show);
    }

    /// <summary>What the code has of setup.</summary>
    public SetupCodeHost Host { get; }

    /// <summary><c>InitializeSetup</c>, before setup looks for a running copy of the program.</summary>
    /// <returns>False when the function gave False or failed: setup ends with exit code 1.</returns>
    public bool InitializeSetup()
    {
        began = true;
        return Function(CodeSupport.InitializeSetup);
    }

    /// <summary><c>DeinitializeSetup</c>, as setup ends, however it ends, once <see cref="InitializeSetup"/> was
    /// called.</summary>
    public void DeinitializeSetup()
    {
        if (!began) return;

        began = false;
        Procedure(CodeSupport.DeinitializeSetup, null, "");
    }

    /// <summary><c>CurPageChanged</c>, with the page's id: one of the <c>wp</c> constants.</summary>
    public void PageChanged(long page) =>
        Procedure(CodeSupport.CurPageChanged, page, page.ToString(CultureInfo.InvariantCulture));

    /// <summary><c>CurStepChanged(ssInstall)</c>, before anything is installed.</summary>
    /// <returns>False when the code failed: nothing is installed, and setup ends with exit code 3.</returns>
    public bool Installing() => Procedure(CodeSupport.CurStepChanged, CodeSupport.StepInstall, "ssInstall");

    /// <summary><c>CurStepChanged(ssPostInstall)</c>, when everything is installed and the <c>[Run]</c> programs
    /// that aren't for the last page have run.</summary>
    public void Installed() => Procedure(CodeSupport.CurStepChanged, CodeSupport.StepPostInstall, "ssPostInstall");

    /// <summary><c>CurStepChanged(ssDone)</c>, when an installation that worked is about to end.</summary>
    public void Done() => Procedure(CodeSupport.CurStepChanged, CodeSupport.StepDone, "ssDone");

    /// <summary>What a <c>Check</c> function gives.  A function that fails gives false, so its entry is left out.</summary>
    public bool Check(string function)
    {
        if (!runner.Has(function))
        {
            log($"[Code] There is no function {function} for a Check to ask");
            return false;
        }

        try
        {
            var answer = runner.CallFunction(function);
            log($"[Code] Check {function} gave {(answer ? "True" : "False")}");
            return answer;
        }
        catch (CodeFailure failure)
        {
            Failed(failure);
            return false;
        }
    }

    /// <summary><c>InitializeUninstall</c>, before the uninstaller asks its question.</summary>
    /// <returns>False when the function gave False or failed: nothing is removed.</returns>
    public bool InitializeUninstall() => Function(CodeSupport.InitializeUninstall);

    /// <summary><c>CurUninstallStepChanged</c> for the two steps before anything is removed.</summary>
    /// <returns>False when the code failed: nothing is removed.</returns>
    public bool Uninstalling() =>
        Procedure(CodeSupport.CurUninstallStepChanged, CodeSupport.UninstallStepMutexCheck, "usAppMutexCheck") &&
        Procedure(CodeSupport.CurUninstallStepChanged, CodeSupport.UninstallStepUninstall, "usUninstall");

    /// <summary><c>CurUninstallStepChanged</c> for the two steps after the installation is removed.</summary>
    public void Uninstalled()
    {
        Procedure(CodeSupport.CurUninstallStepChanged, CodeSupport.UninstallStepPostUninstall, "usPostUninstall");
        Procedure(CodeSupport.CurUninstallStepChanged, CodeSupport.UninstallStepDone, "usDone");
    }

    /// <summary>Calls an event that is a function.  True when the code has no such event.</summary>
    private bool Function(string name)
    {
        if (!runner.Has(name)) return true;

        try
        {
            var answer = runner.CallFunction(name);
            log($"[Code] {name} gave {(answer ? "True" : "False")}");
            return answer;
        }
        catch (CodeFailure failure)
        {
            Failed(failure);
            return false;
        }
    }

    /// <summary>Calls an event that is a procedure.</summary>
    /// <returns>False when the code failed.</returns>
    private bool Procedure(string name, long? argument, string shown)
    {
        if (!runner.Has(name)) return true;

        log(argument is null ? $"[Code] {name}" : $"[Code] {name}({shown})");
        try
        {
            runner.CallProcedure(name, argument);
            return true;
        }
        catch (CodeFailure failure)
        {
            Failed(failure);
            return false;
        }
    }

    private void Failed(CodeFailure failure)
    {
        log("[Code] " + SetupLog.OneLine(failure.Report));
        show?.Invoke(failure.Report);
    }
}
