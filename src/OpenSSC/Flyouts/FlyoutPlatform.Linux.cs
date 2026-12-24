using Avalonia;
using Avalonia.Controls;

namespace OpenSSC.Flyouts;

/// <summary>
/// What the flyout windows need from the system beyond what Avalonia offers. Avalonia's windows are X11
/// windows, on a Wayland desktop too (through XWayland).
/// </summary>
internal static class FlyoutPlatform
{
    /// <summary>
    /// Before the window is first shown, because window managers look at its type only then. They keep
    /// notifications above other windows and never give them the focus.
    /// </summary>
    public static void Prepare(Window window)
    {
        if (Handle(window) is { } handle) X11.SetWindowType(handle, "_NET_WM_WINDOW_TYPE_NOTIFICATION");
    }

    /// <summary>Mouse input passes straight through.</summary>
    /// <param name="first">False when it was done before; it lasts as long as the window.</param>
    /// <returns>False when the window doesn't exist yet.</returns>
    public static bool MakePassive(Window window, bool first)
    {
        if (Handle(window) is not { } handle) return false;
        if (first) X11.PassInputThrough(handle);
        return true;
    }

    /// <summary>Nothing to do: <see cref="Prepare"/> has done it.</summary>
    public static void MakeUnfocused(Window window) { }

    public static void Raise(Window window)
    {
        if (Handle(window) is { } handle) X11.Raise(handle);
    }

    public static bool IsInForeground(Window window) => window.IsActive;

    /// <summary>
    /// The centre of the window the user is working in, in physical pixels; null when there is none, or
    /// when it is a Wayland window, which other programs can't see.
    /// </summary>
    public static PixelPoint? ForegroundWindowCentre(Window except) =>
        Handle(except) is { } own && X11.ActiveWindowCentre(own) is { } centre ? new PixelPoint(centre.X, centre.Y) : null;

    private static nint? Handle(Window window) =>
        window.TryGetPlatformHandle() is { HandleDescriptor: "XID", Handle: var handle } && handle != 0 ? handle : null;
}
