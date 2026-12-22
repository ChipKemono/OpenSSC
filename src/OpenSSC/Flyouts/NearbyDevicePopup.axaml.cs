using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OpenSSC.ViewModels;

namespace OpenSSC.Flyouts;

/// <summary>
/// "New device nearby" pop-up for Google Fast Pair, bottom-right where Windows shows notifications.
/// Unlike the OSD flyouts it takes clicks, but it never activates or steals focus.
/// The behaviour lives in <see cref="NearbyDeviceViewModel"/>; this class only places and animates the window.
/// </summary>
public partial class NearbyDevicePopup : Window
{
    private static readonly TimeSpan AutoDismissAfter = TimeSpan.FromSeconds(20);
    private readonly DispatcherTimer _autoDismiss = new();
    private NearbyDeviceViewModel? _current;
    private IDisposable? _hiding;

    public NearbyDevicePopup()
    {
        InitializeComponent();
        _autoDismiss.Tick += (_, _) =>
        {
            // Not while pairing, and not under the pointer.
            if (_current is { IsBusy: false } && !IsPointerOver) Dismiss();
        };
        Opened += (_, _) => ApplyWindowStyles();
    }

    public void Offer(NearbyDeviceViewModel device)
    {
        if (_current is { IsBusy: true }) return; // it is being paired
        _hiding?.Dispose();
        _hiding = null;
        if (_current is not null) _current.DismissRequested -= OnDismissRequested;
        _current = device;
        device.DismissRequested += OnDismissRequested;
        DataContext = device;

        RestartTimer(AutoDismissAfter);
        if (!IsVisible)
        {
            Surface.Opacity = 0;
            Surface.RenderTransform = TransformOperations.Parse("translateX(24px)");
            Show();
            ApplyWindowStyles();
        }
        Dispatcher.UIThread.Post(() =>
        {
            Reposition();
            if (TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0) Win32.BringToTopmost(hwnd);
            Surface.Opacity = 1;
            Surface.RenderTransform = TransformOperations.Parse("none");
        }, DispatcherPriority.Render);
    }

    private void OnDismissRequested(TimeSpan delay)
    {
        if (delay > TimeSpan.Zero) RestartTimer(delay);
        else Dismiss();
    }

    private void RestartTimer(TimeSpan interval)
    {
        _autoDismiss.Stop();
        _autoDismiss.Interval = interval;
        _autoDismiss.Start();
    }

    private void Dismiss()
    {
        _autoDismiss.Stop();
        Surface.Opacity = 0;
        Surface.RenderTransform = TransformOperations.Parse("translateX(24px)");
        _hiding?.Dispose();
        _hiding = DispatcherTimer.RunOnce(Hide, TimeSpan.FromMilliseconds(300));
    }

    /// <summary>Bottom-right, 12 px from the work area edges.</summary>
    private void Reposition()
    {
        var screen = FlyoutScreens.Current(this);
        if (screen is null) return;
        var area = screen.WorkingArea;
        double scale = screen.Scaling;
        int width = (int)Math.Round(Bounds.Width * scale);
        int height = (int)Math.Round(Bounds.Height * scale);
        int margin = (int)Math.Round(12 * scale);
        Position = new PixelPoint(area.Right - width - margin, area.Bottom - height - margin);
    }

    private void ApplyWindowStyles()
    {
        if (TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == 0) return;
        Win32.AddExStyle(hwnd, Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW, Win32.WS_EX_APPWINDOW);
        Win32.SetCorners(hwnd, round: true);
        Win32.SetBorderColor(hwnd, Win32.DWMWA_COLOR_NONE);
    }
}
