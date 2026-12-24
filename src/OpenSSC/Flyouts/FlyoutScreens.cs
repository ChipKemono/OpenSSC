using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;

namespace OpenSSC.Flyouts;

internal static class FlyoutScreens
{
    /// <summary>
    /// The monitor of the window you're working in (so a flyout from the settings page appears where
    /// you clicked), or the primary monitor when no window has focus.
    /// </summary>
    public static Screen? Current(Window flyout)
    {
        nint own = flyout.TryGetPlatformHandle()?.Handle ?? 0;
        if (Win32.ForegroundWindowCentre(own) is { } centre && flyout.Screens.ScreenFromPoint(new PixelPoint(centre.X, centre.Y)) is { } screen)
            return screen;
        return flyout.Screens.Primary ?? (flyout.Screens.All is [var first, ..] ? first : null);
    }
}
