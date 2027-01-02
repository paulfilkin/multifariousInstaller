using System.ComponentModel;
using MultifariousInstaller.Setup.Code;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Setup.Compile;

/// <summary>What to compile, and with what.</summary>
/// <param name="Script">The script's path.</param>
/// <param name="Engine">The published setup engine's path: every installer is a copy of it with the installer's data
/// after it.</param>
public sealed record CompileRequest(string Script, string Engine)
{
    /// <summary>Names defined before the script is read: <c>/DName=value</c> on the compiler's command line (TDD 4.1).</summary>
    public IReadOnlyDictionary<string, string>? Defines { get; init; }

    /// <summary>The folder that holds the bundled message files (TDD 11).  Left out, the folder the program is in.</summary>
    public string? CompilerFolder { get; init; }

    /// <summary>A folder for the installer that takes the place of the script's <c>OutputDir</c>.</summary>
    public string? OutputFolder { get; init; }

    /// <summary>A file name, without <c>.exe</c>, that takes the place of the script's <c>OutputBaseFilename</c>.</summary>
    public string? OutputName { get; init; }

    /// <summary>A file to write the script's uninstaller to, so it can be signed (TDD 7.1).  Every check of a compile
    /// is made, and no installer is.</summary>
    public string? WriteUninstaller { get; init; }

    /// <summary>The script's uninstaller once it is signed, whose signature the installer is made with (TDD 7.1).
    /// Left out, the uninstaller is installed without one.</summary>
    public string? SignedUninstaller { get; init; }
}

/// <summary>How far compiling has got: how many of the files' bytes are compressed, of how many.</summary>
public readonly record struct CompileProgress(long Done, long Total)
{
    /// <summary>From 0 to 1.</summary>
    public double Fraction => Total <= 0 ? 1 : Math.Min(1, (double)Done / Total);
}

/// <summary>What compiling gave: the installer's path, or the errors.  There is no installer when there is an error.</summary>
public sealed record CompileResult(string? Installer, IReadOnlyList<ScriptError> Errors)
{
    /// <summary>The uninstaller's path, when that was asked for in place of an installer
    /// (<see cref="CompileRequest.WriteUninstaller"/>).</summary>
    public string? Uninstaller { get; init; }

    /// <summary>What the script leaves out that the installer is made without (TDD 7.1).  They stop nothing, and are
    /// given beside errors too.  A script that can't be read has none.</summary>
    public IReadOnlyList<ScriptError> Warnings { get; init; } = [];

    public bool Succeeded => Installer is not null || Uninstaller is not null;
}

/// <summary>
/// Makes a setup exe from a script (TDD 7): reads the script and its languages, finds the files, and writes a copy of
/// the setup engine with the script's icon and version details and the installer's data after it.  Every error found
/// before writing starts is given, not only the first.
/// </summary>
public static class SetupCompiler
{
    /// <summary>The published setup engine's file name.  The command-line compiler and the application each look
    /// for it beside themselves (TDD 7.3 and 8.5).</summary>
    public const string EngineName = "multifariousInstaller.Engine.exe";

    /// <summary>Inno Setup's defaults for a script that doesn't set them.</summary>
    private const string DefaultOutputDir = "Output";
    private const string DefaultOutputName = "mysetup";

    private const string CompilerPrefix = "compiler:";

    /// <summary>After the name of what is being made, until it is whole.</summary>
    private const string Unfinished = ".tmp";

    /// <param name="progress">Told how far the compressing has got.  The reports come from more than one thread, one
    /// at a time, and never go backwards.</param>
    /// <exception cref="OperationCanceledException">Cancelled.  No installer is left, whole or part.</exception>
    public static CompileResult Compile(CompileRequest request, IProgress<CompileProgress>? progress = null,
        CancellationToken cancellation = default)
    {
        if (request.WriteUninstaller is not null && request.SignedUninstaller is not null)
            throw new ArgumentException("The uninstaller is written to be signed, or an installer made with the signed one, not both at once.", nameof(request));

        cancellation.ThrowIfCancellationRequested();

        var read = ScriptReader.Read(request.Script, request.Defines);
        if (read.Script is null) return new CompileResult(null, read.Errors);
        return Compile(request, read.Script, progress, cancellation) with { Warnings = Warnings(read.Script) };
    }

