using System.Runtime.InteropServices;

namespace MyCalender;

internal static class DesktopHost
{
    private const int WindowStyle = -16;
    private const int ExtendedStyle = -20;
    private const int Layered = 0x00080000;
    private const int Child = 0x40000000;
    private const int Popup = unchecked((int)0x80000000);
    private const uint NoActivate = 0x0010;
    private const uint NoZOrder = 0x0004;
    private const uint FrameChanged = 0x0020;
    private const uint NoOwnerZOrder = 0x0200;

    public static nint Find()
    {
        // An Explorer desktop can put its icon view under Progman or a WorkerW.
        var shell = GetShellWindow();
        if (shell == 0) return 0;
        var direct = FindWindowEx(shell, 0, "SHELLDLL_DefView", null);
        if (direct != 0) return direct;

        GetWindowThreadProcessId(shell, out var shellProcess);
        nint worker = 0;
        while ((worker = FindWindowEx(0, worker, "WorkerW", null)) != 0)
        {
            GetWindowThreadProcessId(worker, out var process);
            if (process != shellProcess) continue;
            var view = FindWindowEx(worker, 0, "SHELLDLL_DefView", null);
            if (view != 0) return view;
        }
        return 0;
    }

    public static bool Place(nint window, nint desktop, Rectangle bounds)
    {
        if (desktop == 0 || !IsWindow(desktop)) return false;
        if (GetParent(window) == desktop) return Move(window, desktop, bounds);

        int style = GetWindowLong(window, WindowStyle);
        SetWindowLong(window, WindowStyle, (style & ~Popup) | Child);
        SetParent(window, desktop);
        if (GetParent(window) == desktop && Move(window, desktop, bounds, FrameChanged | NoOwnerZOrder))
            return true;

        SetParent(window, 0);
        SetWindowLong(window, WindowStyle, style);
        return false;
    }

    public static bool Move(nint window, nint desktop, Rectangle bounds, uint order = NoZOrder)
    {
        var origin = bounds.Location;
        return (desktop == 0 || ScreenToClient(desktop, ref origin)) &&
            SetWindowPos(window, 0, origin.X, origin.Y, bounds.Width, bounds.Height, NoActivate | order);
    }

    public static Rectangle Bounds(nint window) => GetWindowRect(window, out var rect)
        ? Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom) : Rectangle.Empty;

    public static bool SetTransparency(nint window, int transparency)
    {
        int style = GetWindowLong(window, ExtendedStyle);
        if (transparency == 0)
        {
            if ((style & Layered) == 0) return true;
            SetWindowLong(window, ExtendedStyle, style & ~Layered);
            RedrawWindow(window, 0, 0, 0x0485); // Invalidate, erase and repaint the frame and all children.
            return (GetWindowLong(window, ExtendedStyle) & Layered) == 0;
        }
        if ((style & Layered) == 0) SetWindowLong(window, ExtendedStyle, style | Layered);
        if (SetLayeredWindowAttributes(window, 0, (byte)((100 - transparency) * 255 / 100), 2)) return true;
        SetWindowLong(window, ExtendedStyle, style);
        return false;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll")]
    private static extern nint GetShellWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint parent, nint after, string className, string? title);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint window, out uint processId);

    [DllImport("user32.dll")]
    private static extern bool IsWindow(nint window);

    [DllImport("user32.dll")]
    private static extern bool ScreenToClient(nint window, ref Point point);

    [DllImport("user32.dll")]
    private static extern nint GetParent(nint window);

    [DllImport("user32.dll")]
    private static extern nint SetParent(nint child, nint parent);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(nint window, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(nint window, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(nint window, out WindowRect rect);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(nint window, uint color, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern bool RedrawWindow(nint window, nint rectangle, nint region, uint flags);
}
