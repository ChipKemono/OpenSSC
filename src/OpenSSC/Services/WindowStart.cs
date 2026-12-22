using Avalonia;

namespace OpenSSC.Services;

/// <summary>Where a window was, as kept in the settings file.</summary>
/// <param name="X">Left edge in pixels, counted across all screens.</param>
/// <param name="Y">Top edge in pixels, counted across all screens.</param>
/// <param name="Width">In the units windows are measured in, so it looks the same on a screen with another scaling.</param>
/// <param name="Height">In the units windows are measured in.</param>
/// <param name="Maximised">The window filled the screen; the other values are what it goes back to.</param>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool Maximised);

/// <summary>A screen without its taskbar, in pixels, and how much Windows enlarges things on it (1.5 for 150%).</summary>
public readonly record struct ScreenArea(PixelRect WorkArea, double Scaling)
{
    /// <summary>The most a window can show here, in the units windows are measured in.</summary>
    public Size Room => new(WorkArea.Width / Scaling, WorkArea.Height / Scaling);
}

/// <summary>How a window opens: its size, how small the user can make it, and its top-left corner in pixels.</summary>
public readonly record struct WindowStart(Size Size, Size Minimum, PixelPoint Position, bool Maximised)
{
    /// <summary>The part of the title bar that must be on a screen, so the user can take hold of the window and drag it.</summary>
    private static readonly Size Grip = new(200, 24);

    private const double TitleBarHeight = 48;

    /// <summary>A window that Windows snapped to the edges of a screen is larger than the screen by its invisible borders.</summary>
    private const double Border = 10;

    /// <summary>
    /// Where the window was last time, if that is still on a screen. A window that is larger than the
    /// screen gets smaller: at 200% a 1920 × 1080 screen has room for only 960 × 492, and the lower
    /// part of a higher window would be under the taskbar.
    /// </summary>
    /// <param name="last">Null the first time.</param>
    /// <param name="screens">Every screen there is now.</param>
    /// <param name="home">The screen to use when there is no last time, or its screen has gone.</param>
    public static WindowStart For(WindowPlacement? last, IReadOnlyList<ScreenArea> screens, ScreenArea home, Size usual, Size minimum)
    {
        if (last is null) return Centred(home, usual, minimum, maximised: false);

        var there = screens.Where(s => TitleBarOn(s, last) is { } bar &&
            bar.Width >= Grip.Width * s.Scaling && bar.Height >= Grip.Height * s.Scaling).ToList();
        if (there.Count == 0) return Centred(home, new Size(last.Width, last.Height), minimum, last.Maximised);

        // Between two screens it belongs to the one that has most of it, as in Windows.
        var screen = there.MaxBy(s => TitleBarOn(s, last).Width);
        var smallest = minimum.Constrain(screen.Room);
        var size = new Size(Math.Max(last.Width, smallest.Width), Math.Max(last.Height, smallest.Height));
        return size.Width <= screen.Room.Width + Border && size.Height <= screen.Room.Height + Border
            ? new(size, smallest, new PixelPoint(last.X, last.Y), last.Maximised)
            : Centred(screen, size, minimum, last.Maximised); // where it was, the smaller window could still stick out
    }

    private static WindowStart Centred(ScreenArea screen, Size size, Size minimum, bool maximised)
    {
        var smallest = minimum.Constrain(screen.Room);
        size = new Size(Math.Max(size.Width, smallest.Width), Math.Max(size.Height, smallest.Height)).Constrain(screen.Room);
        var middle = screen.WorkArea.CenterRect(new PixelRect(PixelSize.FromSize(size, screen.Scaling)));
        return new(size, smallest, middle.Position, maximised);
    }

    /// <summary>The part of the window's title bar that is on this screen, in pixels.</summary>
    private static Rect TitleBarOn(ScreenArea screen, WindowPlacement last) =>
        new Rect(last.X, last.Y, Math.Clamp(last.Width, 0, screen.Room.Width) * screen.Scaling, TitleBarHeight * screen.Scaling)
            .Intersect(screen.WorkArea.ToRect(1));
}
