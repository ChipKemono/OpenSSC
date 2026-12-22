using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OpenSSC.ViewModels;

namespace OpenSSC.Flyouts;

/// <summary>
/// "New device nearby" pop-up for Google Fast Pair, bottom-right where Windows shows notifications.
/// Unlike the OSD flyouts it takes clicks, but it never takes the focus by itself: only when the user
/// switches to it with Alt+Tab or the taskbar.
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
            // Not while pairing, not under the pointer, and not while it's being used with the keyboard.
            if (_current is { IsBusy: false } && !IsPointerOver && !IsInForeground) Dismiss();
        };
        Opened += (_, _) => ApplyWindowStyles();
        Activated += (_, _) => FocusFirstAction();
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            _current?.DismissCommand.Execute(null);
        };
        Closing += (_, e) =>
        {
            // Closed by the user (Alt+F4, the taskbar): only dismiss it, because the window is used again for the next offer.
            if (e.IsProgrammatic || e.CloseReason != WindowCloseReason.WindowClosing) return;
            e.Cancel = true;
            _current?.DismissCommand.Execute(null);
        };
    }

    private bool IsInForeground => TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0 && Win32.GetForegroundWindow() == hwnd;

    public void Offer(NearbyDeviceViewModel device)
    {
        if (_current is { IsBusy: true }) return; // it is being paired
        _hiding?.Dispose();
        _hiding = null;
        if (_current is not null)
        {
            _current.DismissRequested -= OnDismissRequested;
            _current.PropertyChanged -= OnDevicePropertyChanged;
        }
        _current = device;
        device.DismissRequested += OnDismissRequested;
        device.PropertyChanged += OnDevicePropertyChanged;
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

    /// <summary>
    /// The button that had the focus disappears when pairing starts, so the focus goes to the next one offered.
    /// Not to "Yes" or "No": a key pressed too early must not answer the question about the number.
    /// </summary>
    private void OnDevicePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NearbyDeviceViewModel.IsIdle)) Dispatcher.UIThread.Post(FocusFirstAction);
    }

    private void FocusFirstAction()
    {
        if (!IsActive || _current is not { IsBusy: false } || FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true } and not Window) return;
        Actions.Children.OfType<Button>().FirstOrDefault(b => b.IsVisible)?.Focus(NavigationMethod.Tab);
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
        // Neither a click nor another window closing activates it. As a taskbar window it's still in Alt+Tab.
        Win32.AddExStyle(hwnd, Win32.WS_EX_NOACTIVATE);
        Win32.SetCorners(hwnd, round: true);
        Win32.SetBorderColor(hwnd, Win32.DWMWA_COLOR_NONE);
    }
}
