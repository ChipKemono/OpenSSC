using Avalonia;
using Avalonia.Controls;

namespace OpenSSC.Flyouts;

/// <summary>What the flyout windows need from the system beyond what Avalonia offers.</summary>
internal static class FlyoutPlatform
{
    /// <summary>Before the window is first shown. Windows needs nothing yet.</summary>
    public static void Prepare(Window window) { }

    /// <summary>No activation, no Alt+Tab entry, and mouse input passes straight through.</summary>
    /// <param name="first">False when it was done before: Windows forgets only some of it when a window hides.</param>
    /// <returns>False when the window doesn't exist yet.</returns>
    public static bool MakePassive(Window window, bool first)
    {
        if (Handle(window) is not { } hwnd) return false;
        Win32.AddExStyle(hwnd,
            Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED,
            Win32.WS_EX_APPWINDOW);
        if (!first) return true;
        Win32.SetLayeredWindowAttributes(hwnd, 0, 255, Win32.LWA_ALPHA);
        Win32.SetCorners(hwnd, round: true);
        Win32.SetBorderColor(hwnd, Win32.DWMWA_COLOR_NONE);
        return true;
    }

    /// <summary>Neither a click nor another window closing activates it. As a taskbar window it's still in Alt+Tab.</summary>
    public static void MakeUnfocused(Window window)
    {
        if (Handle(window) is not { } hwnd) return;
        Win32.AddExStyle(hwnd, Win32.WS_EX_NOACTIVATE);
        Win32.SetCorners(hwnd, round: true);
        Win32.SetBorderColor(hwnd, Win32.DWMWA_COLOR_NONE);
    }

    public static void Raise(Window window)
    {
        if (Handle(window) is { } hwnd) Win32.BringToTopmost(hwnd);
    }

    public static bool IsInForeground(Window window) => Handle(window) is { } hwnd && Win32.GetForegroundWindow() == hwnd;

    /// <summary>The centre of the window the user is working in, in physical pixels; null when there is none.</summary>
    public static PixelPoint? ForegroundWindowCentre(Window except) =>
        Win32.ForegroundWindowCentre(Handle(except) ?? 0) is { } centre ? new PixelPoint(centre.X, centre.Y) : null;

    private static nint? Handle(Window window) => window.TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0 ? hwnd : null;
}
