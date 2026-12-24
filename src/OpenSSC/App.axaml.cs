using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Services;
using OpenSSC.ViewModels;
using OpenSSC.Views;

namespace OpenSSC;

/// <summary>
/// Composition root: creates the services and view-models, the notification-area icon and the
/// display for notices, and wires them together. OpenSSC keeps running in the notification area when
/// its window is closed, so notices keep coming.
/// </summary>
public partial class App : Application
{
    private IClassicDesktopStyleApplicationLifetime? _desktop;
    private AppSettings _settings = new();
    private DeviceRegistry? _registry;
    private MainWindowViewModel? _mainViewModel;
    private readonly ReusableWindow<MainWindow> _mainWindow;
    private readonly NoticeDisplay _notices;
    private readonly ExitSequence _exit;
    private readonly List<PosixSignalRegistration> _signals = [];

    public App()
    {
        _mainWindow = new(CreateMainWindow);
        _notices = new(() => Dispatcher.UIThread.Post(() => ShowMainWindow()));
        _exit = new(ReleaseDevicesAsync, ShutDown, endProcess: Environment.Exit);
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _desktop = desktop;
            Dispatcher.UIThread.UnhandledException += _exit.OnUnhandledException;
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) => _exit.ReleaseNow();
            StartServices();
            CreateTrayIcon();
            SystemTray.WatchAsync().LogFailure("Looking for a system tray");
            Program.Instance?.Listen(() => Dispatcher.UIThread.Post(() => ShowMainWindow()));
            EndOnSignals();
            if (!Program.Options.StartInBackground) ShowMainWindow();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void StartServices()
    {
        // Demo mode never changes the real settings: its own are kept in memory, and it leaves starting with the system alone.
        _settings = Program.Options.Demo ? new AppSettings() : AppSettings.Load();
        var startup = Program.Options.Demo ? null : StartupRegistration.ForThisApp();
        Log.TraceEnabled = _settings.LogProtocolTraffic;
        _settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.LogProtocolTraffic)) Log.TraceEnabled = _settings.LogProtocolTraffic;
        };

        var dialogs = new DialogService(ShowMainWindow);
        _registry = new DeviceRegistry(dialogs, Program.Options.Demo);
        _registry.Notice += (device, notice) => OnDeviceNotice(device, notice);

        var settingsViewModel = new SettingsViewModel(_settings, notice => _notices.Show(notice, "Test device", null, isOnly: true), _exit.RunAsync, startup);
        _mainViewModel = new MainWindowViewModel(_registry, settingsViewModel);
        _ = _registry.StartAsync();
    }

    private void OnDeviceNotice(DeviceViewModel device, DeviceNotice notice)
    {
        if (_exit.HasStarted) return;
        bool wanted = notice.Kind switch
        {
            NoticeKind.Connected or NoticeKind.Disconnected => _settings.ConnectionFlyouts,
            NoticeKind.LowBattery or NoticeKind.Charging => _settings.BatteryFlyouts,
            NoticeKind.ModeChanged => _settings.ModeFlyouts,
            _ => true,
        };
        Log.Info($"[{device.Name}] notice {notice.Kind}: {notice.Text ?? notice.Value}{(wanted ? "" : " (turned off in settings)")}");
        if (wanted) _notices.Show(notice, device.Name, device.Endpoint.Model?.Category, _registry!.IsOnlyConnected(device));
    }

    private static string AppName => Program.Options.Demo ? "OpenSSC (demo)" : "OpenSSC";

    private MainWindow CreateMainWindow()
    {
        var window = new MainWindow { DataContext = _mainViewModel, Title = AppName };
        WindowMemory.Attach(window, _settings);
        window.Closing += MainWindow.HideInsteadOfClosing;
        return window;
    }

    private MainWindow ShowMainWindow()
    {
        var window = _mainWindow.Get();
        if (_exit.HasStarted) return window;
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
        var quit = new NativeMenuItem("Quit");
        quit.Click += async (_, _) => await _exit.RunAsync();

        var tray = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://OpenSSC/Assets/openssc.ico"))),
            ToolTipText = AppName,
            Menu = new NativeMenu { Items = { open, bluetooth, new NativeMenuItemSeparator(), quit } },
        };
        tray.Clicked += (_, _) => ShowMainWindow();
        TrayIcon.SetIcons(this, new TrayIcons { tray });
    }

    /// <summary>On Linux a desktop can end an app with a signal, and so can Ctrl+C in a terminal. Let go of the devices first then too.</summary>
    private void EndOnSignals()
    {
        if (OperatingSystem.IsWindows()) return;
        foreach (var signal in new[] { PosixSignal.SIGTERM, PosixSignal.SIGINT })
        {
            _signals.Add(PosixSignalRegistration.Create(signal, context =>
            {
                context.Cancel = true;
                Dispatcher.UIThread.Post(() => _exit.RunAsync().LogFailure("Exiting"));
            }));
        }
    }

    private async Task ReleaseDevicesAsync()
    {
        if (_registry is not null) await _registry.DisposeAsync();
    }

    private void ShutDown(int exitCode)
    {
        _notices.Dispose();
        TrayIcon.SetIcons(this, new TrayIcons());
        _desktop?.Shutdown(exitCode);
    }
}
