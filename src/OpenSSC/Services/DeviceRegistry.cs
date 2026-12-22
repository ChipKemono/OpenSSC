using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Bluetooth.Discovery;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Simulation;
using OpenSSC.ViewModels;

namespace OpenSSC.Services;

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
    private readonly PairedDeviceWatcher _watcher = new();
    private readonly BluetoothAdapterMonitor _adapter = new();

    public DeviceRegistry(AppSettings settings, IDialogService dialogs, bool demo)
    {
        _demo = demo;
        _services = new DeviceServices(settings, dialogs, () => demo ? SimulatedProfiles.DemoPcAddress : _adapter.AdapterAddress);
    }

    public ObservableCollection<DeviceViewModel> Devices { get; } = new();

    /// <summary>False when the PC has no Bluetooth adapter or its radio is off.</summary>
    [ObservableProperty] private bool _isBluetoothAvailable = true;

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

        await _adapter.StartAsync();
        IsBluetoothAvailable = _adapter.HasAdapter && _adapter.IsRadioOn;
        _adapter.Changed += () => _ui.Post(_ => IsBluetoothAvailable = _adapter.HasAdapter && _adapter.IsRadioOn, null);

        _watcher.DeviceAdded += device => _ui.Post(_ => Add(device), null);
        _watcher.DeviceRemoved += device => _ui.Post(_ => _ = RemoveAsync(device.Id), null);
        _watcher.Start();
    }

    private void Add(IDeviceEndpoint endpoint)
    {
        if (Devices.Any(d => d.Id == endpoint.Id)) return;
        var device = new DeviceViewModel(endpoint, _services);
        device.Notice += (d, n) => Notice?.Invoke(d, n);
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
        _watcher.Dispose();
        _adapter.Dispose();
        foreach (var device in Devices.ToList()) await device.DisposeAsync();
        Devices.Clear();
    }
}