    /// <summary>What to tell of a script that compiles: a detail the installer goes without because the script
    /// doesn't set it.</summary>
    private static List<ScriptError> Warnings(ScriptModel script)
    {
        var warnings = new List<ScriptError>();

        // One with a constant in it is set, though it gives no company name (VersionDetails).
        var publisher = script.Setup.GetValueOrDefault("AppPublisher");
        if (publisher is null || publisher.Value.Trim().Length == 0)
            warnings.Add(ScriptErrors.NoPublisher(publisher?.Origin ?? new Origin(script.File, 0)));

        return warnings;
    }

    private static CompileResult Compile(CompileRequest request, ScriptModel script, IProgress<CompileProgress>? progress,
        CancellationToken cancellation)
    {
        var compilerFolder = request.CompilerFolder ?? AppContext.BaseDirectory;
        var loaded = SetupLanguages.Load(script, compilerFolder);

        // Everything that can be checked before writing is, so one compile gives every error.
        var errors = new List<ScriptError>(loaded.Errors);

        if (script.Directive("AppName") is null) errors.Add(ScriptErrors.MissingDirective(script.File, "AppName"));
        if (script.Directive("AppVersion") is null && script.Directive("AppVerName") is null) errors.Add(ScriptErrors.MissingVersion(script.File));
        if (script.Directive("DefaultDirName") is null) errors.Add(ScriptErrors.MissingDirective(script.File, "DefaultDirName"));

        // Without it Inno Setup installs in 32-bit mode: the 32-bit Program Files and the 32-bit view of the registry.
        // The setup engine is a 64-bit program and installs in 64-bit mode only (TDD 4.3).
        if (script.Directive("ArchitecturesInstallIn64BitMode") is null) errors.Add(ScriptErrors.InstallModeNotSupported(script.File));

        // Setup looks for an earlier installation by the application's id before it asks who to install for, and
        // an id with a constant in it is not known that early (TDD 5.4).  Inno Setup's compiler stops here too.
        if (script.Setup.TryGetValue("AppId", out var id) && Constants.HasConstant(id.Value) &&
            InstallMode.AllowsQuestion(script) && InstallMode.UsesEarlier(script))
        {
            errors.Add(ScriptErrors.PreviousPrivilegesWithConstants(id.Origin));
        }

        // The script's [Code] (TDD 4.6): everything wrong with it, and each {cm:Name} it asks for in a text of its
        // own, which every language needs as it needs the script's.
        var code = ScriptCode.Read(script);
        errors.AddRange(code.Errors);
        foreach (var use in loaded.Languages is null ? [] : code.CustomMessageUses)
        {
            var without = loaded.Languages!.Where(language => !language.CustomMessages.ContainsKey(use.Name))
                .Select(language => language.Name)
                .ToList();
            if (without.Count > 0) errors.Add(ScriptErrors.CustomMessageMissing(use.Origin, use.Name, without));
        }

        var output = Output(request, script, errors);
        var icon = Icon(script, compilerFolder, errors);
        var (files, folders) = SourceFiles.Find(script, errors);
        CheckEngine(request.Engine, errors);

        if (output is not null)
        {
            foreach (var file in files.Where(file => Same(file.FullPath, output) || Same(file.FullPath, output + Unfinished)))
                errors.Add(ScriptErrors.OutputAmongSources(script.Files[file.Packaged.Entry].Origin, file.FullPath));
        }

        var uninstaller = request.WriteUninstaller is null ? null : Path.GetFullPath(request.WriteUninstaller);
        if (uninstaller is not null)
        {
            string?[] others = [script.File, Path.GetFullPath(request.Engine), output, .. files.Select(file => file.FullPath)];
            if (others.Any(other => other is not null && (Same(other, uninstaller) || Same(other, uninstaller + Unfinished))))
                errors.Add(ScriptErrors.UninstallerOverOther(uninstaller));
        }

        var signed = request.SignedUninstaller is null ? null : SignedUninstaller(Path.GetFullPath(request.SignedUninstaller), errors);

        if (errors.Count > 0 || output is null || loaded.Languages is null) return new CompileResult(null, errors);

        var total = files.Sum(file => file.Packaged.Size);
        if (uninstaller is null) progress?.Report(new CompileProgress(0, total));

        var made = uninstaller ?? output;
        var temporary = made + Unfinished;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(made)!);

