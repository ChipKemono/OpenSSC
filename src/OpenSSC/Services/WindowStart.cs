using Avalonia;

namespace OpenSSC.Services;

/// <summary>A screen without its taskbar, in pixels, and how much Windows enlarges things on it (1.5 for 150%).</summary>
public readonly record struct ScreenArea(PixelRect WorkArea, double Scaling)
{
    /// <summary>The most a window can show here, in the units windows are measured in.</summary>
    public Size Room => new(Math.Floor(WorkArea.Width / Scaling), Math.Floor(WorkArea.Height / Scaling));
}

/// <summary>How a window opens: its size, and how small the user can make it.</summary>
public readonly record struct WindowStart(Size Size, Size Minimum)
{
    /// <summary>
    /// The usual size, or less when the screen is smaller. At 200% a 1920 × 1080 screen has room for
    /// only 960 × 492, and a window that is higher than that hides its lower part under the taskbar.
    /// </summary>
    public static WindowStart For(ScreenArea screen, Size usual, Size minimum) =>
        new(usual.Constrain(screen.Room), minimum.Constrain(screen.Room));
}
