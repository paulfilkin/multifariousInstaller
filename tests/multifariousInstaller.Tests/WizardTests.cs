using Microsoft.Win32;
using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Tests;

/// <summary>
/// What the wizard decides without a window (TDD 5.1): which pages a script shows, setup's language, the texts, what
/// the Ready page lists, the checks of a folder and of a Start menu folder's name, the exit codes, and the command
/// line.  The sample is <c>Scripts\Wizard.iss</c>, with Inno Setup's own message files.
/// </summary>
public class WizardTests
{
    private const string Dutch = "nl";

    /// <summary>The first lines of a script a test writes: one a wizard installs from.</summary>
    private const string Setup = """
        [Setup]
        AppName=Sample Notes
        AppVersion=1.2.3
        DefaultDirName={autopf}\Sample Notes
        ArchitecturesInstallIn64BitMode=x64compatible
        PrivilegesRequired=lowest

        """;

    private const string Icon = """
        [Icons]
        Name: "{group}\Sample Notes"; Filename: "{app}\SampleNotes.exe"

        """;

    /// <summary>Folders that are only names: nothing here looks in one.</summary>
    internal sealed class NamedPlaces : IInstallPlaces
    {
        public bool AllUsers => false;

        public string? Folder(string name) => @"C:\Places\" + name;

        public RegistryKey Root(RegistryRoot root) => throw new NotSupportedException();

        public void AssociationsChanged()
        {
        }
    }

    private static ScriptModel Sample()
    {
        var result = ScriptReader.Read(Path.Combine(TestScript.Samples, "Wizard.iss"));
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Script!;
    }

    private static IReadOnlyList<Language> Languages(ScriptModel script)
    {
        var result = SetupLanguages.Load(script, TestLanguages.Bundled);
        Assert.True(result.Succeeded, string.Join(Environment.NewLine, result.Errors));
        return result.Languages!;
    }

    private static Language Named(IReadOnlyList<Language> languages, string name) => languages.Single(language => language.Name == name);

    private static SetupConstants Constants(Language language) => new(new NamedPlaces(), language);

    private static WizardTexts Texts(ScriptModel script, Language language) => new(script, language, Constants(language));

    private static PreviousInstallation Earlier(string folder = @"C:\Earlier\Sample Notes", string? group = "Earlier Notes",
        string? language = null, string[]? ticked = null, string[]? unticked = null) =>
        new(folder, group, ticked ?? [], unticked ?? [], language, MadeByInnoSetup: false);

    // The pages

    [Fact]
    public void TheSample_ShowsEveryPage()
    {
        // All but Preparing to Install, which no script calls for: the wizard stops at it when a program is found.
        Assert.Equal(WizardPages.All.Where(page => page != WizardPage.Preparing), WizardPages.For(Sample(), previous: null));
        Assert.Equal(WizardPage.Preparing, WizardPages.All[WizardPages.All.ToList().IndexOf(WizardPage.Installing) - 1]);
    }

    [Fact]
    public void OverAnEarlierInstallation_TheFolderAndStartMenuPagesAreHidden()
    {
        Assert.Equal([WizardPage.Welcome, WizardPage.SelectTasks, WizardPage.Ready, WizardPage.Installing, WizardPage.Finished],
            WizardPages.For(Sample(), Earlier()));
    }

    [Fact]
    public void AScriptThatSetsNothing_HidesWelcome_AndHasNoPageForWhatItLacks()
    {
        var script = TestScript.Model(Setup);

        Assert.Equal([WizardPage.SelectDir, WizardPage.Ready, WizardPage.Installing, WizardPage.Finished], WizardPages.For(script, null));
    }

    [Theory]
    [InlineData("DisableWelcomePage=no", true)]
    [InlineData("DisableWelcomePage=yes", false)]
    [InlineData("", false)]
    public void Welcome_IsShownOnlyWhenTheScriptAsks(string directive, bool shown)
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\n" + directive));