            // The engine's image alone: a signature on the engine is the engine's, and wouldn't fit what is made here.
            using (var engine = new FileStream(request.Engine, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var copy = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                if (!PeImage.CopyImage(engine, copy)) return new CompileResult(null, [ScriptErrors.EngineNotUsable(request.Engine)]);
            }

            try
            {
                ExeResources.Set(temporary, icon, VersionDetails(script));
            }
            catch (Win32Exception error)
            {
                return new CompileResult(null, [ScriptErrors.ResourcesNotSet(made, error.Message)]);
            }

            using (var stream = new FileStream(temporary, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                // The data goes where the engine will look for it: at the end of its image, as its headers have it
                // now that its resources are changed.
                var end = PeImage.End(stream);
                if (end is null) return new CompileResult(null, [ScriptErrors.EngineNotUsable(request.Engine)]);
                stream.SetLength(end.Value);

                // What is there now is the uninstaller too (TDD 5.3).  With the signature on it, it must be the file
                // that was signed: setup puts the two together in the same way.
                if (signed is var (signature, bytes))
                {
                    using var own = new MemoryStream();
                    if (!PeImage.CopyImage(stream, own, signature) || !own.GetBuffer().AsSpan(0, (int)own.Length).SequenceEqual(bytes))
                        return new CompileResult(null, [ScriptErrors.UninstallerDiffers(Path.GetFullPath(request.SignedUninstaller!))]);
                }

                if (uninstaller is null)
                {
                    stream.Position = end.Value;
                    PackageWriter.Write(stream, script, loaded.Languages, files, folders, signed?.Signature,
                        progress is null ? null : done => progress.Report(new CompileProgress(done, total)), cancellation);
                }
            }

            File.Move(temporary, made, overwrite: true);
        }
        catch (SourceFileException error)
        {
            return new CompileResult(null, [ScriptErrors.SourceNotRead(script.Files[error.File.Packaged.Entry].Origin, error.File.FullPath, error.Message)]);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return new CompileResult(null, [uninstaller is null
                ? ScriptErrors.OutputNotWritten(output, error.Message)
                : ScriptErrors.UninstallerNotWritten(uninstaller, error.Message)]);
        }
        finally
        {
            // A compile that fails or is cancelled leaves no half-made installer.
            try
            {
                File.Delete(temporary);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // Nothing more can be done about it here.
            }
        }

        if (uninstaller is not null) return new CompileResult(null, []) { Uninstaller = uninstaller };

        progress?.Report(new CompileProgress(total, total));
        return new CompileResult(output, []);
    }

