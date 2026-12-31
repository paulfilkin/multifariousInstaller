using MultifariousInstaller.Setup.Package;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The setup engine's start (TDD 5).  The compiler makes an installer by adding the installer's data to the end of a
/// copy of this program.  At every start the program looks for that data in its own file and checks all of it
/// (TDD 7.2).  Installing from it is not built yet: with good data the program names the application and ends with
/// Setup's exit code for failing to start (TDD 6.4), as it does with no data or with data that is damaged.
/// </summary>
internal static class Program
{
    /// <summary>Setup could not start (TDD 6.4).</summary>
    private const int FailedToStart = 1;

    // The engine's own texts, in English: what it reports when it has no installer's data to take its texts from.
    private const string Title = "Setup";
    private const string NoInstaller = "This program holds no installer.";
    private const string Damaged = "This installer is damaged, or was not downloaded completely. Download it again.";
    private const string CannotInstallYet = "This version of the setup engine holds an installer but can't install from it yet.";

    [STAThread]
    private static int Main(string[] args)
    {
        var state = Open(out var package);
        using (package)
        {
            if (args.Any(a => string.Equals(a, "/CHECK", StringComparison.OrdinalIgnoreCase))) return Check(state, package);

            var text = state switch
            {
                PackageState.Good => Application(package!) + "\r\n\r\n" + CannotInstallYet,
                PackageState.Damaged => Damaged,
                _ => NoInstaller,
            };
            Win32.MessageBox(0, text, Title, Win32.MbOk | Win32.MbIconError);
            return FailedToStart;
        }
    }

    /// <summary>
    /// <c>/CHECK</c> (TDD 9.2): the self-check, and for an installer a read of every file in its data through to the
    /// end, as an installation would read them.  Nothing is shown.
    /// </summary>
    private static int Check(PackageState state, InstallerPackage? package)
    {
        var result = SelfCheck.Run();
        if (result != 0) return result;

        return state switch
        {
            PackageState.None => 0,
            PackageState.Good => package!.ReadsBack() ? 0 : 1,
            _ => 1,
        };
    }

    /// <summary>This program's own file, looked through for an installer's data.  A file that can't be read is
    /// reported as damaged.</summary>
    private static PackageState Open(out InstallerPackage? package)
    {
        package = null;
        var path = Environment.ProcessPath;
        if (path is null) return PackageState.Damaged;

        try
        {
            return InstallerPackage.Open(path, out package);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return PackageState.Damaged;
        }
    }

    /// <summary>The application's name and version as the script has them.</summary>
    private static string Application(InstallerPackage package) =>
        package.Script.Directive("AppVerName")
        ?? $"{package.Script.Directive("AppName")} {package.Script.Directive("AppVersion")}".Trim();
}
