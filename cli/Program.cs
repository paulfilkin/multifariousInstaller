using System.Text;
using MultifariousInstaller.Cli;

// mic.exe, the command-line compiler (TDD 7.3): mic [switches] script.iss.  The setup engine and Inno Setup's message
// files are beside it.

// What is printed is read by other programs as often as by a person, so it is UTF-8 whatever the console's code page.
try
{
    Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
}
catch (IOException)
{
    // There is no console to set it on.
}

// Ctrl+C stops the compile, which then leaves no installer, whole or part.
var cancel = new CancellationTokenSource();
Console.CancelKeyPress += (_, pressed) =>
{
    pressed.Cancel = true;
    cancel.Cancel();
};

return CompilerRun.Run(args, Console.Out, Console.Error, Path.Combine(AppContext.BaseDirectory, CompilerRun.EngineName),
    cancelled: cancel.Token);