        Assert.Equal(shown, WizardPages.For(script, null).Contains(WizardPage.Welcome));
    }

    [Theory]
    [InlineData("", false, true)]
    [InlineData("", true, false)]
    [InlineData("DisableDirPage=auto", true, false)]
    [InlineData("DisableDirPage=no", true, true)]
    [InlineData("DisableDirPage=yes", false, false)]
    [InlineData("UsePreviousAppDir=no", true, true)]
    public void TheFolderPage_FollowsDisableDirPage(string directive, bool overEarlier, bool shown)
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\n" + directive));

        Assert.Equal(shown, WizardPages.ShowsDir(script, overEarlier ? Earlier() : null));
    }

    [Theory]
    [InlineData("", false, true)]
    [InlineData("", true, false)]
    [InlineData("DisableProgramGroupPage=no", true, true)]
    [InlineData("DisableProgramGroupPage=yes", false, false)]
    public void TheStartMenuPage_FollowsDisableProgramGroupPage(string directive, bool overEarlier, bool shown)
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\n" + directive) + Icon);

        Assert.Equal(shown, WizardPages.ShowsGroup(script, overEarlier ? Earlier() : null));
    }

    [Fact]
    public void TheStartMenuPage_IsShownOverAnEarlierInstallationThatHadNoFolder_AndNeverWithoutShortcuts()
    {
        Assert.True(WizardPages.ShowsGroup(TestScript.Model(Setup + Icon), Earlier(group: null)));
        Assert.False(WizardPages.ShowsGroup(TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\nDisableProgramGroupPage=no")), null));
    }

    // The language

    [Fact]
    public void TheLanguage_IsTheOneTheSwitchNames_AndNothingIsAsked()
    {
        var script = Sample();
        var languages = Languages(script);

        var choice = SetupLanguage.Choose(script, languages, asked: "NL", previous: "ar", windowsLanguage: 0x0409);

        Assert.Equal(Dutch, choice.Language.Name);
        Assert.False(choice.Ask);
        Assert.Equal(Dutch, choice.DialogLanguage.Name);
    }

    [Fact]
    public void ASwitchThatNamesNoLanguage_IsPassedOver()
    {
        var script = Sample();

        var choice = SetupLanguage.Choose(script, Languages(script), asked: "xx", previous: null, windowsLanguage: 0x0413);

        Assert.Equal(Dutch, choice.Language.Name);
        Assert.True(choice.Ask);
    }

    [Fact]
    public void TheEarlierInstallationsLanguage_ComesBeforeWindows_AndTheDialogStaysInWindows()
    {
        var script = Sample();

        var choice = SetupLanguage.Choose(script, Languages(script), asked: null, previous: "ar", windowsLanguage: 0x0413);

        Assert.Equal("ar", choice.Language.Name);
        Assert.True(choice.Ask);
        Assert.Equal(Dutch, choice.DialogLanguage.Name);
    }

    [Theory]
    [InlineData(0x0413, "nl")] // Dutch, the Netherlands: the file's own identifier.
    [InlineData(0x0813, "nl")] // Dutch, Belgium: the same language.
    [InlineData(0x2801, "ar")] // Arabic, Syria.
    [InlineData(0x0809, "en")] // English, United Kingdom.
    [InlineData(0x0407, "en")] // German: none of the languages, so the first.
    [InlineData(0, "en")]
    public void WithoutASwitchOrAnEarlierInstallation_TheLanguageIsWindows_ElseTheFirst(int windows, string expected)
    {
        var script = Sample();

        Assert.Equal(expected, SetupLanguage.Choose(script, Languages(script), null, null, windows).Language.Name);
    }

    [Theory]
    [InlineData("", 0x0413, true)]
    [InlineData("ShowLanguageDialog=yes", 0x0413, true)]
    [InlineData("ShowLanguageDialog=no", 0x0407, false)]
    [InlineData("ShowLanguageDialog=auto", 0x0413, false)]
    [InlineData("ShowLanguageDialog=auto", 0x0407, true)]
    public void TheDialog_FollowsShowLanguageDialog(string directive, int windows, bool asks)
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\n" + directive));
        var languages = Languages(Sample());

        Assert.Equal(asks, SetupLanguage.Choose(script, languages, null, null, windows).Ask);
    }

    [Fact]
    public void AScriptWithOneLanguage_NeverAsks()
    {
        var script = Sample();
        IReadOnlyList<Language> one = [Languages(script)[0]];

        Assert.False(SetupLanguage.Choose(script, one, null, null, 0x0407).Ask);
    }

    // The texts

    [Fact]
    public void AMessage_HasTheApplicationsNamePutIn()
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);

        Assert.Equal("Sample Notes", texts.AppName);
        Assert.Equal("Sample Notes version 1.2.3", texts.AppVerName);
        Assert.Equal("Setup - Sample Notes", texts.WindowTitle);
        Assert.Equal("Welcome to the Sample Notes Setup Wizard", texts.Message("WelcomeLabel1"));
        Assert.StartsWith("This will install Sample Notes version 1.2.3 on your computer.\r\n\r\n", texts.Message("WelcomeLabel2"));
        Assert.Equal("The folder:\r\n\r\nC:\\Notes\r\n\r\nalready exists. Would you like to install to that folder anyway?",
            texts.Message("DirExists", @"C:\Notes"));
    }

    [Fact]
    public void AppVerName_IsTheScripts_WhereItHasOne()
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\nAppVerName=Sample Notes, the third"));

        Assert.Equal("Sample Notes, the third", Texts(script, Languages(Sample())[0]).AppVerName);
    }

    [Fact]
    public void TheTexts_AreTheLanguages()
    {
        var script = Sample();
        var languages = Languages(script);
        var dutch = Texts(script, Named(languages, Dutch));

        Assert.Equal(Named(languages, Dutch).Message("ButtonNext"), dutch.Message("ButtonNext"));
        Assert.NotEqual(Texts(script, languages[0]).Message("WelcomeLabel1"), dutch.Message("WelcomeLabel1"));
        Assert.Contains("Sample Notes", dutch.Message("WelcomeLabel1"));
        Assert.True(Named(languages, "ar").Options.RightToLeft);
    }

    [Theory]
    [InlineData("&Next >", "Next >")]
    [InlineData("B&rowse...", "Browse...")]
    [InlineData("Notes && tips", "Notes & tips")]
    [InlineData("Cancel", "Cancel")]
    public void AScreenReadersText_HasNoKeyMark(string text, string expected)
    {
        Assert.Equal(expected, WizardTexts.WithoutKey(text));
    }

    [Theory]
    [InlineData(0L, "At least 0.0 MB of free disk space is required.")]
    [InlineData(1L, "At least 0.1 MB of free disk space is required.")]
    [InlineData(1_992_294L, "At least 1.9 MB of free disk space is required.")]
    [InlineData(173_120_000L, "At least 165.2 MB of free disk space is required.")]
    [InlineData(1_073_741_824L, "At least 1.0 GB of free disk space is required.")]
    [InlineData(2_800_000_000L, "At least 2.7 GB of free disk space is required.")]
    public void TheSpaceNeeded_IsInMegabytes_OrGigabytes(long bytes, string expected)
    {
        var script = Sample();

        Assert.Equal(expected, Texts(script, Languages(script)[0]).SpaceNeeded(bytes));
    }

    [Fact]
    public void TheLastPagesText_MentionsShortcutsOnlyWhenSomeWereMade()
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);

        Assert.Contains("shortcuts", texts.Finished(shortcutsMade: true));
        Assert.Equal("Setup has finished installing Sample Notes on your computer.", texts.Finished(shortcutsMade: false));
    }

    // The choices

    [Fact]
    public void TheChoices_StartFromTheScripts()
    {
        var script = Sample();
        var choices = new WizardChoices(script, Constants(Languages(script)[0]), previous: null);

        Assert.Equal(@"C:\Places\userpf\Sample Notes Wizard", choices.AppFolder);
        Assert.Equal("Sample Notes Wizard", choices.GroupName);
        Assert.False(choices.NoIcons);
        Assert.Equal(["desktopicon", "notes", "tips"], choices.Tasks);
        Assert.True(choices.MakesGroup);
    }

    [Fact]
    public void TheChoices_StartFromTheEarlierInstallations()
    {
        var script = Sample();
        var earlier = Earlier(ticked: ["startup"], unticked: ["desktopicon", "notes"]);
        var choices = new WizardChoices(script, Constants(Languages(script)[0]), earlier);

        Assert.Equal(@"C:\Earlier\Sample Notes", choices.AppFolder);
        Assert.Equal("Earlier Notes", choices.GroupName);

        // "tips" is a task the earlier installation didn't have, so it is as the script has it: ticked.
        Assert.Equal(["startup", "tips"], choices.Tasks);
    }

    [Fact]
    public void ATaskIsTickedAndUnticked_AndTheTasksStayInTheScriptsOrder()
    {
        var script = Sample();
        var choices = new WizardChoices(script, Constants(Languages(script)[0]), null);

        choices.Tick("startup", true);
        choices.Tick("DESKTOPICON", false);

        Assert.Equal(["startup", "notes", "tips"], choices.Tasks);
        Assert.True(choices.IsTicked("Startup"));
        Assert.False(choices.IsTicked("desktopicon"));
    }

    [Fact]
    public void TheTasks_AreGroupedByTheTextTheyShare_WhileTheyFollowOneAnother()
    {
        var script = Sample();
        var groups = new WizardChoices(script, Constants(Languages(script)[0]), null).TaskGroups();

        Assert.Equal(["Additional shortcuts:", "File types:", null], groups.Select(group => group.Description));
        Assert.Equal(["desktopicon", "startup"], groups[0].Tasks.Select(task => task.Name));
        Assert.Equal(["Create a &desktop shortcut", "Start with &Windows"], groups[0].Tasks.Select(task => task.Description));
        Assert.Equal(["notes"], groups[1].Tasks.Select(task => task.Name));
        Assert.Equal(["tips"], groups[2].Tasks.Select(task => task.Name));
    }

    [Fact]
    public void TasksWithOneGroupText_ThatDontFollowOneAnother_AreTwoGroups()
    {
        var script = TestScript.Model(Setup + """
            [Tasks]
            Name: "one"; Description: "One"; GroupDescription: "First:"
            Name: "two"; Description: "Two"
            Name: "three"; Description: "Three"; GroupDescription: "First:"
            """);
        var groups = new WizardChoices(script, Constants(Languages(Sample())[0]), null).TaskGroups();

        Assert.Equal(["First:", null, "First:"], groups.Select(group => group.Description));
    }

    [Fact]
    public void TheReadyPage_ListsTheFolder_TheStartMenuFolder_AndTheTickedTasks()
    {
        var script = Sample();
        var language = Languages(script)[0];
        var choices = new WizardChoices(script, Constants(language), null);

        Assert.Equal("""
            Destination location:
                  C:\Places\userpf\Sample Notes Wizard

            Start Menu folder:
                  Sample Notes Wizard

            Additional tasks:
                  Additional shortcuts:
                        Create a desktop shortcut
                  File types:
                        Open .note files with Sample Notes
                  Show a tip each day
            """.ReplaceLineEndings("\r\n"), choices.ReadyMemo(language));
    }

    [Fact]
    public void TheReadyPage_LeavesOutWhatIsNotMadeOrNotTicked()
    {
        var script = Sample();
        var language = Languages(script)[0];
        var choices = new WizardChoices(script, Constants(language), null) { NoIcons = true };
        foreach (var task in script.Tasks) choices.Tick(task.Name, false);

        Assert.False(choices.MakesGroup);
        Assert.Equal("Destination location:\r\n      C:\\Places\\userpf\\Sample Notes Wizard", choices.ReadyMemo(language));
    }

    [Fact]
    public void TheReadyPage_LeavesOutAFolderWhosePageTheScriptHides()
    {
        var script = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\nDisableDirPage=yes\r\nDisableProgramGroupPage=yes") + Icon);
        var language = Languages(Sample())[0];

        Assert.Equal("", new WizardChoices(script, Constants(language), null).ReadyMemo(language));
    }

    // The folder

    [Theory]
    [InlineData(@"  C:\Notes\  ", @"C:\Notes")]
    [InlineData(@"C:/Notes/Mine", @"C:\Notes\Mine")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"\\server\share\", @"\\server\share")]
    public void AFoldersText_IsTidied(string text, string expected)
    {
        Assert.Equal(expected, DestinationFolder.Tidy(text));
    }

    [Theory]
    [InlineData(@"Notes", "InvalidPath")]
    [InlineData(@"C:Notes", "InvalidPath")]
    [InlineData(@"\Notes", "InvalidPath")]
    [InlineData(@"\\server", "InvalidPath")]
    [InlineData(@"\\server\\Notes", "InvalidPath")]
    [InlineData("", "InvalidPath")]
    [InlineData(@"C:\No*tes", "BadDirName32")]
    [InlineData(@"C:\Notes\a:b", "BadDirName32")]
    [InlineData(@"C:\Notes\\Mine", "InvalidDirName")]
    [InlineData(@"C:\Notes.", "InvalidDirName")]
    [InlineData(@"C:\Notes \Mine", "InvalidDirName")]
    public void AFolderThatCantBeUsed_HasItsMessage(string path, string message)
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);
        var expected = message == "BadDirName32" ? texts.Message(message, "/ : * ? \" < > |") : texts.Message(message);

        Assert.Equal(expected, DestinationFolder.Problem(texts, path));
    }

    [Fact]
    public void AFolder_OnADriveThatIsThere_CanBeUsed_AndOneThatIsTooLongOrOnNoDriveCannot()
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);
        var drive = Path.GetPathRoot(Path.GetTempPath())!;
        var missing = "CDEFGHIJKLMNOPQRSTUVWXYZ".Select(letter => letter + @":\").First(root => !Directory.Exists(root));

        Assert.Null(DestinationFolder.Problem(texts, drive + "Sample Notes"));
        Assert.Null(DestinationFolder.Problem(texts, drive));
        Assert.Equal(texts.Message("DirNameTooLong"), DestinationFolder.Problem(texts, drive + new string('n', 240)));
        Assert.Equal(texts.Message("InvalidDrive"), DestinationFolder.Problem(texts, missing + "Sample Notes"));
    }

    [Fact]
    public void AFolderThatIsThere_IsAskedAbout_UnlessItIsTheEarlierInstallations()
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);
        using var test = TestInstaller.Empty();
        var there = test.Folder;
        var notThere = Path.Combine(test.Folder, "Not there");

        Assert.Equal(texts.Message("DirExists", there), DestinationFolder.ExistsQuestion(texts, script, there, previous: null));
        Assert.Null(DestinationFolder.ExistsQuestion(texts, script, notThere, previous: null));
        Assert.Null(DestinationFolder.ExistsQuestion(texts, script, there, Earlier(folder: there.ToUpperInvariant() + "\\")));
        Assert.NotNull(DestinationFolder.ExistsQuestion(texts, script, there, Earlier(folder: notThere)));

        // With UsePreviousAppDir=no setup doesn't look for the earlier installation's folder, so it asks.
        var ownFolder = TestScript.Model(Setup.Replace("[Setup]", "[Setup]\r\nUsePreviousAppDir=no"));
        Assert.NotNull(DestinationFolder.ExistsQuestion(texts, ownFolder, there, Earlier(folder: there)));
    }

    [Fact]
    public void ADriveWithTooLittleRoom_IsAskedAbout()
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);

        Assert.Equal(texts.Message("DiskSpaceWarning", "2048", "1"),
            DestinationFolder.SpaceQuestion(texts, @"C:\Notes", needed: 2 * 1024 * 1024, free: _ => 1));
        Assert.Null(DestinationFolder.SpaceQuestion(texts, @"C:\Notes", needed: 2048, free: _ => 2048));
        Assert.Null(DestinationFolder.SpaceQuestion(texts, @"\\server\share\Notes", needed: 2048, free: _ => null));

        // Windows' own answer, for the drive the temporary folder is on: there is room for one byte.
        Assert.Null(DestinationFolder.SpaceQuestion(texts, Path.GetTempPath(), needed: 1));
    }

    [Theory]
    [InlineData(@"D:\", @"D:\Sample Notes Wizard")]
    [InlineData(@"D:\Programs", @"D:\Programs\Sample Notes Wizard")]
    [InlineData(@"D:\Programs\sample notes wizard\", @"D:\Programs\sample notes wizard")]
    public void AFolderChosenWithBrowse_GetsTheLastPartOfTheScriptsFolder(string chosen, string expected)
    {
        var script = Sample();

        Assert.Equal(expected, DestinationFolder.AfterBrowse(script, Constants(Languages(script)[0]), chosen));
    }

    // The Start menu folder

    [Theory]
    [InlineData("Sample Notes", null)]
    [InlineData(@"Example Works\Sample Notes", null)]
    [InlineData("", "MustEnterGroupName")]
    [InlineData("   ", "MustEnterGroupName")]
    [InlineData("Sample: Notes", "BadGroupName")]
    [InlineData(@"\Sample Notes", "InvalidGroupName")]
    [InlineData(@"Sample Notes\", "InvalidGroupName")]
    [InlineData(@"Example Works\\Sample Notes", "InvalidGroupName")]
    [InlineData("Sample Notes.", "InvalidGroupName")]
    public void AStartMenuFoldersName_IsChecked(string name, string? message)
    {
        var script = Sample();
        var texts = Texts(script, Languages(script)[0]);
        var expected = message switch
        {
            null => null,
            "BadGroupName" => texts.Message(message, "/ : * ? \" < > |"),
            _ => texts.Message(message),
        };

        Assert.Equal(expected, StartMenuFolder.Problem(texts, name));
    }

    [Theory]
    [InlineData(@"C:\Start\Programs", "Sample Notes")]
    [InlineData(@"C:\Start\Programs\Accessories", @"Accessories\Sample Notes")]
    [InlineData(@"c:\start\programs\Example Works\sample notes\", @"Example Works\sample notes")]
    [InlineData(@"C:\Start", null)]
    [InlineData(@"C:\Start\Programs and more", null)]
    [InlineData(@"D:\Elsewhere", null)]
    public void AFolderChosenWithBrowse_IsANameUnderTheProgramsFolder_OrIsRefused(string chosen, string? expected)
    {
        Assert.Equal(expected, StartMenuFolder.AfterBrowse(@"C:\Start\Programs\", chosen, @"Example Works\Sample Notes"));
    }

    // Starting and ending

    [Theory]
    [InlineData("PrivilegesRequired=lowest", "", InstallRefusal.None)]
    [InlineData("PrivilegesRequired=admin", "", InstallRefusal.Privileges)]
    [InlineData("", "", InstallRefusal.Privileges)]
    [InlineData("PrivilegesRequired=lowest", "[Code]\r\nfunction InitializeSetup: Boolean;\r\nbegin\r\n  Result := True;\r\nend;", InstallRefusal.None)]
    [InlineData("PrivilegesRequired=admin", "[Code]\r\nfunction InitializeSetup: Boolean;\r\nbegin\r\n  Result := True;\r\nend;", InstallRefusal.Privileges)]
    [InlineData("PrivilegesRequired=lowest", "[Run]\r\nFilename: \"{app}\\SampleNotes.exe\"; Check: WasRunning", InstallRefusal.None)]
    public void SetupRefusesAScriptItCantInstallFromYet(string privileges, string rest, InstallRefusal expected)
    {
        var script = TestScript.Model($"""
            [Setup]
            AppName=Sample Notes
            AppVersion=1.2.3
            DefaultDirName=C:\Notes
            ArchitecturesInstallIn64BitMode=x64compatible
            {privileges}

            {rest}
            """);

        Assert.Equal(expected, SetupStart.Refusal(script));
    }

    [Fact]
    public void TheSample_IsNotRefused()
    {
        Assert.Equal(InstallRefusal.None, SetupStart.Refusal(Sample()));
    }

    [Theory]
    [InlineData(InstallOutcome.Installed, 0)]
    [InlineData(InstallOutcome.Refused, 1)]
    [InlineData(InstallOutcome.Failed, 4)]
    [InlineData(InstallOutcome.Cancelled, 5)]
    public void AnInstallationsEnd_HasInnoSetupsExitCode(InstallOutcome outcome, int code)
    {
        Assert.Equal(code, SetupExit.For(outcome));
        Assert.Equal(2, SetupExit.CancelledBefore);
    }

    // The command line

    [Fact]
    public void TheCommandLine_HasItsSwitches_WhateverTheirCase()
    {
        var line = SetupCommandLine.Parse(["/check", "/CheckPages=C:\\Pictures of pages", "/CHECKSCALE=150", "/Lang=nl", "/CheckRunning=\"C:\\Checks made\\running.txt\""]);

        Assert.True(line.Check);
        Assert.Equal(@"C:\Pictures of pages", line.CheckPages);
        Assert.Equal(150, line.CheckScale);
        Assert.Equal(@"C:\Checks made\running.txt", line.CheckRunning);
        Assert.Equal("nl", line.Language);
    }

    [Fact]
    public void TheCommandLine_WithNothing_HasNothing()
    {
        var line = SetupCommandLine.Parse([]);

        Assert.False(line.Check);
        Assert.Null(line.CheckPages);
        Assert.Null(line.CheckScale);
        Assert.Null(line.CheckRunning);
        Assert.Null(SetupCommandLine.Parse(["/CHECKRUNNING"]).CheckRunning);
        Assert.Null(line.Language);
        Assert.Empty(line.Parameters);
        Assert.False(line.Silent || line.VerySilent || line.SuppressMessageBoxes);
        Assert.Null(line.CopyOf);
    }

    [Theory]
    [InlineData("/CHECKSCALE=50")]
    [InlineData("/CHECKSCALE=501")]
    [InlineData("/CHECKSCALE=large")]
    [InlineData("/CHECKSCALE")]
    [InlineData("CHECKSCALE=150")]
    public void AScaleThatIsNotOne_IsPassedOver(string argument)
    {
        Assert.Null(SetupCommandLine.Parse([argument]).CheckScale);
    }

    [Fact]
    public void EverySwitchWithAValue_IsKeptForTheScript()
    {
        var line = SetupCommandLine.Parse(["/DesktopIcon=1", "/LANG=nl", "/Note=\"two words\"", "/VERYSILENT", "Notes.txt", "/Empty="]);

        Assert.Equal("1", line.Parameters["desktopicon"]);
        Assert.Equal("nl", line.Parameters["Lang"]);
        Assert.Equal("two words", line.Parameters["NOTE"]);
        Assert.Equal("", line.Parameters["Empty"]);
        Assert.Equal(4, line.Parameters.Count);
    }

    // With an installer

    [Fact]
    public void TheChoices_AskForTheInstallationTheyDescribe_AndItInstalls()
    {
        using var test = TestInstaller.Empty();
        test.CopySample("Wizard");
        using var places = new TestPlaces(test.Folder);
        Assert.Equal(PackageState.Good, InstallerPackage.Open(test.Compiled(test.Path("Wizard.iss")), out var package));
        using (package)
        {
            var language = package!.Languages.Single(each => each.Name == Dutch);
            var constants = new SetupConstants(places, language);
            var choices = new WizardChoices(package.Script, constants, UninstallEntry.Read(places, UninstallEntry.AppId(package.Script, constants)));
            choices.Tick("startup", true);
            choices.Tick("desktopicon", false);
            choices.GroupName = @"Example Works\Notes";

            var request = choices.Request(package, places, language, test.Path(@"Wizard\Output\SampleNotesWizard.exe"), parameters: null) with
            {
                Start = _ => new ProgramStart(true),
            };
            var result = Installer.Run(request, new TestEvents(), TestContext.Current.CancellationToken);

            Assert.True(result.Outcome == InstallOutcome.Installed, $"{result.Outcome} {result.Refusal} {result.Error}");
            Assert.Equal(["Open the notes now", language.Message("RunEntryExec", "charmap.exe")], result.AfterInstall.Select(program => program.Description));
            Assert.True(File.Exists(Path.Combine(places.Place("userpf"), "Sample Notes Wizard", "Help", "Index.txt")));
            Assert.True(File.Exists(Path.Combine(places.Place("userprograms"), "Example Works", "Notes", "Sample Notes.lnk")));
            Assert.False(File.Exists(Path.Combine(places.Place("userdesktop"), "Sample Notes.lnk")));

            // What the next installation starts from, and which pages it shows.
            var earlier = UninstallEntry.Read(places, UninstallEntry.AppId(package.Script, constants));
            Assert.NotNull(earlier);
            Assert.Equal(Dutch, earlier.Language);
            Assert.Equal(Dutch, SetupLanguage.Choose(package.Script, package.Languages, null, earlier.Language, 0x0409).Language.Name);
            Assert.Equal(["startup", "notes", "tips"], new WizardChoices(package.Script, constants, earlier).Tasks);
            Assert.Equal(@"Example Works\Notes", new WizardChoices(package.Script, constants, earlier).GroupName);
            Assert.Equal([WizardPage.Welcome, WizardPage.SelectTasks, WizardPage.Ready, WizardPage.Installing, WizardPage.Finished],
                WizardPages.For(package.Script, earlier));
            Assert.Equal(InstallRefusal.None, SetupStart.Refusal(package.Script));
        }
    }
}
