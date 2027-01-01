using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// What <c>[Code]</c> has of setup, or of the uninstaller (TDD 4.6): the one way the support functions reach
/// anything outside the code.  Setup gives its choices, its constants, its log and Windows; a test gives places of
/// its own.
/// </summary>
public interface ICodeHost
{
    /// <summary>True in the uninstaller, where there is no wizard.</summary>
    bool Uninstalling { get; }

    /// <summary><c>WizardSilent</c> and <c>UninstallSilent</c>: started with <c>/SILENT</c> or <c>/VERYSILENT</c>.</summary>
    bool Silent { get; }

    /// <summary>False until the wizard's choices are there, which is after <c>InitializeSetup</c>.</summary>
    bool HasWizard { get; }

    /// <summary><c>WizardSelectTasks</c>: ticks the tasks named, with commas between them, unticks one that has
    /// <c>!</c> before it, and leaves the others.</summary>
    void SelectTasks(string tasks);

    /// <summary><c>WizardIsTaskSelected</c>: whether what is ticked meets a task's name, or names with
    /// <c>not</c>, <c>and</c> and <c>or</c>.</summary>
    bool IsTaskSelected(string tasks);

    /// <summary><c>ExpandConstant</c>.</summary>
    /// <exception cref="InvalidOperationException">A constant in the text has no value.  The message has why.</exception>
    string Expand(string text);

    /// <summary><c>ParamStr(0)</c>: the program's full path.</summary>
    string Program { get; }

    /// <summary>The command line's arguments, for <c>ParamCount</c> and <c>ParamStr</c>.</summary>
    IReadOnlyList<string> Arguments { get; }

    /// <summary><c>Exec</c>: starts a program and, when asked, waits for it to end.</summary>
    /// <param name="show">Windows' number for how the program's window is shown: 0 hides it.</param>
    /// <param name="code">The program's exit code when it was waited for; Windows' error code when it could not be
    /// started.</param>
    /// <returns>False when the program could not be started.</returns>
    bool Exec(string file, string parameters, string folder, int show, bool wait, out int code);

    /// <summary><c>ExecAsOriginalUser</c>: as <see cref="Exec"/>, with the program run as the person who started
    /// setup where setup itself has administrator rights (TDD 5.4).</summary>
    bool ExecAsOriginalUser(string file, string parameters, string folder, int show, bool wait, out int code);

    /// <summary><c>MsgBox</c>: a question in a message box.</summary>
    /// <param name="buttons">Windows' numbers for the buttons and the default button, added together.</param>
    /// <returns>Windows' number for the button pressed.</returns>
    int MessageBox(string text, int buttons);

    /// <summary><c>Log</c>: a line for the log.</summary>
    void Log(string text);

    void Sleep(int milliseconds);

    /// <summary>Whether a mutex of this name is there, for <c>CheckForMutexes</c>.</summary>
    bool MutexExists(string name);

    bool FileExists(string path);

    bool DirExists(string path);

    /// <returns>True when the file was there and is deleted.</returns>
    bool DeleteFile(string path);

    /// <summary><c>DelTree</c>, with Inno Setup's parameters.</summary>
    bool DelTree(string path, bool isFolder, bool files, bool folders);

    /// <summary><c>RegQueryStringValue</c>: a string in the registry, as it is kept.</summary>
    /// <returns>False when there is no such string.</returns>
    bool QueryRegistryString(RegistryRoot root, string key, string name, out string value);
}
