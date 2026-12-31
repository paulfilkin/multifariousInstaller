using MultifariousInstaller.Engine.Ui;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine;

/// <summary>
/// The setup engine's start (TDD 5).  The compiler makes an installer by adding the installer's data to the end of a
/// copy of this program.  At every start the program looks for that data in its own file and checks all of it
/// (TDD 7.2).  With good data it chooses setup's language, asking where the script calls for it, and shows the
/// wizard (TDD 5.1), which installs.  With no data, with data that is damaged, or with an installer it can't install
/// from yet, it reports why and ends with Setup's exit code for failing to start (TDD 6.4).
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var line = SetupCommandLine.Parse(args);
        var state = Open(out var package);
        using (package)
        {
            if (line.Check) return Check(state, package);
            if (state != PackageState.Good || package is null) return Stop(state == PackageState.Damaged ? EngineTexts.Damaged : WithoutInstaller());

            var program = Environment.ProcessPath!;
            if (line.CheckPages is not null) return PagePictures.Run(package, line, program);

            return Setup(package, line, program);
        }
    }

    /// <summary>Setup itself: what stops it before anything is shown, the language, then the wizard.</summary>
    private static int Setup(InstallerPackage package, SetupCommandLine line, string program)
    {
        var script = package.Script;
        if (SetupStart.Refusal(script) is var refusal and not InstallRefusal.None) return Stop(Application(package) + "\r\n\r\n" + EngineTexts.Refusal(refusal));
        if (!Windows.Register()) return Stop(EngineTexts.CannotStart);

        using var places = new WindowsPlaces(allUsers: false, program);

        // An application's id is the same in every language, so any language finds the installation before this one.
        var appId = UninstallEntry.AppId(script, new SetupConstants(places, package.Languages[0], line.Parameters));
        var previous = UninstallEntry.Read(places, appId);
        if (previous is { MadeByInnoSetup: true }) return Stop(Application(package) + "\r\n\r\n" + EngineTexts.Refusal(InstallRefusal.InnoSetupInstallation));

        var choice = SetupLanguage.Choose(script, package.Languages, line.Language, previous?.Language, Win32.GetUserDefaultUILanguage());
        var language = choice.Language;
        if (choice.Ask)
        {
            var dialog = new LanguageDialog(choice.DialogLanguage, package.Languages, choice.Language);
            var chosen = dialog.Ask();
            dialog.Close();
            if (chosen is null) return SetupExit.CancelledBefore;

            language = chosen;
        }

        return new WizardWindow(package, places, language, previous, line.Parameters, program).Run();
    }

    /// <summary>Reports why setup isn't starting, and gives its exit code for that (TDD 6.4).</summary>
    private static int Stop(string text)
    {
        Win32.MessageBox(0, text, EngineTexts.Title, Win32.MbOk | Win32.MbIconError);
        return SetupExit.NotStarted;
    }

    /// <summary>
    /// What a copy of the engine with no installer's data reports.  Beside an installation's record it is that
    /// installation's uninstaller (TDD 5.3), which is not built yet.
    /// </summary>
    private static string WithoutInstaller()
    {
        var folder = Path.GetDirectoryName(Environment.ProcessPath);
        return folder is not null && File.Exists(Path.Combine(folder, Installer.RecordName))
            ? EngineTexts.CannotUninstallYet
            : EngineTexts.NoInstaller;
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
