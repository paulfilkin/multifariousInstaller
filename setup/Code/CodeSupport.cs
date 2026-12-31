namespace MultifariousInstaller.Setup.Code;

/// <summary>The support functions (TDD 4.6), each of which <see cref="CodeRunner"/> does.</summary>
internal enum SupportId
{
    WizardSilent, WizardSelectTasks, WizardIsTaskSelected, UninstallSilent, ExpandConstant, ParamCount, ParamStr,
    Exec, ExecAsOriginalUser, MsgBox, Log, Sleep, CheckForMutexes, FileExists, DirExists, DeleteFile, DelTree,
    RegQueryStringValue, RemoveQuotes, AddBackslash, ExtractFileDir, Pos, Copy, Length, UpperCase, LowerCase, Trim,
    IntToStr, StrToIntDef,
}

/// <summary>What a support function takes.</summary>
/// <param name="ByReference">A <c>var</c> parameter: the function gives a value back through it.</param>
internal readonly record struct SupportParameter(CodeType Type, bool ByReference = false);

/// <summary>A support function: its name as Inno Setup's help has it, what it gives and what it takes.</summary>
internal sealed record SupportFunction(SupportId Id, string Name, CodeType Result, params SupportParameter[] Parameters);

/// <summary>An event: a function or procedure of a fixed name that setup or the uninstaller calls.</summary>
/// <param name="Declaration">How it must be declared, as an error shows it.</param>
internal sealed record CodeEvent(string Name, CodeType Result, CodeType? Parameter, string Declaration);

/// <summary>
/// The names <c>[Code]</c> can use without declaring them (TDD 4.6): the types, the support functions and the
/// constants they take.  They are the ones the scripts use, by their names and meanings in Inno Setup's help.  Any
/// other name is an error when an installer is compiled.  The page ids' numbers are the ones an installer Inno
/// Setup made writes to its log (checked 31 December 2026).
/// </summary>
internal static class CodeSupport
{
    private static readonly SupportParameter Text = new(CodeType.String);
    private static readonly SupportParameter Number = new(CodeType.Integer);
    private static readonly SupportParameter Truth = new(CodeType.Boolean);

    public static readonly IReadOnlyDictionary<string, CodeType> Types = new Dictionary<string, CodeType>(StringComparer.OrdinalIgnoreCase)
    {
        ["Integer"] = CodeType.Integer,
        ["LongInt"] = CodeType.Integer,
        ["Cardinal"] = CodeType.Cardinal,
        ["LongWord"] = CodeType.Cardinal,
        ["DWORD"] = CodeType.Cardinal,
        ["THandle"] = CodeType.Handle,
        ["Boolean"] = CodeType.Boolean,
        ["BOOL"] = CodeType.Bool,
        ["String"] = CodeType.String,
        ["TSetupStep"] = CodeType.SetupStep,
        ["TUninstallStep"] = CodeType.UninstallStep,
    };

    public static readonly IReadOnlyDictionary<string, SupportFunction> Functions = new SupportFunction[]
    {
        new(SupportId.WizardSilent, "WizardSilent", CodeType.Boolean),
        new(SupportId.WizardSelectTasks, "WizardSelectTasks", CodeType.None, Text),
        new(SupportId.WizardIsTaskSelected, "WizardIsTaskSelected", CodeType.Boolean, Text),
        new(SupportId.UninstallSilent, "UninstallSilent", CodeType.Boolean),
        new(SupportId.ExpandConstant, "ExpandConstant", CodeType.String, Text),
        new(SupportId.ParamCount, "ParamCount", CodeType.Integer),
        new(SupportId.ParamStr, "ParamStr", CodeType.String, Number),
        new(SupportId.Exec, "Exec", CodeType.Boolean, Text, Text, Text, Number, new(CodeType.ExecWait), new(CodeType.Integer, ByReference: true)),
        new(SupportId.ExecAsOriginalUser, "ExecAsOriginalUser", CodeType.Boolean, Text, Text, Text, Number, new(CodeType.ExecWait),
            new(CodeType.Integer, ByReference: true)),
        new(SupportId.MsgBox, "MsgBox", CodeType.Integer, Text, new(CodeType.MessageKind), Number),
        new(SupportId.Log, "Log", CodeType.None, Text),
        new(SupportId.Sleep, "Sleep", CodeType.None, Number),
        new(SupportId.CheckForMutexes, "CheckForMutexes", CodeType.Boolean, Text),
        new(SupportId.FileExists, "FileExists", CodeType.Boolean, Text),
        new(SupportId.DirExists, "DirExists", CodeType.Boolean, Text),
        new(SupportId.DeleteFile, "DeleteFile", CodeType.Boolean, Text),
        new(SupportId.DelTree, "DelTree", CodeType.Boolean, Text, Truth, Truth, Truth),
        new(SupportId.RegQueryStringValue, "RegQueryStringValue", CodeType.Boolean, Number, Text, Text, new(CodeType.String, ByReference: true)),
        new(SupportId.RemoveQuotes, "RemoveQuotes", CodeType.String, Text),
        new(SupportId.AddBackslash, "AddBackslash", CodeType.String, Text),
        new(SupportId.ExtractFileDir, "ExtractFileDir", CodeType.String, Text),
        new(SupportId.Pos, "Pos", CodeType.Integer, Text, Text),
        new(SupportId.Copy, "Copy", CodeType.String, Text, Number, Number),
        new(SupportId.Length, "Length", CodeType.Integer, Text),
        new(SupportId.UpperCase, "UpperCase", CodeType.String, Text),
        new(SupportId.LowerCase, "LowerCase", CodeType.String, Text),
        new(SupportId.Trim, "Trim", CodeType.String, Text),
        new(SupportId.IntToStr, "IntToStr", CodeType.String, Number),
        new(SupportId.StrToIntDef, "StrToIntDef", CodeType.Integer, Text, Number),
    }.ToDictionary(function => function.Name, StringComparer.OrdinalIgnoreCase);

