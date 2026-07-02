// Minimal Win32 SendInput pointer injector for the Tier-2 UI host.
//
// WinUI pointer handlers (the mini-map's pan / zoom / node-drag, surface pan, wheel
// zoom, node drag) read a real PointerRoutedEventArgs, which cannot be synthesized
// in-process — so driving them requires REAL mouse input. This mirrors the proven
// injector in microsoft-ui-reactor's Reactor.AppTests (SendInput + foreground
// activation + Per-Monitor-V2 DPI awareness), trimmed to the mouse verbs these
// fixtures need: move, left down/up, wheel, click and drag.
//
// IMPORTANT: every method here is pure Win32 and MUST be called off the UI thread
// (the harness runs them on a thread-pool thread) so the dispatcher stays free to
// pump the injected pointer messages while a gesture is in flight — the screen
// coordinates are computed on the UI thread first and handed in as physical pixels.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Reactor.Community.ReactorFlow.UiTests;

internal static class InputInjector
{
    // winapp/WinUI report element bounds in PHYSICAL screen pixels; become PMv2-aware so our
    // metrics are true physical pixels and SendInput's absolute normalization lands on target.
    [ModuleInitializer]
    internal static void EnsureProcessDpiAware()
    {
        try { SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); }
        catch { /* older OS without the API — best effort */ }
    }

    /// <summary>Bring the target window to the foreground so injected input routes to it.</summary>
    public static void Foreground(IntPtr hwnd)
    {
        ShowWindow(hwnd, SW_RESTORE);

        uint targetThread = GetWindowThreadProcessId(hwnd, out _);
        uint thisThread = GetCurrentThreadId();
        bool attached = targetThread != 0 && targetThread != thisThread &&
                        AttachThreadInput(thisThread, targetThread, true);
        try
        {
            SetForegroundWindow(hwnd);
            BringWindowToTop(hwnd);
            SetActiveWindow(hwnd);
        }
        finally
        {
            if (attached)
            {
                AttachThreadInput(thisThread, targetThread, false);
            }
        }

        for (int i = 0; i < 10; i++)
        {
            if (GetForegroundWindow() == hwnd)
            {
                return;
            }

            Thread.Sleep(50);
        }
    }

    /// <summary>Single left-click at a physical screen point.</summary>
    public static void Click(int x, int y)
    {
        MoveTo(x, y);
        Thread.Sleep(40);
        MouseLeft(MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(40);
        MouseLeft(MOUSEEVENTF_LEFTUP);
        Thread.Sleep(40);
    }

    /// <summary>Left-button drag following the physical-screen-pixel path (first = press, last = release).</summary>
    public static void Drag(IReadOnlyList<(int X, int Y)> path)
    {
        if (path.Count < 2)
        {
            throw new ArgumentException("Drag needs at least a start and end point.", nameof(path));
        }

        MoveTo(path[0].X, path[0].Y);
        Thread.Sleep(60);
        MouseLeft(MOUSEEVENTF_LEFTDOWN);
        try
        {
            Thread.Sleep(80);
            for (int i = 1; i < path.Count; i++)
            {
                MoveTo(path[i].X, path[i].Y);
                Thread.Sleep(60);
            }

            Thread.Sleep(80);
        }
        finally
        {
            MouseLeft(MOUSEEVENTF_LEFTUP);
        }

        Thread.Sleep(60);
    }

    /// <summary>Scroll the mouse wheel by <paramref name="delta"/> (±120 per notch) at a screen point.</summary>
    public static void Wheel(int x, int y, int delta)
    {
        MoveTo(x, y);
        Thread.Sleep(40);
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT { dx = 0, dy = 0, mouseData = unchecked((uint)delta), dwFlags = MOUSEEVENTF_WHEEL, time = 0, dwExtraInfo = IntPtr.Zero },
            },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
        Thread.Sleep(40);
    }

    /// <summary>Press and release a virtual key (e.g. VK_DELETE) — used for keyboard-driven commands.</summary>
    public static void KeyPress(ushort vk)
    {
        KeyDown(vk);
        Thread.Sleep(30);
        KeyUp(vk);
        Thread.Sleep(30);
    }

    /// <summary>Single left-click at a physical screen point while <paramref name="modifierVk"/> is held (e.g. VK_SHIFT).</summary>
    public static void ClickWithModifier(int x, int y, ushort modifierVk)
    {
        // Hold the modifier down FIRST, then move + press + release, so the modifier key state is
        // already latched when WinUI reads PointerRoutedEventArgs.KeyModifiers at pointer-pressed.
        KeyDown(modifierVk);
        Thread.Sleep(60);
        MoveTo(x, y);
        Thread.Sleep(40);
        MouseLeft(MOUSEEVENTF_LEFTDOWN);
        Thread.Sleep(60);
        MouseLeft(MOUSEEVENTF_LEFTUP);
        Thread.Sleep(60);
        KeyUp(modifierVk);
        Thread.Sleep(40);
    }

    private static void KeyDown(ushort vk) => SendKey(vk, 0);

    private static void KeyUp(ushort vk) => SendKey(vk, KEYEVENTF_KEYUP);

    private static void SendKey(ushort vk, uint flags)
    {
        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            U = new InputUnion
            {
                ki = new KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = flags, time = 0, dwExtraInfo = IntPtr.Zero },
            },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    private static void MoveTo(int x, int y)
    {
        int vsLeft = GetSystemMetrics(SM_XVIRTUALSCREEN);
        int vsTop = GetSystemMetrics(SM_YVIRTUALSCREEN);
        int vsWidth = Math.Max(2, GetSystemMetrics(SM_CXVIRTUALSCREEN));
        int vsHeight = Math.Max(2, GetSystemMetrics(SM_CYVIRTUALSCREEN));

        int nx = Math.Clamp((int)Math.Round((x - vsLeft) * 65535.0 / (vsWidth - 1)), 0, 65535);
        int ny = Math.Clamp((int)Math.Round((y - vsTop) * 65535.0 / (vsHeight - 1)), 0, 65535);

        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT
                {
                    dx = nx,
                    dy = ny,
                    mouseData = 0,
                    dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK,
                    time = 0,
                    dwExtraInfo = IntPtr.Zero,
                },
            },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    private static void MouseLeft(uint flag)
    {
        var input = new INPUT
        {
            type = INPUT_MOUSE,
            U = new InputUnion
            {
                mi = new MOUSEINPUT { dx = 0, dy = 0, mouseData = 0, dwFlags = flag, time = 0, dwExtraInfo = IntPtr.Zero },
            },
        };
        SendInput(1, new[] { input }, Marshal.SizeOf<INPUT>());
    }

    // ─── P/Invoke ────────────────────────────────────────────────────────────
    private const int INPUT_MOUSE = 0;
    private const int INPUT_KEYBOARD = 1;
    private const uint MOUSEEVENTF_MOVE = 0x0001;
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;
    private const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    private const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;
    private const uint KEYEVENTF_KEYUP = 0x0002;

    /// <summary>Virtual-key code for Delete (VK_DELETE).</summary>
    public const ushort VK_DELETE = 0x2E;

    /// <summary>Virtual-key code for Shift (VK_SHIFT).</summary>
    public const ushort VK_SHIFT = 0x10;

    private const int SM_XVIRTUALSCREEN = 76;
    private const int SM_YVIRTUALSCREEN = 77;
    private const int SM_CXVIRTUALSCREEN = 78;
    private const int SM_CYVIRTUALSCREEN = 79;
    private const int SW_RESTORE = 9;

    private static readonly IntPtr DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = new(-4);

    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct INPUT
    {
        public int type;
        public InputUnion U;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    internal static extern bool ClientToScreen(IntPtr hWnd, ref POINT lpPoint);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool BringWindowToTop(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr SetActiveWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr value);
}
