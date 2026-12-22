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
    private MainWindow? _mainWindow;
    private FlyoutWindow? _flyout;
    private NearbyDevicePopup? _nearby;
    private EventWaitHandle? _showSignal;
    private bool _exiting;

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
        _flyout = new FlyoutWindow();
        _nearby = new NearbyDevicePopup();

        _registry = new DeviceRegistry(_settings, dialogs, Program.Options.Demo);
        _registry.Notice += (device, notice) => OnDeviceNotice(device, notice);

        if (!Program.Options.Demo)
        {
            _fastPair = new FastPairService(_settings, new WindowsNearbyDevices());
            _fastPair.DeviceOffered += device =>
            {
                if (!_exiting) _nearby.Offer(device);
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

    private void ShowFlyout(DeviceNotice notice) => _flyout?.ShowNotice(notice);

    private MainWindow ShowMainWindow()
    {
        if (_mainWindow is null)
        {
            _mainWindow = new MainWindow { DataContext = _mainViewModel };
            _mainWindow.Closing += (_, e) =>
            {
                if (_exiting) return;
                // Close to the notification area: the app keeps watching devices for flyouts.
                e.Cancel = true;
                _mainWindow.Hide();
            };
        }
        if (_exiting) return _mainWindow;
        _mainWindow.Show();
        if (_mainWindow.WindowState == WindowState.Minimized) _mainWindow.WindowState = WindowState.Normal;
        _mainWindow.Activate();
        return _mainWindow;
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
