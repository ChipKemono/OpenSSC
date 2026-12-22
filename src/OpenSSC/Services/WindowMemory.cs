using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using Avalonia.Threading;

namespace OpenSSC.Services;

/// <summary>
/// Opens a window where it was last time, and puts its place in the settings when it closes or hides.
/// </summary>
public sealed class WindowMemory
{
    private readonly Window _window;
    private WindowPlacement? _last;
    private bool _notePending;

    private WindowMemory(Window window, AppSettings settings)
    {
        _window = window;
        _last = settings.Window;
        Place();

        window.PositionChanged += (_, _) => NoteSoon();
        window.Resized += (_, _) => NoteSoon();
        window.Closing += (_, _) =>
        {
            Note();
            settings.Window = _last;
        };
    }

    /// <summary>Call it before the window is shown, and before adding a handler that hides it when it closes.</summary>
    public static void Attach(Window window, AppSettings settings) => _ = new WindowMemory(window, settings);

    private void Place()
    {
        var screens = _window.Screens;
        if ((screens.ScreenFromPoint(_window.Position) ?? screens.Primary) is not { } home) return;
        var start = WindowStart.For(_last, screens.All.Select(Area).ToList(), Area(home),
            new Size(_window.Width, _window.Height), new Size(_window.MinWidth, _window.MinHeight));

        (_window.MinWidth, _window.MinHeight) = (start.Minimum.Width, start.Minimum.Height);
        (_window.Width, _window.Height) = (start.Size.Width, start.Size.Height);
        _window.WindowStartupLocation = WindowStartupLocation.Manual;
        _window.Position = start.Position;
        if (start.Maximised) _window.WindowState = WindowState.Maximized;
    }

    private static ScreenArea Area(Screen screen) => new(screen.WorkingArea, screen.Scaling);

    /// <summary>
    /// Afterwards rather than at once: when a window is maximised, Avalonia reports its new position
    /// and size before its new state, and they would be taken for those of a normal window.
    /// </summary>
    private void NoteSoon()
    {
        if (_notePending) return;
        _notePending = true;
        Dispatcher.UIThread.Post(() =>
        {
            _notePending = false;
            Note();
        }, DispatcherPriority.Background);
    }

    private void Note()
    {
        // A minimised window has a made-up position, and a hidden one was noted before.
        if (!_window.IsVisible || _window.WindowState == WindowState.Minimized) return;
        bool maximised = _window.WindowState != WindowState.Normal;
        _last = maximised && _last is not null
            ? _last with { Maximised = true }
            : new(_window.Position.X, _window.Position.Y, _window.ClientSize.Width, _window.ClientSize.Height, maximised);
    }
}
