using System.Globalization;
using MultifariousInstaller.Setup.Script;

namespace MultifariousInstaller.Setup.Code;

/// <summary>
/// Something that goes wrong while <c>[Code]</c> runs and could not be found when it was checked (TDD 4.6): a
/// division by zero, a constant that has no value, an import that isn't there, calls nested too deep, or a support
/// function called where there is nothing for it to ask.  Its texts are English, as the log's lines are: no message
/// file has a text for any of them.
/// </summary>
public sealed class CodeFailure : Exception
{
    internal CodeFailure(Origin at, string message)
        : base(message)
    {
        At = at;
    }

    /// <summary>The line of the script the code was at.</summary>
    public Origin At { get; }

    /// <summary>The failure as the log and a message box have it, with its file and line.</summary>
    public string Report =>
        string.Create(CultureInfo.InvariantCulture, $"An error in the script's [Code], {Path.GetFileName(At.File)} line {At.Line}: {Message}");

    internal static CodeFailure DivisionByZero(Origin at) => new(at, "Division by zero.");

    internal static CodeFailure Constant(Origin at, string text, string reason) =>
        new(at, $"ExpandConstant could not give '{text}' its values. {reason}");

    internal static CodeFailure Library(Origin at, string library) =>
        new(at, $"The library {library} could not be loaded from Windows' system folder.");

    internal static CodeFailure Import(Origin at, string name, string library) =>
        new(at, $"The function {name} was not found in {library}.");

    internal static CodeFailure TooDeep(Origin at, int most) =>
        new(at, string.Create(CultureInfo.InvariantCulture, $"Calls are nested more than {most} deep."));

    internal static CodeFailure NotInTheUninstaller(Origin at, string name) =>
        new(at, $"{name} can't be called in the uninstaller, which has no wizard.");

    internal static CodeFailure NotInSetup(Origin at, string name) =>
        new(at, $"{name} can't be called in setup: it is the uninstaller's.");

    internal static CodeFailure NoWizardYet(Origin at, string name) =>
        new(at, $"{name} can't be called yet: the wizard is not there until InitializeSetup has ended.");
}
