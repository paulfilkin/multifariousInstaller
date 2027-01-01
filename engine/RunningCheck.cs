using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MultifariousInstaller.Engine;

/// <summary>
/// <c>/CHECKRUNNING="file"</c> (TDD 9.2): the engine as a program that stays open, for the check that setup finds a
/// running program using a file it replaces, closes it and starts it again (TDD 6.3).  A test may close nothing of
/// the computer's own, and the repository has no other program to be the one that is closed.  It makes a window that
/// is never shown, asks Windows to start it again with the same switch, and waits.  It adds a line to the file once
/// it has started, and one when it ends: <c>closed</c> when Windows told it to end, as the Restart Manager does, and
/// <c>ended</c> otherwise, each with the process's number.  It ends when its window is closed, when the file has
/// gone, which is how a check ends it, and after two minutes whatever happens, so that a check that fails leaves
/// nothing running.
/// </summary>
internal static unsafe class RunningCheck
{
    public const string Switch = "CHECKRUNNING";

    private const string ClassName = "multifariousInstaller.Engine.Running";

    /// <summary>How often it looks for the file, and the longest it stays open, in milliseconds.</summary>
    private const uint Every = 200;
    private const long Longest = 120_000;

    private static string file = "";
    private static long until;
    private static bool told;

    /// <returns>0 once it has ended; 1 when it could not start, write the file or ask to be started again.</returns>
    public static int Run(string markFile)
    {
        try
        {
            file = Path.GetFullPath(markFile);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return 1;
        }

        var instance = Win32.GetModuleHandle(0);
        fixed (char* name = ClassName)
        {
            var windowClass = new Win32.WindowClass
            {
                Size = (uint)sizeof(Win32.WindowClass),
                WindowProcedure = &WindowProcedure,
                Instance = instance,
                ClassName = name,
            };
            if (Win32.RegisterClassEx(&windowClass) == 0) return 1;
        }

        // A window of its own, never shown: Windows tells a program to end through its windows.
        var window = Win32.CreateWindowEx(0, ClassName, "Setup check", Win32.WsOverlappedWindow,
            Win32.CwUseDefault, Win32.CwUseDefault, 320, 120, 0, 0, instance, 0);
        if (window == 0) return 1;

        // The line is written after Windows has been asked, so a check that reads it knows both are done.
        if (Win32.RegisterApplicationRestart($"/{Switch}=\"{file}\"", 0) != 0 || !Mark("started")) return 1;

        until = Environment.TickCount64 + Longest;
        Win32.SetTimer(window, 1, Every, 0);

        Win32.Message message;
        while (Win32.GetMessage(&message, 0, 0, 0) > 0)
        {
            Win32.TranslateMessage(&message);
            Win32.DispatchMessage(&message);
        }

        // A check that took the file away has its answer already.
        if (File.Exists(file)) Mark(told ? "closed" : "ended");
        return 0;
    }

    private static bool Mark(string word)
    {
        try
        {
            File.AppendAllText(file, $"{word} {Environment.ProcessId}\r\n");
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam)
    {
        switch (message)
        {
            // Asked whether it can end, and then told to: what the Restart Manager sends a program it closes.
            case Win32.WmQueryEndSession:
                return 1;

            case Win32.WmEndSession when wParam != 0:
                told = true;
                Win32.DestroyWindow(window);
                return 0;

            case Win32.WmTimer:
                if (!File.Exists(file) || Environment.TickCount64 > until) Win32.DestroyWindow(window);
                return 0;

            case Win32.WmDestroy:
                Win32.PostQuitMessage(0);
                return 0;

            default:
                return Win32.DefWindowProc(window, message, wParam, lParam);
        }
    }
}