    /// <summary>The signed uninstaller's signature and all its bytes, or null with an error added.  Whether it is the
    /// uninstaller of this script can't be known until that one is made.</summary>
    private static (ProgramSignature Signature, byte[] Bytes)? SignedUninstaller(string path, List<ScriptError> errors)
    {
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (PeImage.Signature(new MemoryStream(bytes)) is { } signature) return (signature, bytes);
            errors.Add(ScriptErrors.UninstallerNotSigned(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            errors.Add(ScriptErrors.SignedUninstallerNotRead(path, error.Message));
        }

        return null;
    }

    /// <summary>The installer's full path, or null with an error added.</summary>
    private static string? Output(CompileRequest request, ScriptModel script, List<ScriptError> errors)
    {
        var before = errors.Count;
        string folder;
        if (request.OutputFolder is not null)
        {
            folder = Path.GetFullPath(request.OutputFolder);
        }
        else
        {
            var directive = script.Setup.GetValueOrDefault("OutputDir");
            var value = directive?.Value.Trim() ?? DefaultOutputDir;
            var at = directive?.Origin ?? new Origin(script.File, 0);
            folder = "";
            try
            {
                // "userdocs:" and the like are Inno Setup's own places.  A drive's colon is the second character.
                if (value.Length == 0 || value.IndexOf(':') > 1) errors.Add(ScriptErrors.OutputDirNotSupported(at, value));
                else folder = Path.GetFullPath(Path.Combine(script.Folder, value));
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
            {
                errors.Add(ScriptErrors.OutputDirNotSupported(at, value));
            }
        }

        var nameDirective = script.Setup.GetValueOrDefault("OutputBaseFilename");
        var name = (request.OutputName ?? nameDirective?.Value ?? DefaultOutputName).Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            errors.Add(ScriptErrors.OutputNameNotAFileName(nameDirective?.Origin ?? new Origin(script.File, 0), name));

        return errors.Count == before ? Path.Combine(folder, name + ".exe") : null;
    }

    /// <summary>The pictures of the script's <c>SetupIconFile</c>, or null when it has none or an error was added.</summary>
    private static IReadOnlyList<IconImage>? Icon(ScriptModel script, string compilerFolder, List<ScriptError> errors)
    {
        if (!script.Setup.TryGetValue("SetupIconFile", out var directive) || directive.Value.Trim().Length == 0) return null;

        var name = directive.Value.Trim();
        byte[] bytes;
        try
        {
            var path = name.StartsWith(CompilerPrefix, StringComparison.OrdinalIgnoreCase)
                ? Path.Combine(compilerFolder, name[CompilerPrefix.Length..])
                : Path.Combine(script.Folder, name);
            bytes = File.ReadAllBytes(Path.GetFullPath(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            errors.Add(ScriptErrors.IconNotFound(directive.Origin, name));
            return null;
        }

        var icon = IconFile.Read(bytes);
        if (icon is null) errors.Add(ScriptErrors.IconNotAnIcon(directive.Origin, name));
        return icon;
    }

    private static void CheckEngine(string engine, List<ScriptError> errors)
    {
        try
        {
            using var stream = new FileStream(engine, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (PeImage.End(stream) != stream.Length && PeImage.Signature(stream) is null) errors.Add(ScriptErrors.EngineNotUsable(Path.GetFullPath(engine)));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            errors.Add(ScriptErrors.EngineNotFound(engine));
        }
    }

    /// <summary>
    /// The installer's version details, with Inno Setup's defaults (its help, read 31 December 2026) but for the
    /// version: the description is <c>AppName</c> followed by "Setup", the company <c>AppPublisher</c>, the copyright
    /// <c>AppCopyright</c>, the product <c>AppName</c> and the product's version <c>AppVersion</c>.  A directive that
    /// holds a constant gives an empty text, because a constant has no value until setup runs.
    /// <para>The version is <c>VersionInfoVersion</c>.  Without it Inno Setup has 0.0.0.0; here it is <c>AppVersion</c>
    /// where that is numbers alone, with all four written, and 0.0.0.0 where it isn't (TDD 7.1).</para>
    /// </summary>
    private static byte[] VersionDetails(ScriptModel script)
    {
        var versionText = script.Directive("VersionInfoVersion")?.Trim() is { Length: > 0 } written ? written
            : script.Directive("AppVersion")?.Trim() is { } application && SetupDirectives.IsVersion(application) ? string.Join('.', Numbers(application))
            : "0.0.0.0";
        var numbers = Numbers(versionText);

        var appName = Plain(script.Directive("AppName"));
        var appVersion = Plain(script.Directive("AppVersion"));
        var description = script.Directive("VersionInfoDescription") ?? (appName.Length > 0 ? appName + " Setup" : "");

        return VersionResource.Build(numbers, numbers,
        [
            new("CompanyName", Plain(script.Directive("AppPublisher"))),
            new("FileDescription", description),
            new("FileVersion", versionText),
            new("LegalCopyright", Plain(script.Directive("AppCopyright"))),
            new("ProductName", appName),
            new("ProductVersion", appVersion.Length > 0 ? appVersion : versionText),
        ]);
    }

    /// <summary>A version's four numbers, with zeros for the ones it leaves out.</summary>
    private static ushort[] Numbers(string version)
    {
        var numbers = new ushort[4];
        var parts = version.Split('.');
        for (var i = 0; i < parts.Length && i < 4; i++) numbers[i] = ushort.TryParse(parts[i], out var number) ? number : (ushort)0;
        return numbers;
    }

    /// <summary>A directive's value when it holds no constant, otherwise nothing.</summary>
    private static string Plain(string? value) => value is null || value.Contains('{') ? "" : value;

    private static bool Same(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
}
