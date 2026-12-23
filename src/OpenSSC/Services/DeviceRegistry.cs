using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Bluetooth.Discovery;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Simulation;
using OpenSSC.ViewModels;

namespace OpenSSC.Services;

/// <summary>A reason no device can connect, in words.</summary>
public sealed record BluetoothProblem(string Title, string Message)
{
    public static BluetoothProblem? For(BluetoothAvailability availability) => availability switch
    {
        BluetoothAvailability.NoAdapter => new("No Bluetooth adapter", "This PC has no Bluetooth adapter, or Windows can't use it. Plug one in, or check it in Device Manager."),
        BluetoothAvailability.Off => new("Bluetooth is off", "Turn Bluetooth on to use your devices."),
        _ => null,
    };
}

/// <summary>
/// The device list: one <see cref="DeviceViewModel"/> per Sony device paired with this PC's
/// Bluetooth adapter, added and removed as Windows pairs and unpairs them. In demo mode the list
/// holds simulated devices instead. Create and use on the UI thread.
/// </summary>
public sealed partial class DeviceRegistry : ObservableObject, IAsyncDisposable
{
    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    private readonly DeviceServices _services;
    private readonly bool _demo;
    private readonly DeviceConnectionOptions? _connection;
    private readonly PairedDeviceWatcher _watcher = new();
    private readonly BluetoothAdapterMonitor _adapter = new();

    /// <param name="connection">Time limits and delays for tests; the app's own when null.</param>
    public DeviceRegistry(AppSettings settings, IDialogService dialogs, bool demo, DeviceConnectionOptions? connection = null)
    {
        _demo = demo;
        _connection = connection;
        _services = new DeviceServices(settings, dialogs, () => demo ? SimulatedProfiles.DemoPcAddress : _adapter.AdapterAddress);
    }

    public ObservableCollection<DeviceViewModel> Devices { get; } = new();

    /// <summary>Why no device can connect, as a title and what to do about it; null while Bluetooth works.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBluetoothProblem), nameof(BluetoothProblemTitle), nameof(BluetoothProblemMessage))]
    private BluetoothProblem? _bluetoothProblem;

    public bool HasBluetoothProblem => BluetoothProblem is not null;
    public string? BluetoothProblemTitle => BluetoothProblem?.Title;
    public string? BluetoothProblemMessage => BluetoothProblem?.Message;

    public bool IsDemo => _demo;

    /// <summary>Raised on the UI thread for every device notice.</summary>
    public event Action<DeviceViewModel, DeviceNotice>? Notice;

    /// <summary>True while a connected device needs Bluetooth scanning to pause.</summary>
    [ObservableProperty] private bool _needsQuietRadio;

    private void UpdateQuietRadio() => NeedsQuietRadio = Devices.Any(d => d.NeedsQuietRadio);

    public async Task StartAsync()
    {
        if (_demo)
        {
            foreach (var endpoint in SimulatedProfiles.DemoEndpoints()) Add(endpoint);
            return;
        }

        _adapter.Changed += () => _ui.Post(_ => OnAdapterChanged(), null);
        await _adapter.StartAsync();

        _watcher.DeviceAdded += device => _ui.Post(_ => Add(device), null);
        _watcher.DeviceRemoved += device => _ui.Post(_ => RemoveAsync(device.Id).LogFailure("Removing a device"), null);
        try
        {
            _watcher.Start();
        }
        catch (Exception ex)
        {
            Log.Error("Could not list the paired devices", ex);
            BluetoothProblem = new("Can't list your devices", "Windows didn't let OpenSSC see the paired Bluetooth devices. Restarting OpenSSC may help; the log has the details.");
        }
    }

    private void OnAdapterChanged()
    {
        bool wasOff = HasBluetoothProblem;
        BluetoothProblem = BluetoothProblem.For(_adapter.Availability);
        if (wasOff && !HasBluetoothProblem) _watcher.OnRadioTurnedOn();
    }

    internal void Add(IDeviceEndpoint endpoint)
    {
        if (Devices.Any(d => d.Id == endpoint.Id)) return;
        var device = new DeviceViewModel(endpoint, _services, _connection);
        // With one device it's clear which one a flyout is about.
        device.Notice += (d, n) => Notice?.Invoke(d, Devices.Any(other => other != d && other.IsConnected) ? n.Naming(d.Name) : n);
        device.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(DeviceViewModel.NeedsQuietRadio)) UpdateQuietRadio();
        };
        Devices.Add(device);
        device.Start();
        Log.Info($"Device list: added \"{endpoint.Name}\"");
    }

    private async Task RemoveAsync(string id)
    {
        if (Devices.FirstOrDefault(d => d.Id == id) is not { } device) return;
        Devices.Remove(device);
        UpdateQuietRadio();
        await device.DisposeAsync();
        Log.Info($"Device list: removed \"{device.Name}\" (unpaired)");
    }

    public async ValueTask DisposeAsync()
    {
        await _watcher.DisposeAsync();
        _adapter.Dispose();
        // All at once: time is short when OpenSSC exits, and one device that hangs mustn't keep the others.
        await Task.WhenAll(Devices.ToList().Select(d => d.DisposeAsync().AsTask()));
        Devices.Clear();
    }
}
