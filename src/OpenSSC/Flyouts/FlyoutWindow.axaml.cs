using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Transformation;
using Avalonia.Threading;
using OpenSSC.ViewModels;

namespace OpenSSC.Flyouts;

/// <summary>
/// Windows 11 style OSD flyout. Click-through, never activated, always on top, bottom-centre above the
/// taskbar of the monitor you're working on. One instance is reused: a new notice replaces the current
/// one and restarts the timer, like the system OSD.
/// </summary>
public partial class FlyoutWindow : Window
{
    private static readonly TimeSpan HoldTime = TimeSpan.FromSeconds(2.4);
    private static readonly TimeSpan ExitTime = TimeSpan.FromMilliseconds(260);

    private readonly DispatcherTimer _hold;
    private readonly DispatcherTimer _exit;
    private bool _styled;

    public FlyoutWindow()
    {
        InitializeComponent();
        _hold = new DispatcherTimer { Interval = HoldTime };
        _hold.Tick += (_, _) => { _hold.Stop(); BeginExit(); };
        _exit = new DispatcherTimer { Interval = ExitTime };
        _exit.Tick += (_, _) => { _exit.Stop(); Hide(); };
        Opened += (_, _) => ApplyWindowStyles();
    }

    public void ShowNotice(DeviceNotice notice)
    {
        GlyphText.Text = notice.Glyph;
        bool progress = notice.Progress is not null;
        Track.IsVisible = progress;
        LabelText.IsVisible = !progress;
        LabelText.Text = notice.Text;
        ValueText.Text = notice.Value ?? "";
        ValueText.IsVisible = notice.Value is not null;
        if (progress)
        {
            double p = Math.Clamp(notice.Progress!.Value, 0, 100);
            FillHost.ColumnDefinitions[0].Width = new GridLength(p, GridUnitType.Star);
            FillHost.ColumnDefinitions[1].Width = new GridLength(100 - p, GridUnitType.Star);
        }

        _exit.Stop();
        _hold.Stop();
        if (!IsVisible)
        {
            Surface.Transitions = null;
            Surface.Opacity = 0;
            Surface.RenderTransform = TransformOperations.Parse("translateY(12px)");
            Show();
            ApplyWindowStyles();
            Dispatcher.UIThread.Post(() =>
            {
                Reposition();
                RaiseToTop();
                RestoreTransitions();
                Surface.Opacity = 1;
                Surface.RenderTransform = TransformOperations.Parse("none");
            }, DispatcherPriority.Render);
        }
        else
        {
            Dispatcher.UIThread.Post(() => { Reposition(); RaiseToTop(); }, DispatcherPriority.Render);
            Surface.Opacity = 1;
            Surface.RenderTransform = TransformOperations.Parse("none");
        }
        _hold.Start();
    }

    private void BeginExit()
    {
        Surface.Opacity = 0;
        Surface.RenderTransform = TransformOperations.Parse("translateY(12px)");
        _exit.Start();
    }

    private void RestoreTransitions()
    {
        if (Surface.Transitions is not null) return;
        Surface.Transitions =
        [
            new Avalonia.Animation.DoubleTransition
            {
                Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(167),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            },
            new Avalonia.Animation.TransformOperationsTransition
            {
                Property = RenderTransformProperty, Duration = TimeSpan.FromMilliseconds(250),
                Easing = new Avalonia.Animation.Easings.CubicEaseOut(),
            },
        ];
    }

    private void RaiseToTop()
    {
        if (TryGetPlatformHandle()?.Handle is { } hwnd && hwnd != 0) Win32.BringToTopmost(hwnd);
    }

    /// <summary>Bottom-centre of the screen you're working on, 24 px above the taskbar (as the system OSD).</summary>
    private void Reposition()
    {
        var screen = FlyoutScreens.Current(this);
        if (screen is null) return;
        var area = screen.WorkingArea;
        double scale = screen.Scaling;
        int width = (int)Math.Round(Bounds.Width * scale);
        int height = (int)Math.Round(Bounds.Height * scale);
        int gap = (int)Math.Round(24 * scale);
        Position = new PixelPoint(area.X + (area.Width - width) / 2, area.Bottom - height - gap);
    }

    /// <summary>No activation, no Alt+Tab entry, and mouse input passes straight through.</summary>
    private void ApplyWindowStyles()
    {
        if (TryGetPlatformHandle()?.Handle is not { } hwnd || hwnd == 0) return;
        Win32.AddExStyle(hwnd,
            Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED,
            Win32.WS_EX_APPWINDOW);
        if (!_styled)
        {
            Win32.SetLayeredWindowAttributes(hwnd, 0, 255, Win32.LWA_ALPHA);
            Win32.SetCorners(hwnd, round: true);
            Win32.SetBorderColor(hwnd, Win32.DWMWA_COLOR_NONE);
            _styled = true;
        }
    }
}
