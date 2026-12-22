using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Flyouts;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC;

/// <summary>
/// Composition root: creates the services and view-models, the notification-area icon and the
/// flyout windows, and wires them together. OpenSSC keeps running in the notification area when
/// its window is closed, so flyouts keep working.
/// </summary>
public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private AppSettings _settings = new();
    private DeviceRegistry? _registry;
    private FastPairService? _fastPair;
    private MainWindowViewModel? _mainViewModel;
    private readonly ReusableWindow<MainWindow> _mainWindow;
    private readonly ReusableWindow<FlyoutWindow> _flyout = new(() => new FlyoutWindow());
    private readonly ReusableWindow<NearbyDevicePopup> _nearby = new(() => new NearbyDevicePopup());
    private EventWaitHandle? _showSignal;
    private bool _exiting;

    public App() => _mainWindow = new(CreateMainWindow);

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            StartServices();
            CreateTrayIcon();
            ListenForSecondInstance();
            if (!Program.Options.StartInBackground) ShowMainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void StartServices()
    {
        // Demo mode keeps its settings in memory so it never changes the real ones.
        _settings = Program.Options.Demo ? new AppSettings() : AppSettings.Load();
        Log.TraceEnabled = _settings.LogProtocolTraffic;
        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.LogProtocolTraffic)) Log.TraceEnabled = _settings.LogProtocolTraffic;
        };

        var dialogs = new DialogService(ShowMainWindow);
        _registry = new DeviceRegistry(_settings, dialogs, Program.Options.Demo);
        _registry.Notice += (device, notice) => OnDeviceNotice(device, notice);

        if (!Program.Options.Demo)
        {
            _fastPair = new FastPairService(_settings, new WindowsNearbyDevices());
            _fastPair.DeviceOffered += device =>
            {
                if (!_exiting) _nearby.Get().Offer(device);
            };
            _fastPair.Apply();
            _registry.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(DeviceRegistry.NeedsQuietRadio)) _fastPair.SetPaused(_registry.NeedsQuietRadio);
                else if (e.PropertyName == nameof(DeviceRegistry.HasBluetoothProblem) && !_registry.HasBluetoothProblem) _fastPair.Apply();
            };
        }

        var settingsViewModel = new SettingsViewModel(_settings, ShowFlyout, ExitAsync);
        _mainViewModel = new MainWindowViewModel(_registry, settingsViewModel);
        _ = _registry.StartAsync();
    }

    private void OnDeviceNotice(DeviceViewModel device, DeviceNotice notice)
    {
        if (_exiting) return;
        bool wanted = notice.Kind switch
        {
            NoticeKind.Connected or NoticeKind.Disconnected => _settings.ConnectionFlyouts,
            NoticeKind.LowBattery or NoticeKind.Charging => _settings.BatteryFlyouts,
            NoticeKind.ModeChanged => _settings.ModeFlyouts,
            _ => true,
        };
        Log.Info($"[{device.Name}] notice {notice.Kind}: {notice.Text ?? notice.Value}{(wanted ? "" : " (flyout off)")}");
        if (wanted) ShowFlyout(notice);
    }

    private void ShowFlyout(DeviceNotice notice) => _flyout.Get().ShowNotice(notice);

    private MainWindow CreateMainWindow()
    {
        var window = new MainWindow { DataContext = _mainViewModel };
        window.Closing += MainWindow.HideInsteadOfClosing;
        return window;
    }

    private MainWindow ShowMainWindow()
    {
        var window = _mainWindow.Get();
        if (_exiting) return window;
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
        return window;
    }

    private void CreateTrayIcon()
    {
        var open = new NativeMenuItem("Open OpenSSC");
        open.Click += (_, _) => ShowMainWindow();
        var bluetooth = new NativeMenuItem("Bluetooth settings");
        bluetooth.Click += (_, _) => SystemLinks.OpenBluetoothSettings();
        var exit = new NativeMenuItem("Exit");
        exit.Click += async (_, _) => await ExitAsync();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenSSC/Assets/openssc.ico"))),
            ToolTipText = Program.Options.Demo ? "OpenSSC (demo)" : "OpenSSC",
            Menu = new NativeMenu { Items = { open, bluetooth, new NativeMenuItemSeparator(), exit } },
        };
        tray.Clicked += (_, _) => ShowMainWindow();
        TrayIcon.SetIcons(this, new TrayIcons { tray });
    }

    /// <summary>A second launch signals this instance to show its window, then exits.</summary>
    private void ListenForSecondInstance()
    {
        _showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
        var thread = new Thread(() =>
        {
            while (_showSignal.WaitOne())
            {
                if (_exiting) return;
                Dispatcher.UIThread.Post(() => ShowMainWindow());
            }
        }) { IsBackground = true, Name = "OpenSSC single instance" };
        thread.Start();
    }

    private async Task ExitAsync()
    {
        if (_exiting) return;
        _exiting = true;
        Log.Info("OpenSSC exiting");
        _fastPair?.Dispose();
        if (_registry is not null) await _registry.DisposeAsync();
        TrayIcon.SetIcons(this, new TrayIcons());
        _desktop?.Shutdown();
    }
}