    // The numbers of the constants the code hands on to Windows are Windows' own.
    public const long RootCurrentUser = 0x80000001, RootLocalMachine = 0x80000002;
    public const long ShowHidden = 0, ShowNormal = 1;
    public const long NoWait = 0, WaitUntilTerminated = 1;
    public const long Confirmation = 1;
    public const long YesNo = 4, DefaultButton2 = 0x100, Yes = 6;

    public const long StepInstall = 1, StepPostInstall = 2, StepDone = 3;
    public const long UninstallStepMutexCheck = 0, UninstallStepUninstall = 1, UninstallStepPostUninstall = 2, UninstallStepDone = 3;

    public const long PageWelcome = 1, PageSelectDir = 6, PageSelectProgramGroup = 8, PageSelectTasks = 9, PageReady = 10,
        PagePreparing = 11, PageInstalling = 12, PageFinished = 14;

    public static readonly IReadOnlyDictionary<string, (CodeType Type, long Value)> Constants =
        new Dictionary<string, (CodeType, long)>(StringComparer.OrdinalIgnoreCase)
        {
            ["True"] = (CodeType.Boolean, 1),
            ["False"] = (CodeType.Boolean, 0),

            ["wpWelcome"] = (CodeType.Integer, PageWelcome),
            ["wpLicense"] = (CodeType.Integer, 2),
            ["wpPassword"] = (CodeType.Integer, 3),
            ["wpInfoBefore"] = (CodeType.Integer, 4),
            ["wpUserInfo"] = (CodeType.Integer, 5),
            ["wpSelectDir"] = (CodeType.Integer, PageSelectDir),
            ["wpSelectComponents"] = (CodeType.Integer, 7),
            ["wpSelectProgramGroup"] = (CodeType.Integer, PageSelectProgramGroup),
            ["wpSelectTasks"] = (CodeType.Integer, PageSelectTasks),
            ["wpReady"] = (CodeType.Integer, PageReady),
            ["wpPreparing"] = (CodeType.Integer, PagePreparing),
            ["wpInstalling"] = (CodeType.Integer, PageInstalling),
            ["wpInfoAfter"] = (CodeType.Integer, 13),
            ["wpFinished"] = (CodeType.Integer, PageFinished),

            ["ssInstall"] = (CodeType.SetupStep, StepInstall),
            ["ssPostInstall"] = (CodeType.SetupStep, StepPostInstall),
            ["ssDone"] = (CodeType.SetupStep, StepDone),
            ["usUninstall"] = (CodeType.UninstallStep, UninstallStepUninstall),
            ["usPostUninstall"] = (CodeType.UninstallStep, UninstallStepPostUninstall),

            ["ewNoWait"] = (CodeType.ExecWait, NoWait),
            ["ewWaitUntilTerminated"] = (CodeType.ExecWait, WaitUntilTerminated),
            ["SW_HIDE"] = (CodeType.Integer, ShowHidden),
            ["SW_SHOWNORMAL"] = (CodeType.Integer, ShowNormal),

            ["mbConfirmation"] = (CodeType.MessageKind, Confirmation),
            ["MB_YESNO"] = (CodeType.Integer, YesNo),
            ["MB_DEFBUTTON2"] = (CodeType.Integer, DefaultButton2),
            ["IDYES"] = (CodeType.Integer, Yes),

            ["HKCU"] = (CodeType.Cardinal, RootCurrentUser),
            ["HKLM"] = (CodeType.Cardinal, RootLocalMachine),
        };

    public const string InitializeSetup = "InitializeSetup", DeinitializeSetup = "DeinitializeSetup", CurStepChanged = "CurStepChanged",
        CurPageChanged = "CurPageChanged", InitializeUninstall = "InitializeUninstall", CurUninstallStepChanged = "CurUninstallStepChanged";

    /// <summary>The events setup and the uninstaller call.</summary>
    public static readonly IReadOnlyDictionary<string, CodeEvent> Events = new CodeEvent[]
    {
        new(InitializeSetup, CodeType.Boolean, null, "function InitializeSetup: Boolean;"),
        new(DeinitializeSetup, CodeType.None, null, "procedure DeinitializeSetup;"),
        new(CurStepChanged, CodeType.None, CodeType.SetupStep, "procedure CurStepChanged(CurStep: TSetupStep);"),
        new(CurPageChanged, CodeType.None, CodeType.Integer, "procedure CurPageChanged(CurPageID: Integer);"),
        new(InitializeUninstall, CodeType.Boolean, null, "function InitializeUninstall: Boolean;"),
        new(CurUninstallStepChanged, CodeType.None, CodeType.UninstallStep, "procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);"),
    }.ToDictionary(each => each.Name, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The other events Inno Setup's help lists (Pascal Scripting: Event Functions).  An installer Inno Setup made
    /// would call a function of one of these names, and nothing here does, so having one is an error.
    /// </summary>
    public static readonly IReadOnlySet<string> OtherEvents = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "InitializeWizard", "CurInstallProgressChanged", "NextButtonClick", "BackButtonClick", "CancelButtonClick",
        "ShouldSkipPage", "CheckPassword", "NeedRestart", "UpdateReadyMemo", "RegisterPreviousData", "CheckSerial",
        "GetCustomSetupExitCode", "PrepareToInstall", "RegisterExtraCloseApplicationsResources",
        "DeinitializeUninstall", "InitializeUninstallProgressForm", "UninstallNeedRestart",
    };
}
