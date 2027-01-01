using MultifariousInstaller.Setup.Install;
using MultifariousInstaller.Setup.Messages;
using MultifariousInstaller.Setup.Package;
using MultifariousInstaller.Setup.Script;
using MultifariousInstaller.Setup.Wizard;

namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// The wizard (TDD 5.1): one window with a header, the page's controls and the buttons under them.  What each page
/// shows and checks is the setup library's (<c>setup\Wizard\</c>); this is the window.  A page's controls are made
/// when it is shown and taken away when it is left, and what was chosen is kept in a <see cref="WizardChoices"/>.
/// Between Ready to Install and Installing it looks for running programs that use the installation's files, and
/// stops at Preparing to Install to ask about the ones it finds (TDD 6.3).
/// The installation runs on a thread of its own and tells the window what it is doing with messages.  Made with the
/// Installing page alone, it is the progress window of a <c>/SILENT</c> installation (TDD 6.2).
/// </summary>
internal sealed unsafe class WizardWindow : IWindowProcedure, IInstallEvents
{
    // Sizes for a monitor at 100 %.
    private const int ClientWidth = 600, ClientHeight = 450, HeaderHeight = 68, FooterHeight = 56, Margin = 24;
    private const int ButtonWidth = 88, ButtonHeight = 28, IconSize = 32;

    private const int IdBack = 100, IdNext = 101, IdBrowse = 102, IdBox = 103, IdNoIcons = 104, IdClose = 105, IdLeave = 106, IdTask = 1000, IdRun = 2000;

    /// <summary>The installation has something new to show, asks about a file, has something to report, has ended.</summary>
    private const uint ProgressMessage = Win32.WmApp + 1, AskMessage = Win32.WmApp + 2, NoticeMessage = Win32.WmApp + 3, DoneMessage = Win32.WmApp + 4;

    private const uint Style = Win32.WsCaption | Win32.WsSysMenu | Win32.WsMinimizeBox | Win32.WsClipChildren;

    private readonly InstallerPackage package;
    private readonly ScriptModel script;
    private readonly IInstallPlaces places;
    private readonly Language language;
    private readonly PreviousInstallation? previous;
    private readonly SetupCommandLine line;
    private readonly string setupProgram;
    private readonly SetupLog log;
    private readonly SetupCode? code;
    private readonly SetupConstants constants;
    private readonly WizardTexts texts;
    private readonly WizardChoices choices;
    private readonly IReadOnlyList<WizardPage> pages;
    private readonly uint extended;
    private readonly bool fixedScale;

    /// <summary>The window has the Installing page and no other: a silent installation's progress window.</summary>
    private readonly bool alone;

    private Look look;
    private int index;
    private int defaultId;
    private nint savedFocus;
    private bool closed;

    // The frame: the header's texts and icon, and the buttons.
    private nint title, description, icon, back, next, cancel;

    // The page's controls, and the ones that are read or changed after they are made.
    private readonly List<nint> controls = [];
    private readonly List<(string Task, nint Box)> taskBoxes = [];
    private readonly List<nint> runBoxes = [];
    private nint box, browse, noIcons, status, file, progress, closeChoice;

    // Preparing to Install (TDD 6.3): what finds the running programs, what the script and the command line have
    // setup do about them, the ones found, the names the page lists, and what is chosen on it.
    private readonly IProgramCloser? programs;
    private readonly Func<ProgramToRun, ProgramStart>? start;
    private readonly ClosingChoice closing;
    private ProgramsToClose? found;
    private IReadOnlyList<string> running = [];
    private bool restarts = true, closeThem = true;

    // The installation.
    private readonly object gate = new();
    private CancellationTokenSource? cancelling;
    private bool installing;
    private InstallResult? result;
    private IReadOnlyList<ProgramToRun> afterInstall = [];
    private bool[] runTicks = [];
    private string statusText = "", fileText = "", shownStatus = "", shownFile = "";
    private double fraction;
    private bool progressWaiting;
    private FileProblem? problem;
    private string? notice;

