namespace MultifariousInstaller.Engine;

/// <summary>
/// The setup engine's start (TDD 5).  The compiler makes an installer by adding the installer's data to the end of a
/// copy of this program.  Reading that data and installing from it are not built yet: run as it is, the program holds
/// no installer, says so and ends with Setup's exit code for failing to start (TDD 6.4).
/// </summary>
internal static class Program
{
    /// <summary>Setup could not start (TDD 6.4).</summary>
    private const int FailedToStart = 1;

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Any(a => string.Equals(a, "/CHECK", StringComparison.OrdinalIgnoreCase))) return SelfCheck.Run();

        Win32.MessageBox(0, "This program holds no installer.", "Setup", Win32.MbOk | Win32.MbIconError);
        return FailedToStart;
    }
}
