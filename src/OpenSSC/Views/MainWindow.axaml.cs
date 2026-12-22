using Avalonia;
using Avalonia.Controls;
using FluentAvalonia.UI.Windowing;
using OpenSSC.Services;

namespace OpenSSC.Views;

public partial class MainWindow : FAAppWindow
{
    public MainWindow()
    {
        InitializeComponent();
        // Draw our own title bar, as Windows 11 Settings does.
        TitleBar.ExtendsContentIntoTitleBar = true;
        TitleBar.Height = 48;
    }

    /// <summary>Before the window is shown: makes it smaller when the screen it opens on has no room for its usual size.</summary>
    public void FitToScreen()
    {
        if ((Screens.ScreenFromPoint(Position) ?? Screens.Primary) is not { } screen) return;
        var start = WindowStart.For(new ScreenArea(screen.WorkingArea, screen.Scaling), new Size(Width, Height), new Size(MinWidth, MinHeight));
        (Width, Height) = (start.Size.Width, start.Size.Height);
        (MinWidth, MinHeight) = (start.Minimum.Width, start.Minimum.Height);
    }

    /// <summary>
    /// For <see cref="Window.Closing"/>: the close button only hides the window, and OpenSSC stays in
    /// the notification area to keep watching devices for flyouts. When Windows signs out or OpenSSC
    /// exits, the window does close: refusing to would stop Windows from shutting down.
    /// </summary>
    public static void HideInsteadOfClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason != WindowCloseReason.WindowClosing) return;
        e.Cancel = true;
        ((Window)sender!).Hide();
    }
}