    /// <param name="previous">The installation before this one, or null.</param>
    /// <param name="line">Setup's command line: the pages start from its choices (TDD 6.1).</param>
    /// <param name="log">The log (TDD 6.5); left out, none is kept.</param>
    /// <param name="pages">The pages to show; left out, the ones the script calls for.</param>
    /// <param name="scale">A scale in per cent to draw at whatever the monitor's, for the check pictures.</param>
    /// <param name="code">The script's <c>[Code]</c> (TDD 4.6): told of each page as it is shown, given the
    /// wizard's choices, and passed to the installation.  Left out, no code is run.</param>
    /// <param name="programs">What finds the running programs that use the installation's files, closes them and
    /// starts them again (TDD 6.3).  Left out, none is looked for.</param>
    /// <param name="start">Starts a <c>[Run]</c> program, the ones ticked on the last page too
    /// (<see cref="InstallRequest.Start"/>).  Left out, the installation's own way.</param>
    public WizardWindow(InstallerPackage package, IInstallPlaces places, Language language, PreviousInstallation? previous,
        SetupCommandLine line, string setupProgram, SetupLog? log = null, IReadOnlyList<WizardPage>? pages = null, int? scale = null,
        SetupCode? code = null, IProgramCloser? programs = null, Func<ProgramToRun, ProgramStart>? start = null)
    {
        this.start = start;
        this.package = package;
        this.places = places;
        this.language = language;
        this.previous = previous;
        this.line = line;
        this.setupProgram = setupProgram;
        this.log = log ?? SetupLog.None();
        this.code = code;
        script = package.Script;
        constants = new SetupConstants(places, language, line.Parameters);
        texts = new WizardTexts(script, language, constants);
        choices = new WizardChoices(script, constants, previous, line);
        choices.GiveTo(code, places, language, line.Parameters);
        this.programs = programs;
        closing = RunningPrograms.Choice(script.Directive("CloseApplications"), line.CloseApplications, line.ForceCloseApplications, line.RestartApplications);

        // Preparing to Install has its place before Installing, and is stopped at only when a program is found.
        this.pages = pages ?? [.. WizardPages.For(script, previous).SelectMany<WizardPage, WizardPage>(page =>
            page == WizardPage.Installing ? [WizardPage.Preparing, page] : [page])];
        alone = this.pages.Count == 1 && this.pages[0] == WizardPage.Installing;
        fixedScale = scale is not null;

        // A right-to-left language mirrors the window and everything in it.
        extended = Win32.WsExControlParent | (language.Options.RightToLeft ? Win32.WsExLayoutRtl : 0);
        look = null!;
        Window = Windows.Create(this, Windows.TopClass, texts.WindowTitle, Style, extended, Win32.CwUseDefault, 0, 200, 200, 0);
        look = new Look(scale is { } percent ? (uint)(96 * percent / 100) : Win32.GetDpiForWindow(Window), language.Options);

        Place(centre: true, 0, 0);
        Frame();
        Show(this.pages[0]);
    }

    public nint Window { get; }

    /// <summary>Setup's exit code (TDD 6.4), once the window is gone.</summary>
    public int ExitCode { get; private set; } = SetupExit.CancelledBefore;

    private WizardPage Page => pages[index];

    /// <summary>Shows the wizard and stays until it is closed.</summary>
    public int Run()
    {
        Win32.ShowWindow(Window, Win32.SwShow);
        Win32.SetForegroundWindow(Window);
        Changed();
        Windows.Run(Window);
        return ExitCode;
    }

    /// <summary>
    /// Tells the script's code which page is up (<c>CurPageChanged</c>, TDD 4.6).  The code can tick and untick
    /// tasks there, so the tasks page's boxes are set again from the choices.
    /// </summary>
    private void Changed()
    {
        if (code is null) return;

        code.PageChanged(WizardPages.CodeId(Page));
        foreach (var (task, tick) in taskBoxes) Windows.Tick(tick, choices.IsTicked(task));
    }

    /// <summary>
    /// A <c>/SILENT</c> installation's window (TDD 6.2): shows the Installing page, runs the installation it is
    /// given on a thread of its own, and stays until that has ended.  It reports nothing at the end and has no last
    /// page: whoever asked for the installation has the result.
    /// </summary>
    public InstallResult RunAlone(Func<IInstallEvents, CancellationToken, InstallResult> installation)
    {
        Win32.ShowWindow(Window, Win32.SwShow);
        Start(installation);
        Windows.Run(Window);
        return result ?? new InstallResult(InstallOutcome.Failed);
    }

