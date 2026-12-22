using Avalonia.Controls;
using FluentAvalonia.UI.Windowing;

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
