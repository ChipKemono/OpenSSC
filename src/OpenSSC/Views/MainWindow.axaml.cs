using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Markup.Xaml.MarkupExtensions;
using Avalonia.VisualTree;
using FluentAvalonia.UI.Windowing;
using OpenSSC.Services;
using OpenSSC.ViewModels;

namespace OpenSSC.Views;

public partial class MainWindow : FAAppWindow
{
    public MainWindow()
    {
        InitializeComponent();
        if (OperatingSystem.IsWindows())
        {
            // Draw our own title bar, as Windows 11 Settings does.
            TitleBar.ExtendsContentIntoTitleBar = true;
            TitleBar.Height = 48;
        }
        else UseSystemWindow();
    }

    /// <summary>
    /// Elsewhere the desktop draws the title bar, so ours would be a second one. There is no Mica
    /// either, and without it the desktop shows through the window. So it gets the solid colour that
    /// Windows uses when Mica is turned off.
    /// </summary>
    private void UseSystemWindow()
    {
        TitleStrip.IsVisible = false;
        Layout.RowDefinitions[0].Height = new GridLength(8);
        TransparencyLevelHint = [WindowTransparencyLevel.None];
        this[!BackgroundProperty] = new DynamicResourceExtension("SolidBackgroundFillColorBaseBrush");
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
    /// exits, the window does close: refusing to would stop Windows from shutting down. On a desktop
    /// without a tray it is minimised, as nothing would be left on the screen to get it back with.
    /// </summary>
    public static void HideInsteadOfClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.CloseReason != WindowCloseReason.WindowClosing) return;
        e.Cancel = true;
        var window = (Window)sender!;
        if (SystemTray.IsAvailable) window.Hide();
        else window.WindowState = WindowState.Minimized;
    }
}
