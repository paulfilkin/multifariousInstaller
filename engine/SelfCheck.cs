using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MultifariousInstaller.Engine;

/// <summary>
/// <c>/CHECK</c> (TDD 9.2): the published engine checks itself without showing anything, for the build, which waits for
/// its exit code.  It loads Windows' controls and makes a window of its own class with a button and a progress bar in
/// it, never shown, then takes them away.  0 when all of that worked, 1 when any part didn't.
/// </summary>
internal static unsafe class SelfCheck
{
    private const string ClassName = "multifariousInstaller.Engine.Check";

    public static int Run()
    {
        var controls = new Win32.CommonControls
        {
            Size = (uint)sizeof(Win32.CommonControls),
            Classes = Win32.IccStandardClasses | Win32.IccProgressClass,
        };
        if (!Win32.InitCommonControlsEx(&controls)) return 1;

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

        try
        {
            var window = Win32.CreateWindowEx(0, ClassName, "Setup", Win32.WsOverlappedWindow,
                Win32.CwUseDefault, Win32.CwUseDefault, 640, 480, 0, 0, instance, 0);
            if (window == 0) return 1;
            try
            {
                var button = Win32.CreateWindowEx(0, "BUTTON", "Next", Win32.WsChild | Win32.WsTabStop, 0, 0, 90, 28, window, 0, instance, 0);
                var progress = Win32.CreateWindowEx(0, "msctls_progress32", "", Win32.WsChild, 0, 40, 300, 18, window, 0, instance, 0);
                return button != 0 && progress != 0 ? 0 : 1;
            }
            finally
            {
                // Its child windows go with it.
                Win32.DestroyWindow(window);
            }
        }
        finally
        {
            Win32.UnregisterClass(ClassName, instance);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint WindowProcedure(nint window, uint message, nint wParam, nint lParam) =>
        Win32.DefWindowProc(window, message, wParam, lParam);
}
