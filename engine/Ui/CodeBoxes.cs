namespace MultifariousInstaller.Engine.Ui;

/// <summary>
/// The message boxes a script's <c>[Code]</c> has (TDD 4.6): what <c>MsgBox</c> shows, and a failure in the code.
/// They are Windows' own, and belong to setup's window once there is one.
/// </summary>
/// <param name="title">The boxes' title.</param>
/// <param name="reading">What makes a box read right to left, for a language that does.</param>
internal sealed class CodeBoxes(string title, uint reading)
{
    /// <summary>The buttons a box has and the one that is the default, which is all a script chooses.</summary>
    private const uint Buttons = 0x0F0F;

    /// <summary>The window the boxes belong to; 0 while there is none.</summary>
    public nint Owner { get; set; }

    /// <summary><c>MsgBox</c>: a question, with Windows' numbers for its buttons.  Gives Windows' number for the
    /// button pressed.</summary>
    public int Ask(string text, int buttons) =>
        Win32.MessageBox(Owner, text, title, ((uint)buttons & Buttons) | Win32.MbIconQuestion | Foreground | reading);

    /// <summary>A failure in the code.</summary>
    public void Failure(string text) =>
        Win32.MessageBox(Owner, text, title, Win32.MbOk | Win32.MbIconError | Foreground | reading);

    private uint Foreground => Owner == 0 ? Win32.MbSetForeground : 0;
}