    /// <summary>
    /// Shows a page as a person would meet it, for its picture (TDD 9.2): Preparing to Install with the application
    /// itself as the program found, Installing part-way, and Finished with the script's <c>postinstall</c>
    /// entries.  Nothing is looked for, closed or installed.
    /// </summary>
    public void Preview(WizardPage page)
    {
        if (page == WizardPage.Preparing)
        {
            running = [texts.AppName];
            restarts = closing.Restart;
        }

        if (page == WizardPage.Installing)
        {
            statusText = language.Message("StatusExtractFiles");
            fileText = Path.Combine(choices.AppFolder, package.Files.Count > 0 ? package.Files[0].Path : "");
            fraction = 0.45;
        }

        if (page == WizardPage.Finished)
        {
            afterInstall = [.. script.Run.Where(entry => entry.Flags.HasFlag(RunFlags.PostInstall)).Select(entry =>
            {
                var filename = constants.Expand(entry.Filename);
                var text = entry.Description is { Length: > 0 } given ? constants.Expand(given) : language.Message("RunEntryExec", Path.GetFileName(filename));
                return new ProgramToRun(filename, text, entry.Flags.HasFlag(RunFlags.NoWait));
            })];
            runTicks = [.. afterInstall.Select(_ => true)];
        }

        index = pages.ToList().IndexOf(page);
        Show(page);
        if (page != WizardPage.Installing) return;

        // Windows moves the bar forward a little at a time, and back at once: one step past, then back, puts it
        // where it belongs for the picture.
        ShowProgress();
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(fraction * 1000) + 1, 0);
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(fraction * 1000), 0);
    }

    // The window

    /// <summary>Sizes the window for the look, in the middle of its monitor or at the place given.</summary>
    private void Place(bool centre, int x, int y)
    {
        var rect = new Win32.Rect { Right = look.Px(ClientWidth), Bottom = look.Px(ClientHeight) };
        Win32.AdjustWindowRectExForDpi(&rect, Style, false, extended, Win32.GetDpiForWindow(Window));

        if (centre)
        {
            var info = new Win32.MonitorInfo { Size = (uint)sizeof(Win32.MonitorInfo) };
            if (Win32.GetMonitorInfo(Win32.MonitorFromWindow(Window, Win32.MonitorDefaultToNearest), &info))
            {
                x = info.Work.Left + Math.Max(0, (info.Work.Width - rect.Width) / 2);
                y = info.Work.Top + Math.Max(0, (info.Work.Height - rect.Height) / 2);
            }
        }

        Win32.SetWindowPos(Window, 0, x, y, rect.Width, rect.Height, Win32.SwpNoZOrder | Win32.SwpNoActivate);
    }

    /// <summary>The header's texts and icon, the line over the buttons, and the buttons.</summary>
    private void Frame()
    {
        var width = look.Px(ClientWidth);
        var margin = look.Px(Margin);
        var iconSize = look.Px(IconSize);
        var picture = Windows.Icon(iconSize);
        var textWidth = width - 2 * margin - (picture != 0 ? iconSize + look.Px(16) : 0);

        title = Windows.Control("STATIC", "", Win32.SsNoPrefix, 0, margin, look.Px(12), textWidth, look.Px(24), Window, 0, look.Heading);
        description = Windows.Control("STATIC", "", Win32.SsNoPrefix, 0, margin, look.Px(38), textWidth, look.Px(20), Window, 0, look.Text);
        icon = 0;
        if (picture != 0)
        {
            icon = Windows.Control("STATIC", "", Win32.SsIcon | Win32.SsRealSizeControl, 0, width - margin - iconSize,
                (look.Px(HeaderHeight) - iconSize) / 2, iconSize, iconSize, Window, 0, 0);
            Win32.SendMessage(icon, Win32.StmSetIcon, picture, 0);
        }

        // With a contrast theme the header has no colour of its own, so a line sets it off.
        if (look.Contrast) Windows.Control("STATIC", "", Win32.SsEtchedHorz, 0, 0, look.Px(HeaderHeight), width, 2, Window, 0, 0);

        var footer = look.Px(ClientHeight - FooterHeight);
        Windows.Control("STATIC", "", Win32.SsEtchedHorz, 0, 0, footer, width, 2, Window, 0, 0);

        var top = footer + (look.Px(FooterHeight) - look.Px(ButtonHeight)) / 2 + 1;
        var cancelWidth = ButtonRoom("ButtonCancel");
        var nextWidth = Math.Max(Math.Max(ButtonRoom("ButtonNext"), ButtonRoom("ButtonInstall")), ButtonRoom("ButtonFinish"));
        var backWidth = ButtonRoom("ButtonBack");
        var x = width - margin - cancelWidth;
        cancel = Button(language.Message("ButtonCancel"), Win32.IdCancel, x, top, cancelWidth);
        x -= look.Px(10) + nextWidth;
        next = Button(language.Message("ButtonNext"), IdNext, x, top, nextWidth);

        // Back is the first control after a page's own, and begins a group, so a page's group of choices ends
        // before it and the arrow keys stay among the choices.
        back = Button(language.Message("ButtonBack"), IdBack, x - backWidth, top, backWidth, Win32.WsGroup);

        Win32.SendMessage(Window, Win32.WmSetIcon, 1, Windows.Icon(look.Px(32)));
        Win32.SendMessage(Window, Win32.WmSetIcon, 0, Windows.Icon(look.Px(16)));
    }

    /// <summary>A button's width: the usual one, or what its text needs in this language.</summary>
    private int ButtonRoom(string message) =>
        Math.Max(look.Px(ButtonWidth), look.Measure(language.Message(message), 10000, look.Text, keys: true).Width + look.Px(28));

    private nint Button(string text, int id, int x, int y, int width, uint more = 0) =>
        Windows.Control("BUTTON", text, Win32.WsTabStop | Win32.BsPushButton | more, 0, x, y, width, look.Px(ButtonHeight), Window, id, look.Text);

    /// <summary>Takes everything out of the window and puts it back for another scale or other colours.</summary>
    private void Rebuild()
    {
        Leave();
        var child = Win32.GetWindow(Window, Win32.GwChild);
        while (child != 0)
        {
            var after = Win32.GetWindow(child, Win32.GwNext);
            Win32.DestroyWindow(child);
            child = after;
        }

        controls.Clear();
        Frame();
        Show(Page);
        if (Page == WizardPage.Installing)
        {
            shownStatus = shownFile = "";
            ShowProgress();
            if (cancelling is { IsCancellationRequested: true }) Win32.EnableWindow(cancel, false);
        }
    }

    // The pages

    private void Show(WizardPage page)
    {
        foreach (var control in controls) Win32.DestroyWindow(control);
        controls.Clear();
        taskBoxes.Clear();
        runBoxes.Clear();
        box = browse = noIcons = status = file = progress = closeChoice = 0;

        var left = look.Px(Margin);
        var top = look.Px(HeaderHeight + 18);
        var width = look.Px(ClientWidth) - 2 * left;
        var bottom = look.Px(ClientHeight - FooterHeight - 14);
        nint focus = 0;

        switch (page)
        {
            case WizardPage.Welcome:
                Header(texts.Message("WelcomeLabel1"), "");
                Label(texts.Message("WelcomeLabel2") + "\r\n\r\n" + texts.Message("ClickNext"), left, top, width);
                break;

            case WizardPage.SelectDir:
                Header(texts.Message("WizardSelectDir"), texts.Message("SelectDirDesc"));
                focus = FolderBox(left, top, width, "SelectDirLabel3", "SelectDirBrowseLabel", choices.AppFolder);
                Label(texts.SpaceNeeded(package.Files.Sum(each => each.Size)), left, bottom - look.Line, width);
                break;

            case WizardPage.SelectProgramGroup:
                Header(texts.Message("WizardSelectProgramGroup"), texts.Message("SelectStartMenuFolderDesc"));
                focus = FolderBox(left, top, width, "SelectStartMenuFolderLabel3", "SelectStartMenuFolderBrowseLabel", choices.GroupName);
                if (script.Flag("AllowNoIcons", whenNotSet: false))
                {
                    noIcons = Add("BUTTON", language.Message("NoProgramGroupCheck2"), Win32.WsTabStop | Win32.BsAutoCheckBox, 0,
                        left, bottom - look.Px(20), width, look.Px(20), IdNoIcons);
                    Windows.Tick(noIcons, choices.NoIcons);
                    NoIconsChanged();
                }

                break;

            case WizardPage.SelectTasks:
                Header(texts.Message("WizardSelectTasks"), texts.Message("SelectTasksDesc"));
                focus = TaskBoxes(left, Label(texts.Message("SelectTasksLabel2"), left, top, width) + look.Px(10), width, bottom);
                break;

            case WizardPage.Ready:
                Header(texts.Message("WizardReady"), texts.Message("ReadyLabel1"));
                var memo = choices.ReadyMemo(language);
                var under = Label(texts.Message(memo.Length > 0 ? "ReadyLabel2a" : "ReadyLabel2b"), left, top, width) + look.Px(10);
                if (memo.Length > 0)
                {
                    // A scroll bar only when the list is longer than the box.
                    var scrolls = look.Measure(memo, width - look.Px(16), look.Text).Height > bottom - under - look.Px(8);
                    Add("EDIT", memo, Win32.WsTabStop | Win32.EsMultiline | Win32.EsReadOnly | Win32.EsAutoVScroll | (scrolls ? Win32.WsVScroll : 0),
                        Win32.WsExClientEdge, left, under, width, bottom - under);
                }

                break;

            case WizardPage.Preparing:
                Header(texts.Message("WizardPreparing"), texts.Message("PreparingDesc"));

                // The two choices keep the foot of the page, and the list has what is between.
                var choiceHeight = look.Px(22);
                var listTop = Label(texts.Message(restarts ? "ApplicationsFound2" : "ApplicationsFound"), left, top, width) + look.Px(10);
                var listBottom = bottom - 2 * choiceHeight - look.Px(10);
                var names = string.Join("\r\n", running);
                var listScrolls = look.Measure(names, width - look.Px(16), look.Text).Height > listBottom - listTop - look.Px(8);
                Add("EDIT", names, Win32.WsTabStop | Win32.EsMultiline | Win32.EsReadOnly | Win32.EsAutoVScroll | (listScrolls ? Win32.WsVScroll : 0),
                    Win32.WsExClientEdge, left, listTop, width, listBottom - listTop);

                // One group of two: the arrow keys move between them, and Tab stops at the one chosen.
                closeChoice = Add("BUTTON", language.Message("CloseApplications"),
                    Win32.WsGroup | Win32.BsAutoRadioButton | (closeThem ? Win32.WsTabStop : 0), 0,
                    left, listBottom + look.Px(10), width, choiceHeight, IdClose);
                var leaveChoice = Add("BUTTON", language.Message("DontCloseApplications"),
                    Win32.BsAutoRadioButton | (closeThem ? 0 : Win32.WsTabStop), 0,
                    left, listBottom + look.Px(10) + choiceHeight, width, choiceHeight, IdLeave);
                focus = closeThem ? closeChoice : leaveChoice;
                Windows.Tick(focus, true);
                break;

            case WizardPage.Installing:
                Header(texts.Message("WizardInstalling"), texts.Message("InstallingLabel"));
                status = Add("STATIC", "", Win32.SsNoPrefix, 0, left, top, width, look.Line);
                progress = Add("msctls_progress32", "", Win32.PbsSmooth, 0, left, top + 2 * look.Line + look.Px(12), width, look.Px(18));
                file = Add("STATIC", "", Win32.SsNoPrefix | Win32.SsPathEllipsis, 0, left, top + look.Line + look.Px(4), width, look.Line);
                Win32.SendMessage(progress, Win32.PbmSetRange32, 0, 1000);
                break;

            case WizardPage.Finished:
                Header(texts.Message("FinishedHeadingLabel"), "");
                var y = Label(texts.Finished(choices.MakesGroup) + "\r\n\r\n" + texts.Message("ClickFinish"), left, top, width) + look.Px(14);
                for (var i = 0; i < afterInstall.Count; i++)
                {
                    var size = look.Measure(afterInstall[i].Description, width - look.Px(22), look.Text, keys: true);
                    var height = Math.Max(look.Px(20), size.Height + look.Px(4));
                    var style = Win32.WsTabStop | Win32.BsAutoCheckBox | (size.Height > look.Line ? Win32.BsMultiline | Win32.BsTop : 0);
                    var run = Add("BUTTON", afterInstall[i].Description, style, 0, left, y, width, height, IdRun + i);
                    Windows.Tick(run, runTicks[i]);
                    runBoxes.Add(run);
                    y += height + look.Px(4);
                }

                break;
        }

        Buttons(page);
        Order();
        Win32.RedrawWindow(Window, 0, 0, Win32.RdwInvalidate | Win32.RdwErase | Win32.RdwAllChildren);

        savedFocus = focus != 0 ? focus : page == WizardPage.Installing ? cancel : next;
        Win32.SetFocus(savedFocus);
        if (savedFocus == box) Win32.SendMessage(box, Win32.EmSetSel, 0, -1);
    }

    /// <summary>The header's title, and under it what the page asks.  A page with no question has its title in
    /// the middle of the header.</summary>
    private void Header(string heading, string question)
    {
        var margin = look.Px(Margin);
        var titleHeight = look.Measure("Ag", 10000, look.Heading).Height;
        Win32.Rect rect;
        Win32.GetClientRect(title, &rect);

        var top = question.Length > 0 ? look.Px(12) : (look.Px(HeaderHeight) - titleHeight) / 2;
        Win32.SetWindowPos(title, 0, margin, top, rect.Width, titleHeight, Win32.SwpNoZOrder | Win32.SwpNoActivate);
        Win32.SetWindowPos(description, 0, margin, look.Px(14) + titleHeight, rect.Width, look.Line, Win32.SwpNoZOrder | Win32.SwpNoActivate);
        Win32.SetWindowText(title, heading);
        Win32.SetWindowText(description, question);
        Win32.ShowWindow(description, question.Length > 0 ? Win32.SwShow : Win32.SwHide);
    }

    /// <summary>What a page's Next button is called, and which buttons it has.</summary>
    private void Buttons(WizardPage page)
    {
        var before = page is not (WizardPage.Installing or WizardPage.Finished);

        Win32.SetWindowText(next, language.Message(page switch
        {
            WizardPage.Ready => "ButtonInstall",
            WizardPage.Finished => "ButtonFinish",
            _ => "ButtonNext",
        }));
        Win32.ShowWindow(back, before && index > 0 ? Win32.SwShow : Win32.SwHide);
        Win32.ShowWindow(next, page != WizardPage.Installing ? Win32.SwShow : Win32.SwHide);
        Win32.ShowWindow(cancel, page != WizardPage.Finished ? Win32.SwShow : Win32.SwHide);

        // With /NOCANCEL an installation can't be cancelled once it has begun.
        Win32.EnableWindow(cancel, !(page == WizardPage.Installing && line.NoCancel));

        // Enter presses Next wherever the keyboard is, unless it is on another button.
        defaultId = page != WizardPage.Installing ? IdNext : 0;
        Win32.SendMessage(next, Win32.BmSetStyle, defaultId != 0 ? (nint)Win32.BsDefPushButton : (nint)Win32.BsPushButton, 1);
    }

    /// <summary>
    /// The order a screen reader reads in and Tab takes: the header's texts, the page's controls in the order they
    /// were made, then Back, Next and Cancel.
    /// </summary>
    private void Order()
    {
        nint after = Win32.HwndTop;
        foreach (var control in (IEnumerable<nint>)[title, description, .. controls, back, next, cancel])
        {
            Win32.SetWindowPos(control, after, 0, 0, 0, 0, Win32.SwpNoMove | Win32.SwpNoSize | Win32.SwpNoActivate);
            after = control;
        }
    }

    private nint Add(string className, string text, uint style, uint extendedStyle, int x, int y, int width, int height, int id = 0)
    {
        var control = Windows.Control(className, text, style, extendedStyle, x, y, width, height, Window, id, look.Text);
        controls.Add(control);
        return control;
    }

    /// <summary>A text that wraps at a width.  Gives where the text ends.</summary>
    private int Label(string text, int x, int y, int width)
    {
        var height = look.Measure(text, width, look.Text).Height;
        Add("STATIC", text, Win32.SsNoPrefix, 0, x, y, width, height);
        return y + height;
    }

    /// <summary>Two lines of text, then a box for a folder with Browse beside it.  Gives the box.</summary>
    private nint FolderBox(int left, int top, int width, string first, string second, string value)
    {
        var y = Label(texts.Message(first), left, top, width) + look.Px(10);
        y = Label(texts.Message(second), left, y, width) + look.Px(10);

        var browseWidth = ButtonRoom("ButtonWizardBrowse");
        box = Add("EDIT", value, Win32.WsTabStop | Win32.EsAutoHScroll, Win32.WsExClientEdge, left, y,
            width - browseWidth - look.Px(8), look.Px(24), IdBox);
        browse = Add("BUTTON", language.Message("ButtonWizardBrowse"), Win32.WsTabStop | Win32.BsPushButton, 0,
            left + width - browseWidth, y - look.Px(1), browseWidth, look.Px(26), IdBrowse);
        return box;
    }

    /// <summary>The tasks as tick boxes under their groups' texts, in a panel that scrolls.  Gives the first box.</summary>
    private nint TaskBoxes(int left, int top, int width, int bottom)
    {
        var panel = new ScrollPanel(Window, look, left, top, width, bottom - top);
        controls.Add(panel.Window);

        var grouped = false;
        foreach (var group in choices.TaskGroups())
        {
            // Tasks in no group, after a group, stand apart from it.
            if (group.Description is not null) panel.Label(WizardTexts.WithoutKey(group.Description));
            else if (grouped) panel.Gap();
            grouped = group.Description is not null;

            foreach (var task in group.Tasks)
            {
                var indent = group.Description is null ? 0 : look.Px(16);
                taskBoxes.Add((task.Name, panel.Check(task.Description, indent, IdTask + taskBoxes.Count, choices.IsTicked(task.Name))));
            }
        }

        panel.Done();
        return taskBoxes.Count > 0 ? taskBoxes[0].Box : 0;
    }

    private void NoIconsChanged()
    {
        var none = Windows.IsTicked(noIcons);
        Win32.EnableWindow(box, !none);
        Win32.EnableWindow(browse, !none);
    }

    /// <summary>Keeps what the page's controls hold, as it is, before they are taken away.</summary>
    private void Leave()
    {
        switch (Page)
        {
            case WizardPage.SelectDir when box != 0:
                choices.AppFolder = DestinationFolder.Tidy(Windows.Text(box));
                break;

            case WizardPage.SelectProgramGroup when box != 0:
                choices.NoIcons = noIcons != 0 && Windows.IsTicked(noIcons);

                // With no folder to be made, a box left empty keeps the name it had.
                var typed = Windows.Text(box).Trim();
                if (typed.Length > 0 || !choices.NoIcons) choices.GroupName = typed;
                break;

            case WizardPage.SelectTasks:
                foreach (var (task, tick) in taskBoxes) choices.Tick(task, Windows.IsTicked(tick));
                break;

            case WizardPage.Preparing when closeChoice != 0:
                closeThem = Windows.IsTicked(closeChoice);
                break;

            case WizardPage.Finished:
                for (var i = 0; i < runBoxes.Count; i++) runTicks[i] = Windows.IsTicked(runBoxes[i]);
                break;
        }
    }

    // Moving between pages

    private void Next()
    {
        Leave();
        switch (Page)
        {
            case WizardPage.SelectDir when !FolderIsGood():
            case WizardPage.SelectProgramGroup when !GroupIsGood():
                return;

            case WizardPage.Ready:
                Prepare();
                return;

            case WizardPage.Preparing:
                Install();
                return;

            case WizardPage.Finished:
                Finish();
                return;
        }

        index++;
        Show(Page);
        Changed();
    }

    private void Back()
    {
        if (index == 0 || installing) return;

        Leave();
        index--;
        Show(Page);
        Changed();
    }

    private bool FolderIsGood()
    {
        var folder = choices.AppFolder;
        if (DestinationFolder.Problem(texts, folder) is { } wrong)
        {
            Box(wrong, Win32.MbIconError);
            return false;
        }

        if (DestinationFolder.ExistsQuestion(texts, script, folder, previous) is { } exists && !Yes(exists, language.Message("DirExistsTitle"))) return false;

        var needed = package.Files.Sum(each => each.Size);
        return DestinationFolder.SpaceQuestion(texts, folder, needed) is not { } room || Yes(room, language.Message("DiskSpaceWarningTitle"));
    }

    private bool GroupIsGood()
    {
        if (choices.NoIcons || StartMenuFolder.Problem(texts, choices.GroupName) is not { } wrong) return true;

        Box(wrong, Win32.MbIconError);
        return false;
    }

    private void Browse()
    {
        if (Page == WizardPage.SelectDir)
        {
            // Open at the folder in the box, or the nearest one above it that is there.
            var start = DestinationFolder.Tidy(Windows.Text(box));
            while (start.Length > 3 && !Directory.Exists(start)) start = Path.GetDirectoryName(start) ?? "";

            if (FolderPicker.Pick(Window, language.Message("BrowseDialogTitle"), start) is { } chosen)
                Win32.SetWindowText(box, DestinationFolder.AfterBrowse(script, constants, chosen));
            return;
        }

        if (constants.Value("autoprograms") is not { } programs) return;
        if (FolderPicker.Pick(Window, language.Message("BrowseDialogTitle"), programs) is not { } folder) return;

        if (StartMenuFolder.AfterBrowse(programs, folder, InstallDefaults.GroupName(script, constants, null)) is { } name)
            Win32.SetWindowText(box, name);
        else
            Box(texts.Message("InvalidGroupName"), Win32.MbIconError);
    }

    // Installing

    /// <summary>
    /// Preparing to Install (TDD 6.3): the running programs that use the files the installation replaces or deletes
    /// are looked for.  With one found the wizard stops at the page, which lists them and asks whether to close
    /// them.  With none it goes straight on, and the code is told of the page all the same, and then of Installing,
    /// as an installer Inno Setup made tells it (checked 31 December 2026).
    /// </summary>
    private void Prepare()
    {
        found = RunningPrograms.Look(Asked(), closing, programs, line.LogCloseApplications, log.Line);
        var at = pages.ToList().IndexOf(WizardPage.Preparing);
        if (found is null || at < 0)
        {
            code?.PageChanged(CodePages.Preparing);
            Install();
            return;
        }

        running = found.Names;
        restarts = found.Restart;
        closeThem = true;
        index = at;
        Show(Page);
        Changed();
    }

    private void Install()
    {
        index = pages.ToList().IndexOf(WizardPage.Installing);
        Show(Page);
        Changed();

        if (found is not null) log.Line(closeThem ? "Chosen: close the programs" : "Chosen: do not close the programs");
        var request = Asked() with { Close = closeThem ? found : null };
        Start((events, cancellation) => Installer.Run(request, events, cancellation));
    }

    /// <summary>The installation the wizard's choices ask for.</summary>
    private InstallRequest Asked()
    {
        var asked = choices.Request(package, places, language, setupProgram, line.Parameters) with { Log = log.Line, Code = code };
        return start is null ? asked : asked with { Start = start };
    }

    /// <summary>Runs an installation on a thread of its own, which tells the window when it has ended.</summary>
    private void Start(Func<IInstallEvents, CancellationToken, InstallResult> installation)
    {
        cancelling = new CancellationTokenSource();
        installing = true;

        var token = cancelling.Token;
        var worker = new Thread(() =>
        {
            try
            {
                result = installation(this, token);
            }
            catch (Exception error)
            {
                // Nothing the installation doesn't deal with should get here; if something does, it is reported
                // like any other failure.
                result = new InstallResult(InstallOutcome.Failed) { Error = error.Message };
            }

            Win32.PostMessage(Window, DoneMessage, 0, 0);
        })
        {
            IsBackground = true,
        };

        // The shortcuts are made with a COM object, which wants a thread of this kind.
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    // What the installation tells and asks, on its own thread.

    void IInstallEvents.Status(string text) => Tell(() => statusText = text);

    void IInstallEvents.Writing(string path) => Tell(() => fileText = path);

    void IInstallEvents.Progress(InstallProgress report) => Tell(() => fraction = report.Fraction);

    FileAnswer IInstallEvents.Ask(FileProblem what)
    {
        problem = what;
        return (FileAnswer)Win32.SendMessage(Window, AskMessage, 0, 0);
    }

    void IInstallEvents.Notice(string message)
    {
        notice = message;
        Win32.SendMessage(Window, NoticeMessage, 0, 0);
    }

    /// <summary>Keeps the newest of what there is to show, and tells the window once that there is something.</summary>
    private void Tell(Action change)
    {
        bool tell;
        lock (gate)
        {
            change();
            tell = !progressWaiting;
            progressWaiting = true;
        }

        if (tell) Win32.PostMessage(Window, ProgressMessage, 0, 0);
    }

    private void ShowProgress()
    {
        string newStatus, newFile;
        double done;
        lock (gate)
        {
            progressWaiting = false;
            (newStatus, newFile, done) = (statusText, fileText, fraction);
        }

        if (status == 0) return;

        // A text is set only when it changed, so it doesn't flicker.
        if (newStatus != shownStatus) Win32.SetWindowText(status, shownStatus = newStatus);
        if (newFile != shownFile) Win32.SetWindowText(file, shownFile = newFile);
        Win32.SendMessage(progress, Win32.PbmSetPos, (nint)(done * 1000), 0);
    }

    /// <summary>
    /// A file that can't be written: Windows' own three buttons, as Inno Setup had them for years.  Retry tries
    /// again (and takes the read-only mark off a file that has it), Ignore leaves the file out, Abort cancels.  A
    /// running program that can't be closed is asked about with the same three.
    /// </summary>
    private FileAnswer AskAboutFile() =>
        problem is null ? FileAnswer.Cancel : SilentUi.AboutFile(Window, problem, texts.WindowTitle, language);

    private void Installed()
    {
        installing = false;
        var ended = result ?? new InstallResult(InstallOutcome.Failed);

        // A silent installation's window reports nothing: whoever asked for the installation does (TDD 6.2).
        if (alone)
        {
            Close(SetupExit.For(ended.Outcome));
            return;
        }

        switch (ended.Outcome)
        {
            case InstallOutcome.Installed:
                afterInstall = ended.AfterInstall;
                runTicks = [.. afterInstall.Select(_ => true)];
                index = pages.ToList().IndexOf(WizardPage.Finished);
                Show(Page);
                Changed();
                return;

            case InstallOutcome.Refused:
                Box(EngineTexts.CannotInstall, Win32.MbIconError);
                break;

            case InstallOutcome.Failed:
                Box(string.Join("\r\n\r\n", new[] { ended.Error, NotUndone(ended), texts.Message("SetupAborted") }.Where(part => part is { Length: > 0 })),
                    Win32.MbIconError);
                break;

            case InstallOutcome.Cancelled when ended.NotUndone.Count > 0:
                Box(NotUndone(ended)!, Win32.MbIconWarning);
                break;
        }

        Close(SetupExit.For(ended.Outcome));
    }

    private static string? NotUndone(InstallResult ended) =>
        ended.NotUndone.Count > 0 ? string.Join("\r\n", ended.NotUndone) : null;

    /// <summary>The last page's button: the window goes, and the ticked programs are started.</summary>
    private void Finish()
    {
        Win32.ShowWindow(Window, Win32.SwHide);
        for (var i = 0; i < afterInstall.Count; i++)
        {
            if (!runTicks[i])
            {
                log.Line($"Not ticked on the last page: {afterInstall[i].Filename}");
                continue;
            }

            var started = (start ?? Installer.Start)(afterInstall[i]).Started;
            log.Line(started ? $"Started from the last page: {afterInstall[i].Filename}" : $"Could not start {afterInstall[i].Filename}");
            if (!started) Box(texts.Message("ErrorExecutingProgram", afterInstall[i].Filename), Win32.MbIconWarning);
        }

        Done();
    }

    /// <summary>The end of an installation that worked: the script's code is told (<c>CurStepChanged(ssDone)</c>),
    /// and the window goes.</summary>
    private void Done()
    {
        code?.Done();
        Close(SetupExit.Installed);
    }

    // Leaving

    /// <summary>Cancel, Escape and the window's close button.</summary>
    private void Cancel()
    {
        // On the last page the installation is done: the window goes, and nothing is started.
        if (Page == WizardPage.Finished)
        {
            Done();
            return;
        }

        if (installing)
        {
            if (line.NoCancel || cancelling is null || cancelling.IsCancellationRequested) return;

            // The installation goes on while the question is up, and may end before it is answered.
            if (!Yes(texts.Message("ExitSetupMessage"), language.Message("ExitSetupTitle")) || !installing) return;

            cancelling.Cancel();
            Win32.EnableWindow(cancel, false);
            return;
        }

        if (Yes(texts.Message("ExitSetupMessage"), language.Message("ExitSetupTitle"))) Close(SetupExit.CancelledBefore);
    }

    private void Close(int exitCode)
    {
        if (closed) return;

        closed = true;
        ExitCode = exitCode;
        Win32.DestroyWindow(Window);
    }

    /// <summary>A right-to-left language's message boxes read right to left too.</summary>
    private uint Reading => language.Options.RightToLeft ? Win32.MbRtlReading | Win32.MbRight : 0;

    private void Box(string text, uint picture) => Win32.MessageBox(Window, text, texts.WindowTitle, Win32.MbOk | picture | Reading);

    private bool Yes(string question, string caption) =>
        Win32.MessageBox(Window, question, caption, Win32.MbYesNo | Win32.MbIconQuestion | Win32.MbDefaultButton2 | Reading) == Win32.IdYes;

    // Messages

    public nint? Handle(nint window, uint message, nint wParam, nint lParam)
    {
        // The first messages come while the window is being made, before there is anything to draw with.
        if (look is null) return null;

        switch (message)
        {
            case Win32.WmCommand:
                Command(Windows.LowWord(wParam), Windows.HighWord(wParam));
                return 0;

            case Win32.WmClose:
                Cancel();
                return 0;

            case Win32.WmDestroy:
                closed = true;
                Win32.PostQuitMessage(0);
                return 0;

            case Win32.WmEraseBackground:
                Win32.Rect all;
                Win32.GetClientRect(window, &all);
                var header = all;
                header.Bottom = look.Px(HeaderHeight);
                all.Top = header.Bottom;
                Win32.FillRect(wParam, &header, look.HeaderBrush);
                Win32.FillRect(wParam, &all, Win32.GetSysColorBrush(Win32.ColourWindow));
                return 1;

            case Win32.WmControlColourStatic or Win32.WmControlColourButton:
                return Colours(wParam, lParam);

            // What a dialog answers when asked which button Enter presses.
            case Win32.DmGetDefaultId:
                return defaultId != 0 ? (Win32.DcHasDefaultId << 16) | defaultId : 0;

            // A box of several lines moves the keyboard on at Tab by asking its dialog to, and this window is not
            // one: unanswered, Tab and Shift+Tab stay in the box.  It gives the control to go to, or which way.
            case Win32.WmNextDialogControl:
                var to = Windows.LowWord(lParam) != 0 ? wParam : Win32.GetNextDlgTabItem(window, Win32.GetFocus(), wParam != 0);
                if (to != 0) Win32.SetFocus(to);
                return 0;

            // The keyboard goes back to the control that had it when the window was last in front.
            case Win32.WmActivate when Windows.LowWord(wParam) == 0:
                var focus = Win32.GetFocus();
                if (focus != 0 && Win32.IsChild(window, focus)) savedFocus = focus;
                return null;

            case Win32.WmSetFocus:
                if (savedFocus != 0 && Win32.IsChild(window, savedFocus)) Win32.SetFocus(savedFocus);
                return 0;

            case Win32.WmDpiChanged when !fixedScale:
                var suggested = (Win32.Rect*)lParam;
                look.Dispose();
                look = new Look((uint)Windows.LowWord(wParam), language.Options);
                Place(centre: false, suggested->Left, suggested->Top);
                Rebuild();
                return 0;

            // A contrast theme turned on or off changes the header's colours.
            case Win32.WmSettingChange when !fixedScale && wParam == (nint)0x0043:
                var dpi = look.Dpi;
                look.Dispose();
                look = new Look(dpi, language.Options);
                Rebuild();
                return 0;

            case ProgressMessage:
                ShowProgress();
                return 0;

            case AskMessage:
                return (nint)AskAboutFile();

            case NoticeMessage:
                if (notice is not null) Box(notice, Win32.MbIconWarning);
                return 0;

            case DoneMessage:
                Installed();
                return 0;

            default:
                return null;
        }
    }

    private void Command(int id, int notification)
    {
        if (notification != Win32.BnClicked) return;

        switch (id)
        {
            case IdNext:
                Next();
                break;
            case IdBack:
                Back();
                break;
            case Win32.IdCancel:
                Cancel();
                break;
            case IdBrowse:
                Browse();
                break;
            case IdNoIcons:
                NoIconsChanged();
                break;
        }
    }

    /// <summary>The header's texts have its colours; everything else has Windows' own for a window.</summary>
    private nint Colours(nint dc, nint control)
    {
        if (control == title || control == description || (control == icon && icon != 0))
        {
            Win32.SetTextColor(dc, control == description ? look.HeaderMuted : look.HeaderText);
            Win32.SetBkColor(dc, look.HeaderBack);
            return look.HeaderBrush;
        }

        Win32.SetTextColor(dc, Win32.GetSysColor(Win32.ColourWindowText));
        Win32.SetBkColor(dc, Win32.GetSysColor(Win32.ColourWindow));
        return Win32.GetSysColorBrush(Win32.ColourWindow);
    }
}
