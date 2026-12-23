using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Windowing;
using OpenSSC.ViewModels;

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

    /// <summary>Escape leaves the settings page, unless it was meant for a dialog on top of it.</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || e.Key != Key.Escape || DataContext is not MainWindowViewModel { IsSettingsOpen: true } main) return;
        if ((e.Source as Visual)?.FindAncestorOfType<OverlayLayer>(includeSelf: true) is not null) return;
        e.Handled = true;
        main.CloseSettingsCommand.Execute(null);
        // What had the focus may be gone with the page.
        DeviceList.ContainerFromIndex(DeviceList.SelectedIndex)?.Focus(NavigationMethod.Directional);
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
