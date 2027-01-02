using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Security;
using Microsoft.Win32;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Setup.Install;

/// <summary>
/// Installs from an installer's data (TDD 5.2): the part of setup that changes the computer.  It has no window; the
/// wizard and a silent installation both call it, and it tells them what it is doing through
/// <see cref="IInstallEvents"/>.  The order is Inno Setup's, from its help (Installation Order, read 31 December
/// 2026): <c>[InstallDelete]</c>, the folders, the files, the shortcuts, the registry, the uninstall entry with the
/// uninstaller and its record, then <c>[Run]</c>.  Before all of that the running programs that use its files are
/// closed, where it is given any, and after <c>[Run]</c> they are started again (TDD 6.3).  Until the uninstaller is
/// saved a failure or a cancel undoes everything; after that nothing is undone.
/// </summary>
[SupportedOSPlatform("windows")]
public static class Installer
{
    /// <summary>The uninstaller, in the installation folder: the name installations made by Inno Setup have (TDD 10).</summary>
    public const string UninstallerName = "unins000.exe";

    /// <summary>The installation's record, beside the uninstaller (TDD 5.3).</summary>
    public const string RecordName = "unins000.mfi";

    /// <summary>Whether a script has anything for <c>[Code]</c> to do: code, or a <c>Check</c> that asks a function
    /// in it.</summary>
    public static bool HasCode(ScriptModel script) =>
        script.Code.Any(line => line.Text.Trim().Length > 0) || script.Run.Any(entry => entry.Check is not null);

    /// <summary>Makes the installation.  It doesn't throw for what goes wrong while installing: the result has it.</summary>
    public static InstallResult Run(InstallRequest request, IInstallEvents events, CancellationToken cancellation = default)
    {
        // A Check that nothing can ask is not passed over.
        if (request.Code is null && HasCode(request.Package.Script)) return new InstallResult(InstallOutcome.Refused) { Refusal = InstallRefusal.Code };

        return new Installation(request, events, cancellation).Run();
    }

