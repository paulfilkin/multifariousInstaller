using MultifariousInstaller.Setup.Code;

namespace MultifariousInstaller.Tests;

/// <summary>What a script's code has of setup, as a test has it: nothing of the computer's, and everything the
/// code asked for kept.</summary>
internal sealed class TestCodeHost : ICodeHost
{
    public bool Uninstalling { get; set; }

    public bool Silent { get; set; }

    public bool HasWizard { get; set; } = true;

    public string Program { get; set; } = @"C:\Downloads\SampleNotesSetup.exe";

    public IReadOnlyList<string> Arguments { get; set; } = [];

    public List<string> Selected { get; } = [];

    public HashSet<string> Ticked { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Logged { get; } = [];

    public List<(string Text, int Buttons)> Boxes { get; } = [];

    /// <summary>Windows' number for the button a message box is answered with: Yes, left alone.</summary>
    public int Answer { get; set; } = 6;

    public List<string> Executed { get; } = [];

    /// <summary>Whether a program "starts", and the code it gives.</summary>
    public Func<string, (bool Started, int Code)> Runs { get; set; } = _ => (true, 0);

    public List<int> Slept { get; } = [];

    public HashSet<string> Mutexes { get; } = [];

    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Folders { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Deleted { get; } = [];

    public Dictionary<string, string> Registry { get; } = new(StringComparer.OrdinalIgnoreCase);

    public void SelectTasks(string tasks) => Selected.Add(tasks);

    public bool IsTaskSelected(string tasks) => Ticked.Contains(tasks);

    /// <summary>The constants a test's code asks for: <c>{app}</c>, and <c>{{</c>.  Any other has no value.</summary>
    public string Expand(string text)
    {
        var filled = text.Replace("{app}", @"C:\Notes").Replace("{{", "\u0001");
        if (filled.Contains('{')) throw new InvalidOperationException("It has a constant with no value.");
        return filled.Replace("\u0001", "{");
    }

    public bool Exec(string file, string parameters, string folder, int show, bool wait, out int code)
    {
        Executed.Add($"{file}|{parameters}|{folder}|{show}|{(wait ? "wait" : "nowait")}");
        (var started, code) = Runs(file);
        return started;
    }

    /// <summary>The programs asked for with <c>ExecAsOriginalUser</c>, which are among <see cref="Executed"/> too.</summary>
    public List<string> AsOriginalUser { get; } = [];

    public bool ExecAsOriginalUser(string file, string parameters, string folder, int show, bool wait, out int code)
    {
        AsOriginalUser.Add(file);
        return Exec(file, parameters, folder, show, wait, out code);
    }

    public int MessageBox(string text, int buttons)
    {
        Boxes.Add((text, buttons));
        return Answer;
    }

    public void Log(string text) => Logged.Add(text);

    public void Sleep(int milliseconds) => Slept.Add(milliseconds);

    public bool MutexExists(string name) => Mutexes.Contains(name);

    public bool FileExists(string path) => Files.Contains(path);

    public bool DirExists(string path) => Folders.Contains(path);

    public bool DeleteFile(string path)
    {
        Deleted.Add(path);
        return Files.Remove(path);
    }

    public bool DelTree(string path, bool isFolder, bool files, bool folders)
    {
        Deleted.Add($"{path}|{isFolder}|{files}|{folders}");
        return Folders.Remove(path);
    }

    public bool QueryRegistryString(RegistryRoot root, string key, string name, out string value) =>
        Registry.TryGetValue($@"{root}\{key}\{name}", out value!);
}

/// <summary>
/// The Pascal subset (TDD 4.6): each construct, each support function as an installer Inno Setup made has it
/// (checked 31 December 2026), each compile error, the imports, and what stops code that goes wrong while it runs.
/// </summary>
public class CodeTests
{
    internal static List<SourceLine> Lines(string code) =>
        [.. code.ReplaceLineEndings("\n").Split('\n').Select((text, index) => new SourceLine(new Origin(TestScript.Main, index + 1), text))];

    /// <summary>Code that must read without an error, ready to run, and what it has of setup.</summary>
    internal static (CodeRunner Runner, TestCodeHost Host) Code(string code)
    {
        var read = ScriptCode.Read(Lines(code));
        Assert.True(read.Program is not null, string.Join(Environment.NewLine, read.Errors));

        var host = new TestCodeHost();
        return (new CodeRunner(read.Program!, host), host);
    }

    /// <summary>The errors of code that must have at least one, each as its id and line.</summary>
    private static List<string> Errors(string code, string run = "")
    {
        var entries = run.Length == 0 ? [] : TestScript.Read(Setup + "[Run]\r\n" + run).Script?.Run ?? [];
        var read = ScriptCode.Read(Lines(code), entries);
        Assert.Null(read.Program);
        return [.. read.Errors.Select(error => $"{error.Id} line {error.Origin.Line}")];
    }

    private const string Setup = "[Setup]\r\nAppName=Sample Notes\r\nAppVersion=1\r\nDefaultDirName={autopf}\\Sample Notes\r\n\r\n";

    /// <summary>What a procedure <c>Go</c> logs, with the declarations and the statements given.</summary>
    private static List<string> Logged(string statements, string declarations = "", string locals = "")
    {
        var (runner, host) = Code($"{declarations}\nprocedure Go;\n{locals}\nbegin\n{statements}\nend;");
        runner.CallProcedure("Go");
        return host.Logged;
    }

    /// <summary>A string expression's value.</summary>
    private static string Text(string expression, string declarations = "") =>
        Assert.Single(Logged($"Log({expression});", declarations));

    /// <summary>A whole number expression's value, as 32 bits with a sign.</summary>
    private static string Number(string expression, string declarations = "") => Text($"IntToStr({expression})", declarations);

    private static bool Truth(string expression, string declarations = "")
    {
        var (runner, _) = Code($"{declarations}\nfunction Go: Boolean;\nbegin\n  Result := {expression};\nend;");
        return runner.CallFunction("Go");
    }

    private static CodeFailure Failure(string code, Action<TestCodeHost>? prepare = null)
    {
        var (runner, host) = Code(code);
        prepare?.Invoke(host);
        return Assert.Throws<CodeFailure>(() => runner.CallProcedure("Go"));
    }

    // Numbers

    [Theory]
    [InlineData("1 + 2 * 3", "7")]
    [InlineData("(1 + 2) * 3", "9")]
    [InlineData("10 - 2 - 3", "5")]
    [InlineData("2 * 3 mod 4", "2")]
    [InlineData("7 div 2", "3")]
    [InlineData("-7 div 2", "-3")]
    [InlineData("7 mod 2", "1")]
    [InlineData("-7 mod 2", "-1")]
    [InlineData("-(3)", "-3")]
    [InlineData("+4", "4")]
    [InlineData("$10", "16")]
    [InlineData("$ff", "255")]
    [InlineData("$FF and $0F", "15")]
    [InlineData("6 and 3", "2")]
    [InlineData("6 or 3", "7")]
    [InlineData("not 0", "-1")]
    [InlineData("not 5", "-6")]
    [InlineData("2147483647 + 1", "-2147483648")]
    [InlineData("$FFFFFFFF", "-1")]
    [InlineData("$0002 or $0100", "258")]
    public void ANumber_IsWorkedOutAsInnoSetupWorksItOut(string expression, string expected)
    {
        Assert.Equal(expected, Number(expression));
    }

    [Fact]
    public void AVariablesNumber_KeepsItsTypesWidth()
    {
        var logged = Logged("""
            Whole := 2147483647;
            Whole := Whole + 1;
            Unsigned := $FFFFFFFF;
            Log(IntToStr(Whole));
            if Unsigned > 0 then Log('above zero');
            if Unsigned + 1 = 0 then Log('wraps');
            """, locals: "var Whole: Integer; Unsigned: Cardinal;");

        Assert.Equal(["-2147483648", "above zero", "wraps"], logged);
    }

    // Strings

    [Theory]
    [InlineData("'a' + 'b'", "ab")]
    [InlineData("'it''s'", "it's")]
    [InlineData("''", "")]
    [InlineData("#65#66", "AB")]
    [InlineData("#$41", "A")]
    [InlineData("'a'#13#10'b'", "a\r\nb")]
    [InlineData("'one' + #13#10#13#10 + 'two'", "one\r\n\r\ntwo")]
    [InlineData("'{' + 'app}'", "{app}")]
    public void AString_IsReadAndJoined(string expression, string expected)
    {
        Assert.Equal(expected, Text(expression));
    }

    // Comparisons and Booleans

    [Theory]
    [InlineData("1 < 2", true)]
    [InlineData("2 <= 2", true)]
    [InlineData("3 > 4", false)]
    [InlineData("3 >= 4", false)]
    [InlineData("1 <> 2", true)]
    [InlineData("1 = 1", true)]
    [InlineData("-1 < 0", true)]
    [InlineData("A = 'ab'", true)]
    [InlineData("A = 'AB'", false)]
    [InlineData("A <> 'AB'", true)]
    [InlineData("'Bb' < A", true)]
    [InlineData("A < 'abc'", true)]
    [InlineData("A > 'b'", false)]
    [InlineData("True and False", false)]
    [InlineData("True or False", true)]
    [InlineData("not True", false)]
    [InlineData("not (1 = 2)", true)]
    [InlineData("(1 = 1) and (2 = 2)", true)]
    [InlineData("(1 = 1) = (2 = 3)", false)]
    [InlineData("True <> False", true)]
    public void AComparison_IsByNumber_OrByTheStringsCharacters_CaseAndAll(string expression, bool expected)
    {
        // Two string literals can't be compared in an installer Inno Setup made, so one side is a constant.
        Assert.Equal(expected, Truth(expression, "const A = 'ab';"));
    }

    [Fact]
    public void AndAndOr_StopAtTheSideThatSettlesThem()
    {
        var logged = Logged("""
            if False and Told('first') then Log('no');
            if True or Told('second') then Log('yes');
            if True and Told('third') then Log('both');
            if (Zero <> 0) and (10 div Zero > 1) then Log('no');
            """, "function Told(What: String): Boolean;\nbegin\n  Log(What);\n  Result := True;\nend;", "var Zero: Integer;");

        Assert.Equal(["yes", "third", "both"], logged);
    }

    // Statements

    [Fact]
    public void If_TakesOneWay_AndAnElseBelongsToTheNearestIf()
    {
        var logged = Logged("""
            if 1 = 1 then Log('one') else Log('not one');
            if 1 = 2 then Log('two') else Log('not two');
            if 1 = 1 then
              if 1 = 2 then Log('inner') else Log('inner else');
            if 1 = 2 then
            begin
              Log('never');
            end
            else if 2 = 2 then
              Log('else if')
            else
              Log('last');
            """);

        Assert.Equal(["one", "not two", "inner else", "else if"], logged);
    }

    [Fact]
    public void For_CountsUp_WorksItsEndsOutOnce_AndIsLeftWithBreak()
    {
        var logged = Logged("""
            Last := 3;
            for I := 1 to Last do
            begin
              Last := 10;
              Log(IntToStr(I));
            end;
            for I := 5 to 4 do Log('never');
            for I := 1 to 100 do
            begin
              if I = 3 then Break;
              Log('turn ' + IntToStr(I));
            end;
            Log('left at ' + IntToStr(I));
            for I := 1 to 2 do
              for J := 1 to 5 do
              begin
                if J = 2 then Break;
                Log(IntToStr(I) + '.' + IntToStr(J));
              end;
            """, locals: "var I, J, Last: Integer;");

        Assert.Equal(["1", "2", "3", "turn 1", "turn 2", "left at 3", "1.1", "2.1"], logged);
    }

    [Fact]
    public void WhileAndRepeat_GoRoundUntilTheirConditions_AndAreLeftWithBreak()
    {
        var logged = Logged("""
            while I < 3 do
              I := I + 1;
            Log(IntToStr(I));
            while True do
            begin
              I := I + 1;
              if I > 5 then Break;
            end;
            Log(IntToStr(I));
            repeat
              I := I + 10;
              Log('once');
            until True;
            repeat
              I := I + 1;
              if I = 18 then Break;
            until I > 100;
            Log(IntToStr(I));
            """, locals: "var I: Integer;");

        Assert.Equal(["3", "6", "once", "18"], logged);
    }

    [Fact]
    public void Exit_LeavesTheFunction_WithTheResultItHas()
    {
        var logged = Logged("""
            Log(Size(1));
            Log(Size(50));
            Quiet;
            """, """
            function Size(Count: Integer): String;
            begin
              Result := 'small';
              if Count < 10 then
                Exit;
              Result := 'large';
            end;

            procedure Quiet;
            var
              I: Integer;
            begin
              for I := 1 to 3 do
              begin
                if I = 2 then Exit;
                Log('before');
              end;
              Log('never');
            end;
            """);

        Assert.Equal(["small", "large", "before"], logged);
    }

    [Fact]
    public void AVariable_StartsEmpty_AndAGlobalOneKeepsItsValueBetweenCalls()
    {
        var (runner, host) = Code("""
            var
              Count: Integer;
              Name: String;
              Seen: Boolean;

            procedure Go;
            var
              Local: Integer;
              Text: String;
              Flag: Boolean;
            begin
              if (Local = 0) and (Text = '') and not Flag then Log('locals empty');
              Local := 5;
              Count := Count + 1;
              Name := Name + 'x';
              Log(IntToStr(Count) + ' ' + Name);
              if Seen then Log('seen');
              Seen := True;
            end;
            """);

        runner.CallProcedure("Go");
        runner.CallProcedure("Go");

        Assert.Equal(["locals empty", "1 x", "locals empty", "2 xx", "seen"], host.Logged);
    }

    [Fact]
    public void AVarParameter_IsTheCallersVariable_AndAnotherIsACopy()
    {
        var logged = Logged("""
            A := 1;
            B := 1;
            Change(A, B);
            Log(IntToStr(A) + ' ' + IntToStr(B));
            Name := 'a';
            Twice(Name);
            Twice(Name);
            Log(Name);
            """, """
            procedure Change(var First: Integer; Second: Integer);
            begin
              First := First + 10;
              Second := Second + 10;
            end;

            procedure Twice(var Text: String);
            begin
              Text := Text + Text;
            end;
            """, "var A, B: Integer; Name: String;");

        Assert.Equal(["11 1", "aaaa"], logged);
    }

    [Fact]
    public void AFunction_CallsItself_AndIsCalledWithOrWithoutBrackets_AsAStatementToo()
    {
        var logged = Logged("""
            Log(IntToStr(Factorial(5)));
            if Ready then Log('ready');
            if Ready() then Log('ready()');
            Ready;
            Ready();
            Note;
            Note();
            """, """
            function Factorial(Number: Integer): Integer;
            begin
              if Number <= 1 then
                Result := 1
              else
                Result := Number * Factorial(Number - 1);
            end;

            function Ready: Boolean;
            begin
              Log('asked');
              Result := True;
            end;

            procedure Note;
            begin
              Log('noted');
            end;
            """);

        Assert.Equal(["120", "asked", "ready", "asked", "ready()", "asked", "asked", "noted", "noted"], logged);
    }

    [Fact]
    public void Names_AreTheSameInAnyCase_AndCommentsOfEveryKindArePassedOver()
    {
        var logged = Logged("""
            COUNT := limit + 1; // to the end of the line
            { in braces } LOG(inttostr(count)); (* in brackets
            and over a line *) log('it''s { not a comment }');
            IF count = 4 THEN BEGIN Log('upper'); END;;
            """, "CONST Limit = 3;", "VAR Count: INTEGER;");

        Assert.Equal(["4", "it's { not a comment }", "upper"], logged);
    }

    [Fact]
    public void AConstant_IsWorkedOutFromNumbersStringsAndOtherConstants()
    {
        var logged = Logged("""
            Log(IntToStr(Both));
            Log(Title + IntToStr(Wide));
            if Yes then Log('yes');
            """, """
            const
              Flag = $0002;
              Both = Flag or $0100;
              Name = 'Sample';
              Title = Name + ' Notes' + #32;
              Wide = (2 + 3) * 4;
              Yes = Wide > 10;
            """);

        Assert.Equal(["258", "Sample Notes 20", "yes"], logged);
    }

    // The support functions for strings and numbers

    [Theory]
    [InlineData("Copy('abcdef', 2, 3)", "bcd")]
    [InlineData("Copy('abcdef', 5, 10)", "ef")]
    [InlineData("Copy('abcdef', 0, 2)", "ab")]
    [InlineData("Copy('abcdef', 7, 2)", "")]
    [InlineData("Copy('abcdef', 2, -1)", "")]
    [InlineData("Copy('abcdef', 2, 0)", "")]
    [InlineData("UpperCase('Notes é')", "NOTES é")]
    [InlineData("LowerCase('Notes É')", "notes É")]
    [InlineData("'[' + Trim('  a b  ') + ']'", "[a b]")]
    [InlineData("'[' + Trim(#13#10#9' a '#13#10) + ']'", "[a]")]
    [InlineData("'[' + Trim('   ') + ']'", "[]")]
    [InlineData("RemoveQuotes('\"a b\"')", "a b")]
    [InlineData("RemoveQuotes('\"a')", "a")]
    [InlineData("RemoveQuotes('a\"')", "a")]
    [InlineData("RemoveQuotes('a\"b\"c')", "a\"b\"c")]
    [InlineData("'[' + RemoveQuotes('\"\"') + ']'", "[]")]
    [InlineData("AddBackslash('C:\\a')", "C:\\a\\")]
    [InlineData("AddBackslash('C:\\a\\')", "C:\\a\\")]
    [InlineData("'[' + AddBackslash('') + ']'", "[]")]
    [InlineData("AddBackslash('C:')", "C:\\")]
    [InlineData("ExtractFileDir('C:\\a\\b.txt')", "C:\\a")]
    [InlineData("ExtractFileDir('C:\\b.txt')", "C:\\")]
    [InlineData("ExtractFileDir('C:\\a\\')", "C:\\a")]
    [InlineData("'[' + ExtractFileDir('b.txt') + ']'", "[]")]
    [InlineData("'[' + ExtractFileDir('') + ']'", "[]")]
    [InlineData("IntToStr(-12)", "-12")]
    public void AStringFunction_GivesWhatInnoSetupsGives(string expression, string expected)
    {
        Assert.Equal(expected, Text(expression));
    }

    [Theory]
    [InlineData("Pos('cd', 'abcdef')", "3")]
    [InlineData("Pos('CD', 'abcdef')", "0")]
    [InlineData("Pos('', 'abcdef')", "0")]
    [InlineData("Pos('a', '')", "0")]
    [InlineData("Length('abc')", "3")]
    [InlineData("Length('')", "0")]
    [InlineData("StrToIntDef('12', 7)", "12")]
    [InlineData("StrToIntDef('x', 7)", "7")]
    [InlineData("StrToIntDef(' 12 ', 7)", "7")]
    [InlineData("StrToIntDef('$10', 7)", "16")]
    [InlineData("StrToIntDef('-3', 7)", "-3")]
    [InlineData("StrToIntDef('', 7)", "7")]
    [InlineData("StrToIntDef('99999999999', 7)", "7")]
    public void ANumberFunction_GivesWhatInnoSetupsGives(string expression, string expected)
    {
        Assert.Equal(expected, Number(expression));
    }

    // What the code has of setup

    [Fact]
    public void WizardSilentAndUninstallSilent_AreSetupsAndTheUninstallersOwn()
    {
        var (setup, setupHost) = Code("function Go: Boolean;\nbegin\n  Result := WizardSilent;\nend;");
        Assert.False(setup.CallFunction("Go"));
        setupHost.Silent = true;
        Assert.True(setup.CallFunction("Go"));

        var (uninstall, uninstallHost) = Code("function Go: Boolean;\nbegin\n  Result := UninstallSilent;\nend;");
        uninstallHost.Uninstalling = true;
        Assert.False(uninstall.CallFunction("Go"));
        uninstallHost.Silent = true;
        Assert.True(uninstall.CallFunction("Go"));

        // Each in the other's program stops the code.
        setupHost.Uninstalling = true;
        Assert.Contains("WizardSilent can't be called in the uninstaller", Assert.Throws<CodeFailure>(() => setup.CallFunction("Go")).Message);
        uninstallHost.Uninstalling = false;
        Assert.Contains("UninstallSilent can't be called in setup", Assert.Throws<CodeFailure>(() => uninstall.CallFunction("Go")).Message);
    }

    [Fact]
    public void TheTaskFunctions_GoToTheWizard_AndStopTheCodeWhereThereIsNone()
    {
        const string code = "procedure Go;\nbegin\n  WizardSelectTasks('tips,!desktopicon');\n  if WizardIsTaskSelected('tips') then Log('tips');\n  if not WizardIsTaskSelected('startup') then Log('no startup');\nend;";
        var (runner, host) = Code(code);
        host.Ticked.Add("tips");

        runner.CallProcedure("Go");

        Assert.Equal(["tips,!desktopicon"], host.Selected);
        Assert.Equal(["tips", "no startup"], host.Logged);

        Assert.Contains("the wizard is not there until InitializeSetup has ended", Failure(code, each => each.HasWizard = false).Message);
        Assert.Contains("can't be called in the uninstaller", Failure(code, each => each.Uninstalling = true).Message);
    }

    [Fact]
    public void ExpandConstant_GivesATextItsConstants_AndStopsTheCodeForOneWithNoValue()
    {
        Assert.Equal(@"C:\Notes\Data {x}", Text(@"ExpandConstant('{app}\Data {{x}')"));
        Assert.Equal(@"C:\Notes\Notes.txt", Text(@"ExpandConstant('{' + Name + '}\Notes.txt')", "const Name = 'app';"));

        // A constant made at run time is not checked when the script is compiled.
        var failure = Failure("procedure Go;\nvar\n  Name: String;\nbegin\n  Name := 'nosuch';\n  Log(ExpandConstant('{' + Name + '}'));\nend;");
        Assert.Equal(6, failure.At.Line);
        Assert.StartsWith("ExpandConstant could not give '{nosuch}' its values.", failure.Message);
        Assert.Equal("An error in the script's [Code], Sample.iss line 6: " + failure.Message, failure.Report);
    }

    [Fact]
    public void ParamCountAndParamStr_AreSetupsCommandLine()
    {
        var (runner, host) = Code("procedure Go;\nbegin\n  Log(IntToStr(ParamCount) + '|' + ParamStr(0) + '|' + ParamStr(1) + '|' + ParamStr(2) + '|' + ParamStr(3) + '|' + ParamStr(-1));\nend;");
        host.Arguments = ["/VERYSILENT", "/DIR=C:\\Notes"];

        runner.CallProcedure("Go");

        Assert.Equal([@"2|C:\Downloads\SampleNotesSetup.exe|/VERYSILENT|/DIR=C:\Notes||"], host.Logged);
    }

    [Fact]
    public void Exec_StartsAProgram_AndGivesItsExitCodeInTheVariable()
    {
        var (runner, host) = Code("""
            procedure Go;
            var
              ExitCode: Integer;
            begin
              if Exec('C:\Notes\Tool.exe', '/quiet', 'C:\Notes', SW_HIDE, ewWaitUntilTerminated, ExitCode) then Log('waited ' + IntToStr(ExitCode));
              if Exec('C:\Notes\Notes.exe', '', '', SW_SHOWNORMAL, ewNoWait, ExitCode) then Log('not waited ' + IntToStr(ExitCode));
              if not ExecAsOriginalUser('C:\Notes\None.exe', '', '', SW_SHOWNORMAL, ewWaitUntilTerminated, ExitCode) then Log('not started ' + IntToStr(ExitCode));
            end;
            """);
        host.Runs = file => file.EndsWith("None.exe") ? (false, 2) : (true, 3);

        runner.CallProcedure("Go");

        // A program that isn't waited for has Windows' number for one still running.
        Assert.Equal(["waited 3", "not waited 259", "not started 2"], host.Logged);
        Assert.Equal([@"C:\Notes\Tool.exe|/quiet|C:\Notes|0|wait", @"C:\Notes\Notes.exe|||1|nowait", @"C:\Notes\None.exe|||1|wait"], host.Executed);
    }

    [Fact]
    public void MsgBox_AsksWithItsButtons_AndGivesTheOnePressed()
    {
        const string code = "procedure Go;\nbegin\n  if MsgBox('Remove them?' + #13#10 + 'All of them.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES then Log('yes') else Log('no');\nend;";
        var (runner, host) = Code(code);

        runner.CallProcedure("Go");
        host.Answer = 7;
        runner.CallProcedure("Go");

        Assert.Equal(["yes", "no"], host.Logged);
        Assert.Equal(("Remove them?\r\nAll of them.", 0x104), host.Boxes[0]);
    }

    [Fact]
    public void LogSleepAndCheckForMutexes_GoToSetup()
    {
        var (runner, host) = Code("""
            procedure Go;
            begin
              Log('a line');
              Sleep(100);
              Sleep(-5);
              if CheckForMutexes('One') then Log('one');
              if CheckForMutexes('None, Two') then Log('one of two');
              if not CheckForMutexes('None,Other') then Log('neither');
              if not CheckForMutexes('') then Log('no name');
            end;
            """);
        host.Mutexes.UnionWith(["One", "Two"]);

        runner.CallProcedure("Go");

        Assert.Equal(["a line", "one", "one of two", "neither", "no name"], host.Logged);
        Assert.Equal([100, 0], host.Slept);
    }

    [Fact]
    public void TheFileFunctions_GoToSetup_WithWhatTheyWereGiven()
    {
        var (runner, host) = Code("""
            procedure Go;
            begin
              if FileExists('C:\Notes\A.txt') and not FileExists('C:\Notes') then Log('file');
              if DirExists('C:\Notes') and not DirExists('C:\Notes\A.txt') then Log('folder');
              if DeleteFile('C:\Notes\A.txt') and not DeleteFile('C:\Notes\A.txt') then Log('deleted once');
              if DelTree('C:\Notes', True, True, False) and not DelTree('C:\Notes\*.tmp', False, True, False) then Log('tree');
            end;
            """);
        host.Files.Add(@"C:\Notes\A.txt");
        host.Folders.Add(@"C:\Notes");

        runner.CallProcedure("Go");

        Assert.Equal(["file", "folder", "deleted once", "tree"], host.Logged);
        Assert.Equal([@"C:\Notes\A.txt", @"C:\Notes\A.txt", @"C:\Notes|True|True|False", @"C:\Notes\*.tmp|False|True|False"], host.Deleted);
    }

    [Fact]
    public void RegQueryStringValue_FillsTheVariable_AndLeavesItAloneWhenThereIsNoString()
    {
        var (runner, host) = Code("""
            procedure Go;
            var
              Folder: String;
            begin
              Folder := 'as it was';
              if not RegQueryStringValue(HKCU, 'Software\Sample', 'None', Folder) then Log(Folder);
              if RegQueryStringValue(HKCU, 'Software\Sample', 'Folder', Folder) then Log(Folder);
              if RegQueryStringValue(HKLM, 'Software\Sample', 'Folder', Folder) then Log(Folder);
              if not RegQueryStringValue(5, 'Software\Sample', 'Folder', Folder) then Log('no such root');
            end;
            """);
        host.Registry[@"Hkcu\Software\Sample\Folder"] = @"C:\Mine";
        host.Registry[@"Hklm\Software\Sample\Folder"] = @"C:\Everyone";

        runner.CallProcedure("Go");

        Assert.Equal(["as it was", @"C:\Mine", @"C:\Everyone", "no such root"], host.Logged);
    }

    // Imports

    private const string Imports = """
        function TextLength(Text: String): Integer; external 'lstrlenW@kernel32.dll stdcall';
        function Scaled(Number, Numerator, Denominator: Integer): Integer; external 'MulDiv@kernel32.dll stdcall';
        function ThisProcess: DWORD; external 'GetCurrentProcessId@kernel32.dll stdcall';
        function Shown(Window: THandle): BOOL; external 'IsWindowVisible@user32.dll stdcall';
        function OpenMutex(Access: DWORD; Inherit: BOOL; Name: String): THandle; external 'OpenMutexW@kernel32.dll stdcall';
        function CloseHandle(Handle: THandle): BOOL; external 'CloseHandle@kernel32.dll';
        procedure Wait(Milliseconds: Cardinal); external 'Sleep@KERNEL32.DLL stdcall';
        """;

    [Fact]
    public void AnImport_CallsWindowsOwnFunction_WithNumbersBooleansHandlesAndStrings()
    {
        var name = "multifariousInstaller.Tests." + Guid.NewGuid().ToString("N");
        using var held = new Mutex(initiallyOwned: false, name);

        var logged = Logged($"""
            Log(IntToStr(TextLength('Sample Notes é')));
            Log(IntToStr(Scaled(6, 7, 2)) + ' ' + IntToStr(Scaled(-6, 7, 2)));
            Log(IntToStr(ThisProcess));
            if not Shown(0) then Log('no window');
            Wait(1);
            Mutex := OpenMutex($00100000, False, '{name}');
            if Mutex <> 0 then Log('opened');
            if CloseHandle(Mutex) then Log('closed');
            if OpenMutex($00100000, False, '{name}.None') = 0 then Log('none');
            """, Imports, "var Mutex: THandle;");

        Assert.Equal(["14", "21 -21", Environment.ProcessId.ToString(), "no window", "opened", "closed", "none"], logged);
    }

    [Fact]
    public void AnImport_IsLookedForWhenItIsCalled_InWindowsSystemFolderAlone()
    {
        // Nothing is loaded until the call, so code that never calls a missing import runs.
        Assert.Equal(["ran"], Logged("Log('ran');", "function Missing: Integer; external 'NoSuchFunction@kernel32.dll stdcall';"));

        var missing = Failure("function Missing: Integer; external 'NoSuchFunction@kernel32.dll stdcall';\nprocedure Go;\nbegin\n  Missing;\nend;");
        Assert.Equal("The function NoSuchFunction was not found in kernel32.dll.", missing.Message);
        Assert.Equal(4, missing.At.Line);

        // The tests' own library is beside the tests, and is not in Windows' system folder.
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "multifariousInstaller.Tests.dll")));
        var elsewhere = Failure("function Mine: Integer; external 'Anything@multifariousInstaller.Tests.dll stdcall';\nprocedure Go;\nbegin\n  Mine;\nend;");
        Assert.Equal("The library multifariousInstaller.Tests.dll could not be loaded from Windows' system folder.", elsewhere.Message);
    }

    // What stops code while it runs

    [Theory]
    [InlineData("Log(IntToStr(10 div Zero));")]
    [InlineData("Log(IntToStr(10 mod Zero));")]
    public void DividingByZero_StopsTheCode_WithItsLine(string statement)
    {
        var failure = Failure($"procedure Go;\nvar\n  Zero: Integer;\nbegin\n  Log('before');\n  {statement}\n  Log('after');\nend;");

        Assert.Equal("Division by zero.", failure.Message);
        Assert.Equal(new Origin(TestScript.Main, 6), failure.At);
    }

    [Fact]
    public void CallsNestedTooDeep_StopTheCode_AndItRunsAgainAfterwards()
    {
        var (runner, host) = Code("""
            var
              Depth: Integer;

            procedure Down;
            begin
              Depth := Depth + 1;
              Down;
            end;

            procedure Go;
            begin
              Down;
            end;

            procedure Fine;
            begin
              Log(IntToStr(Depth));
            end;
            """);

        var failure = Assert.Throws<CodeFailure>(() => runner.CallProcedure("Go"));
        runner.CallProcedure("Fine");

        Assert.Equal($"Calls are nested more than {CodeRunner.DeepestCalls} deep.", failure.Message);
        Assert.Equal([(CodeRunner.DeepestCalls - 1).ToString()], host.Logged);
    }

    [Fact]
    public void AnEvent_IsCalledWithItsNumber_AndOneTheCodeHasNotIsKnownNotToBeThere()
    {
        var (runner, host) = Code("procedure CurStepChanged(CurStep: TSetupStep);\nbegin\n  if CurStep = ssPostInstall then Log('post');\n  if CurStep = ssDone then Log('done');\nend;");

        Assert.True(runner.Has("curstepchanged"));
        Assert.False(runner.Has("CurPageChanged"));
        runner.CallProcedure("CurStepChanged", 2);
        runner.CallProcedure("CurStepChanged", 3);
        runner.CallProcedure("CurStepChanged", 1);

        Assert.Equal(["post", "done"], host.Logged);
    }

    // Compile errors (TDD 4.6): each has an id of its own, and the line.

    [Theory]
    // Syntax
    [InlineData("procedure Go;\nbegin\n  Log('a')\n  Log('b');\nend;", "MI801 line 4")]
    [InlineData("procedure Go;\nbegin\n  Log('a';\nend;", "MI801 line 3")]
    [InlineData("procedure Go\nbegin\nend;", "MI801 line 2")]
    [InlineData("procedure Go;\nbegin\n  if 1 = 1 Log('a');\nend;", "MI801 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log('a');\n", "MI801 line 4")]
    // Outside the subset
    [InlineData("type\n  TKind = Integer;", "MI802 line 1")]
    [InlineData("procedure Go;\nbegin\n  case 1 of\n    1: Log('a');\n  end;\nend;", "MI802 line 3")]
    [InlineData("procedure Go;\nbegin\n  try\n    Log('a');\n  except\n  end;\nend;", "MI802 line 3")]
    [InlineData("procedure Go;\nvar\n  I: Integer;\nbegin\n  for I := 3 downto 1 do Log('a');\nend;", "MI802 line 5")]
    [InlineData("procedure Go;\nvar\n  A: String;\nbegin\n  Log(A[1]);\nend;", "MI802 line 5")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(1.5));\nend;", "MI802 line 3")]
    [InlineData("{$IFDEF UNICODE}\nprocedure Go;\nbegin\nend;", "MI802 line 1")]
    [InlineData("procedure Later; forward;", "MI802 line 1")]
    [InlineData("procedure Go;\n  procedure Inner;\n  begin\n  end;\nbegin\nend;", "MI802 line 2")]
    [InlineData("procedure Go(out Text: String);\nbegin\nend;", "MI802 line 1")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(1 xor 2));\nend;", "MI802 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(1 shl 2));\nend;", "MI802 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(4 / 2));\nend;", "MI802 line 3")]
    [InlineData("begin\n  Log('a');\nend.", "MI802 line 1")]
    // Names
    [InlineData("procedure Go;\nbegin\n  Log(Nothing);\nend;", "MI803 line 3")]
    [InlineData("var\n  Size: Extended;", "MI803 line 2")]
    [InlineData("procedure Go;\nbegin\n  Later;\nend;\n\nprocedure Later;\nbegin\nend;", "MI803 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(mbInformation));\nend;", "MI803 line 3")]
    [InlineData("procedure Go;\nbegin\nend;\n\nprocedure go;\nbegin\nend;", "MI804 line 5")]
    [InlineData("var\n  Log: Integer;", "MI804 line 2")]
    [InlineData("var\n  A: Integer;\n  a: String;", "MI804 line 3")]
    [InlineData("procedure Go(Text: String);\nvar\n  Text: Integer;\nbegin\nend;", "MI804 line 3")]
    // Arguments and types
    [InlineData("procedure Go;\nbegin\n  Log('a', 'b');\nend;", "MI805 line 3")]
    [InlineData("procedure Go;\nbegin\n  Sleep;\nend;", "MI805 line 3")]
    [InlineData("procedure Note(Text: String);\nbegin\nend;\n\nprocedure Go;\nbegin\n  Note;\nend;", "MI805 line 7")]
    [InlineData("procedure Go;\nbegin\n  Log(1);\nend;", "MI806 line 3")]
    [InlineData("procedure Go;\nbegin\n  if 1 then Log('a');\nend;", "MI806 line 3")]
    [InlineData("procedure Go;\nvar\n  A: Integer;\nbegin\n  A := 'x';\nend;", "MI806 line 5")]
    [InlineData("procedure Go;\nbegin\n  Log('a' + 1);\nend;", "MI806 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log(IntToStr(not 'a'));\nend;", "MI806 line 3")]
    [InlineData("procedure Note;\nbegin\nend;\n\nprocedure Go;\nvar\n  A: Integer;\nbegin\n  A := Note;\nend;", "MI806 line 9")]
    [InlineData("procedure Go;\nvar\n  A: String;\nbegin\n  while A do Log('a');\nend;", "MI806 line 5")]
    [InlineData("procedure Go;\nvar\n  A: String;\nbegin\n  for A := 1 to 2 do Log('a');\nend;", "MI806 line 5")]
    [InlineData("procedure Go;\nbegin\n  if 'a' < 1 then Log('a');\nend;", "MI806 line 3")]
    // Events
    [InlineData("procedure InitializeSetup;\nbegin\nend;", "MI807 line 1")]
    [InlineData("function CurStepChanged(CurStep: TSetupStep): Boolean;\nbegin\n  Result := True;\nend;", "MI807 line 1")]
    [InlineData("procedure CurPageChanged(CurPageID: String);\nbegin\nend;", "MI807 line 1")]
    [InlineData("procedure CurUninstallStepChanged;\nbegin\nend;", "MI807 line 1")]
    [InlineData("procedure InitializeWizard;\nbegin\nend;", "MI808 line 1")]
    [InlineData("function NextButtonClick(CurPageID: Integer): Boolean;\nbegin\n  Result := True;\nend;", "MI808 line 1")]
    [InlineData("procedure DeinitializeUninstall;\nbegin\nend;", "MI808 line 1")]
    // Imports
    [InlineData("function F: Integer; external 'F@files:mine.dll stdcall';", "MI810 line 1")]
    [InlineData("function F: Integer; external 'F@kernel32.dll cdecl';", "MI810 line 1")]
    [InlineData("function F: Integer; external 'F@kernel32.dll stdcall delayload';", "MI810 line 1")]
    [InlineData("function F: Integer; external 'F@C:\\Tools\\mine.dll stdcall';", "MI810 line 1")]
    [InlineData("function F: Integer; external 'F@..\\mine.dll stdcall';", "MI810 line 1")]
    [InlineData("function F: Integer; external 'F';", "MI810 line 1")]
    [InlineData("function F: Integer; external '@kernel32.dll stdcall';", "MI810 line 1")]
    [InlineData("function F(var Count: Integer): Integer; external 'F@kernel32.dll stdcall';", "MI811 line 1")]
    [InlineData("function F: String; external 'F@kernel32.dll stdcall';", "MI811 line 1")]
    [InlineData("function F(A, B, C, D, E, G, H, I, J: Integer): Integer; external 'F@kernel32.dll stdcall';", "MI811 line 1")]
    // Variables
    [InlineData("const\n  Limit = 3;\n\nprocedure Go;\nbegin\n  Limit := 4;\nend;", "MI812 line 6")]
    [InlineData("procedure Go;\nbegin\n  if RegQueryStringValue(HKCU, 'a', 'b', 'c') then Log('a');\nend;", "MI812 line 3")]
    [InlineData("procedure Go;\nbegin\n  Exec('a', '', '', SW_HIDE, ewNoWait, 0);\nend;", "MI812 line 3")]
    [InlineData("procedure Change(var Count: Integer);\nbegin\nend;\n\nprocedure Go;\nbegin\n  Change(1 + 2);\nend;", "MI812 line 7")]
    // What can't be read at all
    [InlineData("procedure Go;\nbegin\n  Log('abc);\nend;", "MI813 line 3")]
    [InlineData("procedure Go;\nbegin\n  { never closed\nend;", "MI814 line 3")]
    [InlineData("procedure Go;\nbegin\n  (* never closed\nend;", "MI814 line 3")]
    [InlineData("procedure Go;\nbegin\n  Log('a') ? Log('b');\nend;", "MI815 line 3")]
    [InlineData("const\n  Big = $123456789;", "MI816 line 2")]
    [InlineData("const\n  Big = 99999999999;", "MI816 line 2")]
    // The rest
    [InlineData("procedure Go;\nbegin\n  Break;\nend;", "MI817 line 3")]
    [InlineData("const\n  Quiet = WizardSilent;", "MI818 line 2")]
    [InlineData("const\n  Size = Length('abc');", "MI818 line 2")]
    [InlineData("const\n  None = 1 div 0;", "MI819 line 2")]
    [InlineData("var\n  Count: Integer;\n\nprocedure Go;\nbegin\n  Count(1);\nend;", "MI820 line 6")]
    public void CodeThatIsWrong_StopsTheCompile_WithTheFeatureAndTheLine(string code, string expected)
    {
        Assert.Equal([expected], Errors(code));
    }

    [Fact]
    public void EveryErrorInTheCode_IsGivenAtOnce_EachRoutineOnItsOwn()
    {
        var errors = Errors("""
            procedure One;
            begin
              Log('a'
            end;

            procedure Two;
            begin
              case 1 of
              end;
            end;

            procedure Three;
            begin
              Log('fine');
            end;
            """);

        Assert.Equal(["MI801 line 4", "MI802 line 8"], errors);
    }

    [Theory]
    [InlineData("Check: Nothing", "MI809")]
    [InlineData("Check: Note", "MI809")]
    [InlineData("Check: Count", "MI809")]
    [InlineData("Check: Sized", "MI809")]
    [InlineData("Check: WizardSilent", "MI809")]
    [InlineData("Check: Ready and not Nothing", "MI809")]
    public void ACheck_MustNameAFunctionInTheCode_ThatTakesNothingAndGivesABoolean(string check, string id)
    {
        const string code = """
            function Ready: Boolean;
            begin
              Result := True;
            end;

            procedure Note;
            begin
            end;

            function Count: Integer;
            begin
              Result := 1;
            end;

            function Sized(Size: Integer): Boolean;
            begin
              Result := Size > 1;
            end;
            """;

        // The error's line is the [Run] entry's.
        Assert.Equal([$"{id} line 7"], Errors(code, $"Filename: \"{{app}}\\A.exe\"; {check}"));
        Assert.NotNull(ScriptCode.Read(Lines(code), TestScript.Model(Setup + "[Run]\r\nFilename: \"{app}\\A.exe\"; Check: Ready and not READY").Run).Program);
    }

    [Fact]
    public void AConstantInATextGivenWholeToExpandConstant_IsCheckedWhenTheScriptIsCompiled()
    {
        var unknown = ScriptCode.Read(Lines("procedure Go;\nbegin\n  Log(ExpandConstant('{nosuch}\\A.txt'));\nend;"));
        var error = Assert.Single(unknown.Errors);
        Assert.Equal(3, error.Origin.Line);
        Assert.Contains("nosuch", error.Message);

        var open = ScriptCode.Read(Lines("procedure Go;\nbegin\n  Log(ExpandConstant('{app'));\nend;"));
        Assert.Equal(3, Assert.Single(open.Errors).Origin.Line);

        // A custom message asked for by name is one every language must have, so it is passed on to that check.
        var message = ScriptCode.Read(Lines("procedure Go;\nbegin\n  Log(ExpandConstant('{cm:KeepSettings}'));\nend;"));
        Assert.NotNull(message.Program);
        Assert.Equal([new CustomMessageUse(new Origin(TestScript.Main, 3), "KeepSettings")], message.CustomMessageUses);

        // A text put together while the code runs can't be checked until then.
        Assert.NotNull(ScriptCode.Read(Lines("procedure Go;\nvar\n  Name: String;\nbegin\n  Log(ExpandConstant('{' + Name + '}'));\nend;")).Program);
    }

    [Fact]
    public void CodeWithNothingInIt_IsCodeWithNoEvents()
    {
        var (runner, _) = Code("\n// Nothing here.\n{ Nor here. }\n");

        Assert.False(runner.Has("InitializeSetup"));
    }
}