    /// <summary>
    /// Starts a <c>[Run]</c> program in its own folder and, unless it is <c>nowait</c>, waits for it to end.
    /// </summary>
    public static ProgramStart Start(ProgramToRun program)
    {
        try
        {
            var start = new ProcessStartInfo(program.Filename)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(program.Filename) ?? "",
            };
            using var process = Process.Start(start);
            if (process is null) return new ProgramStart(false);
            if (program.NoWait) return new ProgramStart(true);

            process.WaitForExit();
            return new ProgramStart(true, process.ExitCode);
        }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException or IOException)
        {
            return new ProgramStart(false);
        }
    }

    /// <summary>Something that stops the installation, with its text already in setup's language.</summary>
    private sealed class InstallException(string message) : Exception(message);

    /// <summary>One installation, from its first step to its last.</summary>
    private sealed class Installation
    {
        /// <summary>What a file is written as before it takes its place, so a file that is there is never half
        /// replaced.</summary>
        private const string NewSuffix = ".mfi-new";

        /// <summary>The further tries at a file that can't be written, as Inno Setup's help has them.</summary>
        private const int FurtherTries = 4;

        private readonly InstallRequest request;
        private readonly IInstallEvents events;
        private readonly CancellationToken cancellation;
        private readonly ScriptModel script;
        private readonly SetupConstants constants;
        private readonly string appFolder;
        private readonly Undo undo;
        private readonly List<RecordItem> items = [];
        private readonly Dictionary<int, string> destinations = [];

        /// <summary>The folders inside a destination or the Start menu folder that this installation puts something
        /// in, whether or not it made them: an installation taken over, or installed into again after it was
        /// removed by hand, has them already.</summary>
        private readonly List<string> used = [];

        /// <summary>The running programs have been asked to close, so the ones that did are started again.</summary>
        private bool closing;

        public Installation(InstallRequest request, IInstallEvents events, CancellationToken cancellation)
        {
            this.request = request;
            this.events = events;
            this.cancellation = cancellation;
            script = request.Package.Script;
            appFolder = Path.GetFullPath(request.AppFolder);
            constants = new SetupConstants(request.Places, request.Language, request.Parameters)
            {
                AppFolder = appFolder,
                GroupName = request.GroupName,
            };
            undo = new Undo(appFolder);
        }

        public InstallResult Run()
        {
            Log($"Installing into {appFolder}");
            Log(request.NoIcons && script.Flag("AllowNoIcons", whenNotSet: false) ? "No Start menu folder" : $"Start menu folder: {request.GroupName}");
            Log(request.Tasks.Count > 0 ? "Tasks: " + string.Join(", ", request.Tasks) : "Tasks: none");

            // CurStepChanged(ssInstall).  Code that fails here ends setup with nothing changed, as it does in an
            // installer Inno Setup made (checked 31 December 2026).
            if (request.Code is { } code && !code.Installing())
            {
                Log("The script's code failed before anything was installed, so nothing is installed");
                return new InstallResult(InstallOutcome.StoppedByCode);
            }

            try
            {
                ClosePrograms();
                DeleteFirst();
                Folders();
                Files();
                Shortcuts();
                Registry();
                cancellation.ThrowIfCancellationRequested();
                SaveUninstaller();
            }
            catch (OperationCanceledException)
            {
                return Undone(InstallOutcome.Cancelled, null);
            }
            catch (InstallException error)
            {
                return Undone(InstallOutcome.Failed, error.Message);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException
                                              or InvalidDataException or InvalidOperationException)
            {
                return Undone(InstallOutcome.Failed, Native.ErrorText(error));
            }

            // The uninstaller and its record are saved: from here nothing is undone.
            var left = undo.Keep();
            foreach (var path in left) Log($"Could not remove the copy of a replaced file: {path}");

            var after = Programs();
            if (script.Flag("ChangesAssociations", whenNotSet: false))
            {
                request.Places.AssociationsChanged();
                Log("Told Windows that file associations changed");
            }

            Log("Installed");
            return new InstallResult(InstallOutcome.Installed) { AfterInstall = after, LeftBehind = left };
        }

        private InstallResult Undone(InstallOutcome outcome, string? error)
        {
            Log(outcome == InstallOutcome.Cancelled ? "Cancelled" : "Failed: " + OneLine(error ?? ""));
            Log("Undoing what was done");
            events.Status(Text("StatusRollback"));

            var notUndone = undo.Back();
            foreach (var each in notUndone) Log($"Could not put back: {each}");
            RestartPrograms();
            return new InstallResult(outcome) { Error = error, NotUndone = notUndone };
        }

        // Running programs

        /// <summary>
        /// Closes the running programs that use the installation's files (TDD 6.3), before anything is written.
        /// One that doesn't close is asked about as a file that can't be written is, with the same three answers,
        /// as an installer Inno Setup made asks (checked 1 January 2027): trying again closes them again, leaving
        /// it goes on with them running, and stopping ends the installation with nothing changed.
        /// </summary>
        private void ClosePrograms()
        {
            if (request.Close is not { } close) return;

            events.Status(Text("StatusClosingApplications"));
            closing = true;
            while (true)
            {
                Log(close.Force ? "Closing the running programs, without waiting for one that doesn't close" : "Closing the running programs");
                if (close.Closer.Close(close.Force))
                {
                    Log("Closed");
                    return;
                }

                Log("Not every program could be closed");
                switch (events.Ask(new FileProblem(FileProblemKind.NotClosed, "", Text("ErrorCloseApplications"))))
                {
                    case FileAnswer.Cancel:
                        throw new OperationCanceledException();

                    case FileAnswer.Skip:
                        Log("Going on with them running");
                        return;
                }
            }
        }

        /// <summary>Starts the closed programs again that asked Windows for it, unless the command line has setup
        /// start none.</summary>
        private void RestartPrograms()
        {
            if (!closing || request.Close is not { Restart: true } close) return;

            events.Status(Text("StatusRestartingApplications"));
            Log(close.Closer.Restart()
                ? "Started the closed programs again that had asked Windows for it"
                : "Not every closed program could be started again");
        }

        // [InstallDelete]

        /// <summary>
        /// <c>[InstallDelete]</c>, before anything is installed.  A file or folder that isn't there is not an error,
        /// and neither is one that can't be removed: it is left, and the installation goes on.
        /// </summary>
        private void DeleteFirst()
        {
            foreach (var entry in script.InstallDelete)
            {
                cancellation.ThrowIfCancellationRequested();
                var name = Path.GetFullPath(constants.Expand(entry.Name));

                if (entry.Type == DeleteType.DirIfEmpty)
                {
                    if (!Directory.Exists(name)) continue;

                    var removed = false;
                    var tried = Try(() =>
                    {
                        if (Directory.EnumerateFileSystemEntries(name).Any()) return;
                        undo.DeleteEmptyFolder(name);
                        removed = true;
                    });
                    Log(removed ? $"Removed the empty folder {name} ([InstallDelete])" : tried
                        ? $"Left the folder {name}: it is not empty ([InstallDelete])"
                        : $"Could not remove the folder {name}; left where it is ([InstallDelete])");
                    continue;
                }

                // The last part of the name can have wildcards.
                var folder = Path.GetDirectoryName(name);
                var pattern = Path.GetFileName(name);
                if (folder is null || pattern.Length == 0 || !Directory.Exists(folder)) continue;

                foreach (var file in Directory.GetFiles(folder, pattern))
                    Log(Try(() => undo.DeleteFile(file)) ? $"Deleted {file} ([InstallDelete])" : $"Could not delete {file}; left where it is ([InstallDelete])");
                if (entry.Type != DeleteType.FilesAndOrDirs) continue;
                foreach (var found in Directory.GetDirectories(folder, pattern))
                    Log(Try(() => undo.DeleteFolder(found)) ? $"Deleted the folder {found} ([InstallDelete])" : $"Could not delete the folder {found}; left where it is ([InstallDelete])");
            }
        }

        /// <returns>False when it could not be done, and so was left.</returns>
        private static bool Try(Action action)
        {
            try
            {
                action();
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Left where it is.
                return false;
            }
        }

        // Folders and files

        /// <summary>The installation folder, and the folders with no file in them that <c>createallsubdirs</c> asks for.</summary>
        private void Folders()
        {
            events.Status(Text("StatusCreateDirs"));
            CreateFolder(appFolder);

            foreach (var folder in request.Package.Folders)
            {
                cancellation.ThrowIfCancellationRequested();

                var path = Path.Combine(Destination(folder.Entry), folder.Path);
                CreateFolder(path);
                Uses(path, Destination(folder.Entry));
            }
        }

        /// <summary>
        /// Notes a folder the installation puts something in, and the folders between it and the one it is inside,
        /// so each goes with the installation when it is empty.  Nothing above <paramref name="within"/> is noted:
        /// the desktop, or the folder all the programs are in, is never the installation's.
        /// </summary>
        private void Uses(string folder, string within)
        {
            var top = within.TrimEnd('\\');
            for (var current = folder.TrimEnd('\\'); current.Length > top.Length; current = Path.GetDirectoryName(current) ?? "")
            {
                if (!current.StartsWith(top, StringComparison.OrdinalIgnoreCase) || current[top.Length] != '\\') return;
                used.Add(current);
            }
        }

        private void Files()
        {
            var files = request.Package.Files;
            var total = files.Sum(file => file.Size);
            long done = 0;

            events.Status(Text("StatusExtractFiles"));
            events.Progress(new InstallProgress(0, total));

            var buffer = new byte[1024 * 1024];
            using var content = request.Package.OpenContent();
            foreach (var file in files)
            {
                cancellation.ThrowIfCancellationRequested();

                var path = Path.Combine(Destination(file.Entry), file.Path);
                events.Writing(path);
                CreateFolder(Path.GetDirectoryName(path)!);
                Uses(Path.GetDirectoryName(path)!, Destination(file.Entry));

                // The file is written beside where it goes and then takes its place in one step.  Its bytes are
                // read from the installer's data whether or not it turns out to be wanted: they come in order.
                var written = path + NewSuffix;
                try
                {
                    Extract(content, file, written, buffer, ref done, total);
                    if (Place(written, path, script.Files[file.Entry])) items.Add(new RecordItem(RecordKind.File, path));
                }
                finally
                {
                    Try(() => File.Delete(written));
                }
            }
        }

        /// <summary>Writes one file's bytes from the installer's data, with the date its source had.</summary>
        private void Extract(Stream content, PackagedFile file, string path, byte[] buffer, ref long done, long total)
        {
            try
            {
                using (var output = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    var left = file.Size;
                    while (left > 0)
                    {
                        cancellation.ThrowIfCancellationRequested();

                        var read = content.Read(buffer, 0, (int)Math.Min(buffer.Length, left));
                        if (read == 0) throw new InstallException(Text("SetupFileCorrupt"));

                        output.Write(buffer, 0, read);
                        left -= read;
                        done += read;
                        events.Progress(new InstallProgress(done, total));
                    }
                }

                File.SetLastWriteTimeUtc(path, file.Modified);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new InstallException(Problem("ErrorCopying", path, error));
            }
        }

        /// <summary>
        /// Puts a written file in its place, over the one that is there when there is one.
        /// </summary>
        /// <returns>False when the file was left out on the person's answer.</returns>
        private bool Place(string written, string path, FileEntry entry)
        {
            var tries = 0;
            while (true)
            {
                try
                {
                    if (!File.Exists(path))
                    {
                        File.Move(written, path);
                        undo.Created(path);
                        Log($"Wrote {path}");
                        return true;
                    }

                    // Without ignoreversion a file that is there stays unless the new one is a later version.
                    if (!entry.Flags.HasFlag(FileFlags.IgnoreVersion) && !FileVersion.Replaces(FileVersion.Of(written), FileVersion.Of(path)))
                    {
                        Log($"Left {path} as it is: the file there is not an earlier version");
                        return true;
                    }

                    // A read-only file is replaced only on the person's answer.  It is set aside as it is, mark and
                    // all, so undoing puts it back as it was.
                    if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                    {
                        switch (Ask(new FileProblem(FileProblemKind.ReadOnly, path, Text("ExistingFileReadOnly2"))))
                        {
                            case FileAnswer.Cancel: throw new OperationCanceledException();
                            case FileAnswer.Skip: return false;
                        }
                    }

                    undo.Replace(written, path);
                    Log($"Replaced {path}");
                    return true;
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // In use, most often.  Tried again after a moment, and then it is the person's choice.
                    if (++tries <= FurtherTries)
                    {
                        if (cancellation.WaitHandle.WaitOne(request.RetryDelay)) throw new OperationCanceledException();
                        continue;
                    }

                    tries = 0;
                    var message = Problem(File.Exists(path) ? "ErrorReplacingExistingFile" : "ErrorRenamingTemp", path, error);
                    switch (Ask(new FileProblem(FileProblemKind.NotWritten, path, message)))
                    {
                        case FileAnswer.Cancel: throw new OperationCanceledException();
                        case FileAnswer.Skip: return false;
                    }
                }
            }
        }

        /// <summary>Asks about a file that could not be written, and notes the question and the answer in the log.</summary>
        private FileAnswer Ask(FileProblem problem)
        {
            Log(problem.Kind == FileProblemKind.ReadOnly
                ? $"The file there is marked read-only: {problem.Path}"
                : $"Could not write {problem.Path}: {OneLine(problem.Message)}");

            var answer = events.Ask(problem);
            Log(answer switch
            {
                FileAnswer.TryAgain => "Answered: try again",
                FileAnswer.Skip => $"Answered: leave the file out. {problem.Path} is not installed",
                _ => "Answered: stop the installation",
            });
            return answer;
        }

        /// <summary>The folder a <c>[Files]</c> entry installs into.  It is removed with the installation if nothing
        /// is left in it, as Inno Setup's help has it.</summary>
        private string Destination(int entry)
        {
            if (destinations.TryGetValue(entry, out var folder)) return folder;

            folder = Path.GetFullPath(constants.Expand(script.Files[entry].DestDir));
            destinations[entry] = folder;
            return folder;
        }

        private void CreateFolder(string path)
        {
            try
            {
                var there = Directory.Exists(path);
                undo.CreateFolder(path);
                if (!there) Log($"Made the folder {path}");
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new InstallException(Text("ErrorCreatingDir", path) + "\r\n\r\n" + Native.ErrorText(error));
            }
        }

        // Shortcuts

        private void Shortcuts()
        {
            if (script.Icons.Count == 0) return;
            events.Status(Text("StatusCreateIcons"));

            // "Don't create a Start menu folder" leaves out the shortcuts in it that no task asks for.
            var noGroup = request.NoIcons && script.Flag("AllowNoIcons", whenNotSet: false);

            foreach (var entry in script.Icons)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Applies(entry.Tasks))
                {
                    Log($"Left out the shortcut {entry.Name}: its tasks are not ticked");
                    continue;
                }

                if (noGroup && entry.Tasks is null && entry.Name.TrimStart().StartsWith(@"{group}\", StringComparison.OrdinalIgnoreCase))
                {
                    Log($"Left out the shortcut {entry.Name}: no Start menu folder is made");
                    continue;
                }

                // A shortcut to an address is an internet shortcut, which is a different kind of file.
                var target = constants.Expand(entry.Filename);
                var address = IsAddress(target);
                var path = Path.GetFullPath(constants.Expand(entry.Name)) + (address ? ".url" : ".lnk");
                var icon = entry.IconFilename is null ? "" : constants.Expand(entry.IconFilename);

                CreateFolder(Path.GetDirectoryName(path)!);

                // The Start menu folder is the installation's own, and so is a folder inside it.  No other folder a
                // shortcut goes into is: not the desktop, and not the folder of programs that start with Windows.
                if (!string.IsNullOrWhiteSpace(constants.GroupName) && constants.Value("group") is { } group)
                {
                    var top = Path.GetFullPath(group).TrimEnd('\\');
                    var folder = Path.GetDirectoryName(path)!;
                    if (folder.Equals(top, StringComparison.OrdinalIgnoreCase) || folder.StartsWith(top + "\\", StringComparison.OrdinalIgnoreCase))
                        Uses(folder, Path.GetDirectoryName(top) ?? top);
                }

                var written = path + NewSuffix;
                try
                {
                    if (address)
                    {
                        ShellLink.WriteUrl(written, target, icon);
                    }
                    else
                    {
                        // Left out, the folder the program starts in is the program's own.
                        var folder = entry.WorkingDir is { Length: > 0 } given
                            ? constants.Expand(given)
                            : Path.GetDirectoryName(target) ?? constants.Value("sys") ?? "";
                        ShellLink.Write(written, new Shortcut(target, Expanded(entry.Parameters), folder, Expanded(entry.Comment), icon, 0));
                    }

                    if (File.Exists(path))
                    {
                        undo.Replace(written, path);
                    }
                    else
                    {
                        File.Move(written, path);
                        undo.Created(path);
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    throw new InstallException(Problem("ErrorCreatingTemp", path, error));
                }
                finally
                {
                    Try(() => File.Delete(written));
                }

                Log($"Made the shortcut {path}");
                items.Add(new RecordItem(RecordKind.File, path));
            }
        }

        /// <summary>Whether a shortcut's target is an address, such as <c>https://example.com/</c>, and not a file.</summary>
        private static bool IsAddress(string target)
        {
            var colon = target.IndexOf("://", StringComparison.Ordinal);
            return colon > 1 && char.IsAsciiLetter(target[0]) && target.AsSpan(0, colon).IndexOfAnyExcept(
                "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789+-.") < 0;
        }

        // The registry

        private void Registry()
        {
            if (script.Registry.Count == 0) return;
            events.Status(Text("StatusCreateRegistryEntries"));

            foreach (var entry in script.Registry)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Applies(entry.Tasks))
                {
                    Log($@"Left out the registry entry {RootName(entry.Root)}\{entry.Subkey}: its tasks are not ticked");
                    continue;
                }

                var root = request.Places.Root(entry.Root);
                var subkey = constants.Expand(entry.Subkey).Trim('\\');
                var name = Expanded(entry.ValueName);

                try
                {
                    // Type none makes the key and no value.
                    using var key = undo.CreateKey(root, subkey);
                    if (entry.ValueType == RegistryValueType.String)
                    {
                        undo.SetValue(root, subkey, key, name, Expanded(entry.ValueData), RegistryValueKind.String);
                        Log($@"Set the registry value {RootName(entry.Root)}\{subkey} [{(name.Length > 0 ? name : "(default)")}]");
                    }
                    else
                    {
                        Log($@"Made the registry key {RootName(entry.Root)}\{subkey}");
                    }
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
                {
                    throw new InstallException(Text("ErrorRegWriteKey", RootName(entry.Root), subkey) + "\r\n\r\n" + Native.ErrorText(error));
                }

                // What the uninstaller is to do with it.  It goes back through the record, so the value is written
                // last and removed first, and a key that is to go when it is empty is looked at after its value has
                // gone.  A flag that removes a key does nothing on an entry with no key: Inno Setup's help has that.
                var keyed = subkey.Length > 0;
                if (keyed && entry.Flags.HasFlag(RegistryFlags.UninsDeleteKeyIfEmpty)) items.Add(new RecordItem(RecordKind.RegistryKeyIfEmpty, subkey, entry.Root));
                if (keyed && entry.Flags.HasFlag(RegistryFlags.UninsDeleteKey)) items.Add(new RecordItem(RecordKind.RegistryKey, subkey, entry.Root));
                if (entry.Flags.HasFlag(RegistryFlags.UninsDeleteValue)) items.Add(new RecordItem(RecordKind.RegistryValue, subkey, entry.Root, name));
            }
        }

        private static string RootName(RegistryRoot root) => root == RegistryRoot.Hklm ? "HKEY_LOCAL_MACHINE" : "HKEY_CURRENT_USER";

        // The uninstaller, its record and the uninstall entry

        private void SaveUninstaller()
        {
            events.Status(Text("StatusSavingUninstall"));

            foreach (var entry in script.UninstallDelete)
            {
                var kind = entry.Type switch
                {
                    DeleteType.Files => RecordKind.DeleteFiles,
                    DeleteType.FilesAndOrDirs => RecordKind.DeleteFilesAndFolders,
                    _ => RecordKind.DeleteFolderIfEmpty,
                };
                items.Add(new RecordItem(kind, Path.GetFullPath(constants.Expand(entry.Name))));
            }

            // The folders files were installed into, the folders inside those and the Start menu folder that
            // something was put in, and the folders this run made: each goes when it is empty.
            foreach (var folder in destinations.Values.Concat(used).Concat(undo.CreatedFolders).Append(appFolder).Distinct(StringComparer.OrdinalIgnoreCase))
                items.Add(new RecordItem(RecordKind.Folder, folder));

            // An installation Inno Setup made is taken over (TDD 10).  Its record can't be read, and its uninstaller
            // is about to be replaced, so the record and the uninstaller's texts go: from here the installation is
            // what installers made here have put in it.  Undoing puts both back.
            if (UninstallEntry.IsInnoSetups(appFolder))
            {
                Log("Taking over the installation Inno Setup made");
                foreach (var name in UninstallEntry.InnoSetupFiles)
                {
                    var path = Path.Combine(appFolder, name);
                    Try(() =>
                    {
                        if (File.Exists(path)) undo.DeleteFile(path);
                    });
                }
            }

            // The uninstaller is this setup's own program, without the installer's data.  An installer made with a
            // signed uninstaller has its signature, and the two together are the file that was signed.
            SaveFile(Path.Combine(appFolder, UninstallerName), written =>
            {
                using var setup = new FileStream(request.SetupProgram, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
                using var output = new FileStream(written, FileMode.Create, FileAccess.Write, FileShare.None);
                if (!PeImage.CopyImage(setup, output, request.Package.UninstallerSignature)) throw new InstallException(Text("SetupFileCorrupt"));
            });
            Log($"Saved the uninstaller {Path.Combine(appFolder, UninstallerName)}");

            // An upgrade adds to the record that is there, so what an earlier version installed is still removed.
            // The uninstaller has no installer's data, so the record has its texts, in this installation's language.
            // The uninstaller runs the script's code too, so the record has its lines and the custom messages its
            // constants can ask for (TDD 5.3).
            var appId = UninstallEntry.AppId(script, constants);
            var recordPath = Path.Combine(appFolder, RecordName);
            var hasCode = script.Code.Any(line => line.Text.Trim().Length > 0);
            var record = new UninstallRecord
            {
                AppId = appId,
                AppName = constants.Expand(script.Directive("AppName") ?? ""),
                AppFolder = appFolder,
                AllUsers = request.Places.AllUsers,
                ChangesAssociations = script.Flag("ChangesAssociations", whenNotSet: false),
                GroupName = request.GroupName,
                Language = Uninstaller.Texts(request.Language, customMessages: hasCode),
                Items = items,
                Code = hasCode ? script.Code : [],
                Mutexes = SetupStart.Mutexes(script),
            }.After(UninstallRecord.Read(recordPath));
            SaveFile(recordPath, record.Write);
            Log($"Saved the installation's record {recordPath}");

            var rootName = UninstallEntry.Root(request.Places);
            var root = request.Places.Root(rootName);
            var subkey = UninstallEntry.KeyPath(appId);
            try
            {
                using var key = undo.CreateKey(root, subkey);
                foreach (var (name, value) in UninstallEntry.Values(request with { AppFolder = appFolder }, constants, UninstallEntry.DisplayName(request, constants)))
                {
                    if (value is null) undo.DeleteValue(root, subkey, key, name);
                    else undo.SetValue(root, subkey, key, name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                throw new InstallException(Text("ErrorRegWriteKey", RootName(rootName), subkey) + "\r\n\r\n" + Native.ErrorText(error));
            }

            Log($@"Wrote the uninstall entry {RootName(rootName)}\{subkey}");
        }

        /// <summary>Writes a file of setup's own beside where it goes, then puts it in its place.</summary>
        private void SaveFile(string path, Action<string> write)
        {
            var written = path + NewSuffix;
            try
            {
                write(written);
                if (File.Exists(path))
                {
                    undo.Replace(written, path);
                }
                else
                {
                    File.Move(written, path);
                    undo.Created(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                throw new InstallException(Problem("ErrorCreatingTemp", path, error));
            }
            finally
            {
                Try(() => File.Delete(written));
            }
        }

        // [Run]

        /// <summary>
        /// Runs the <c>[Run]</c> entries that aren't <c>postinstall</c>, and gives the ones that are, for the last
        /// page.  A silent installation has no last page: it leaves out the entries marked <c>skipifsilent</c> and
        /// runs the <c>postinstall</c> ones that are left.  A program that can't be started is reported and the rest
        /// still run.  The order is the one an installer Inno Setup made keeps (checked 31 December 2026, and 1
        /// January 2027 for the closed programs): the entries that aren't <c>postinstall</c>, each one's
        /// <c>Check</c> asked as its turn comes; then the closed programs are started again (TDD 6.3); then
        /// <c>CurStepChanged(ssPostInstall)</c>; then the <c>Check</c> of each <c>postinstall</c> entry; and in a
        /// silent installation <c>CurPageChanged(wpFinished)</c>, where a wizard would show its last page, and then
        /// those programs.
        /// </summary>
        private List<ProgramToRun> Programs()
        {
            var announced = false;

            void Start(ProgramToRun program)
            {
                if (!announced) events.Status(Text("StatusRunProgram"));
                announced = true;

                var start = request.Start(program);
                Log(!start.Started ? $"Could not start {program.Filename} ([Run])"
                    : start.ExitCode is { } code ? string.Create(CultureInfo.InvariantCulture, $"Ran {program.Filename}: exit code {code} ([Run])")
                    : $"Started {program.Filename}, not waited for ([Run])");
                if (!start.Started) events.Notice(Text("ErrorExecutingProgram", program.Filename));
            }

            foreach (var entry in script.Run.Where(entry => !entry.Flags.HasFlag(RunFlags.PostInstall)))
            {
                if (Program(entry) is { } program) Start(program);
            }

            RestartPrograms();
            request.Code?.Installed();

            var after = new List<ProgramToRun>();
            foreach (var entry in script.Run.Where(entry => entry.Flags.HasFlag(RunFlags.PostInstall)))
            {
                if (Program(entry) is { } program) after.Add(program);
            }

            if (!request.Silent)
            {
                foreach (var program in after) Log($"Kept for the last page: {program.Filename} ([Run], postinstall)");
                return after;
            }

            request.Code?.PageChanged(CodePages.Finished);
            foreach (var program in after) Start(program);
            return [];
        }

        /// <summary>A <c>[Run]</c> entry as the program to start, or null for one that is left out: marked
        /// <c>skipifsilent</c> in a silent installation, or with a <c>Check</c> that gives False.</summary>
        private ProgramToRun? Program(RunEntry entry)
        {
            if (request.Silent && entry.Flags.HasFlag(RunFlags.SkipIfSilent))
            {
                Log($"Left out {entry.Filename}: skipifsilent, in a silent installation ([Run])");
                return null;
            }

            if (entry.Check is { } check && !check.Evaluate(function => request.Code!.Check(function)))
            {
                Log($"Left out {entry.Filename}: its Check gave False ([Run])");
                return null;
            }

            string filename;
            try
            {
                filename = constants.Expand(entry.Filename);
            }
            catch (InvalidOperationException error)
            {
                Log($"Could not work out {entry.Filename}: {OneLine(error.Message)} ([Run])");
                events.Notice(error.Message);
                return null;
            }

            var description = entry.Description is { Length: > 0 } given ? Expanded(given) : Text("RunEntryExec", Path.GetFileName(filename));
            return new ProgramToRun(filename, description, entry.Flags.HasFlag(RunFlags.NoWait))
            {
                AsOriginalUser = entry.Flags.HasFlag(RunFlags.PostInstall),
            };
        }

        // Small things

        /// <summary>Whether an entry's <c>Tasks</c> holds for the tasks that are ticked.  No <c>Tasks</c> always does.</summary>
        private bool Applies(Condition? tasks) =>
            tasks?.Evaluate(task => request.Tasks.Contains(task, StringComparer.OrdinalIgnoreCase)) ?? true;

        /// <summary>A parameter's text with its constants' values in; empty for one the entry doesn't have.</summary>
        private string Expanded(string? text) => text is null ? "" : constants.Expand(text);

        /// <summary>A message of setup's language.</summary>
        private string Text(string id, params IReadOnlyList<string> arguments) => request.Language.Message(id, arguments);

        /// <summary>A message about a file, then the file, then what Windows reports.</summary>
        private string Problem(string id, string path, Exception error) =>
            string.Create(CultureInfo.InvariantCulture, $"{Text(id)}\r\n{path}\r\n\r\n{Native.ErrorText(error)}");

        /// <summary>A line for the log (TDD 6.5), when one is kept.</summary>
        private void Log(string text) => request.Log?.Invoke(text);

        /// <summary>A text of several lines as one, for the log.</summary>
        private static string OneLine(string text) => SetupLog.OneLine(text);
    }
}
