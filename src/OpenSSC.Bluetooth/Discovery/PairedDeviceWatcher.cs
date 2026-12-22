using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace OpenSSC.Bluetooth.Discovery;

/// <summary>
/// Tracks the Sony devices paired with this PC's Bluetooth adapter. Only paired devices are ever
/// reported: when Windows unpairs a device it is removed. A paired device counts as Sony when its
/// cached SDP records contain the Sony control service, or its name matches the model catalogue.
/// Classic and LE entries for the same device are merged into one.
/// <para>Events are raised on a background thread, one at a time.</para>
/// </summary>
public sealed class PairedDeviceWatcher : IDisposable
{
    private const string IsPairedProperty = "System.Devices.Aep.IsPaired";
    private static readonly string[] RequestedProperties = [IsPairedProperty, "System.Devices.Aep.IsConnected"];

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, PairedSonyDevice> _byClassicId = new();
    private readonly Dictionary<string, PairedSonyDevice> _byLeId = new();
    private readonly HashSet<string> _notSony = new();
    private readonly MusicCentreListener _musicCentre = new();
    private DeviceWatcher? _classicWatcher;
    private DeviceWatcher? _leWatcher;

    public event Action<PairedSonyDevice>? DeviceAdded;
    public event Action<PairedSonyDevice>? DeviceRemoved;

    public void Start()
    {
        _classicWatcher = Create(BluetoothDevice.GetDeviceSelectorFromPairingState(true), isLe: false);
        _leWatcher = Create(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true), isLe: true);
        _classicWatcher.Start();
        _leWatcher.Start();
    }

    private DeviceWatcher Create(string selector, bool isLe)
    {
        var watcher = DeviceInformation.CreateWatcher(selector, RequestedProperties, DeviceInformationKind.AssociationEndpoint);
        watcher.Added += (_, info) => Enqueue(() => isLe ? OnLeAddedAsync(info.Id) : OnClassicAddedAsync(info.Id));
        watcher.Removed += (_, update) => Enqueue(() => OnRemovedAsync(update.Id));
        watcher.Updated += (_, update) => Enqueue(() => OnUpdatedAsync(update, isLe));
        return watcher;
    }

    /// <summary>Watcher callbacks are serialised so classic/LE merging never races.</summary>
    private void Enqueue(Func<Task> work) => _ = Task.Run(async () =>
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try { await work().ConfigureAwait(false); }
        catch (Exception ex) { Log.Error("Paired-device watcher", ex); }
        finally { _gate.Release(); }
    });

    private async Task OnClassicAddedAsync(string id)
    {
        if (_byClassicId.ContainsKey(id)) return;
        var device = await BluetoothDevice.FromIdAsync(id);
        if (device is null) return;
        if (!device.DeviceInformation.Pairing.IsPaired)
        {
            device.Dispose();
            return;
        }

        var service = await RfcommTransport.DetectCachedServiceAsync(device);
        string name = device.Name ?? "";
        if (service is null && ModelCatalog.Match(name) is null && ModelCatalog.GuessFamily(name) is null)
        {
            // Not recognisably Sony yet. SDP records may be cached after the first connection,
            // so look again on the next update.
            _notSony.Add(id);
            device.Dispose();
            return;
        }
        _notSony.Remove(id);

        // An LE-only entry for the same device may already be listed: merge it in.
        var leTwin = _byLeId.Values.FirstOrDefault(d => !d.IsClassic && IsSameDevice(d, device.BluetoothAddress, name));
        string? twinLeId = leTwin?.LeDeviceId;
        if (leTwin is not null)
        {
            _byLeId.Remove(leTwin.Id);
            DeviceRemoved?.Invoke(leTwin);
            leTwin.Dispose();
        }

        var sony = new PairedSonyDevice(id, name, device.BluetoothAddress, service, _musicCentre);
        sony.AttachClassic(device);
        _byClassicId[id] = sony;
        if (twinLeId is { } leId && await BluetoothLEDevice.FromIdAsync(leId) is { } le)
        {
            sony.AttachLe(le);
            _byLeId[leId] = sony;
        }

        Log.Info($"Paired Sony device \"{name}\" ({sony.Model?.Model ?? "model not in catalogue"}, " +
                 $"{service?.ToString() ?? "no cached control service"})");
        DeviceAdded?.Invoke(sony);
    }

    private async Task OnLeAddedAsync(string id)
    {
        if (_byLeId.ContainsKey(id)) return;
        var le = await BluetoothLEDevice.FromIdAsync(id);
        if (le is null) return;
        string name = le.Name ?? "";
        if (!le.DeviceInformation.Pairing.IsPaired || (ModelCatalog.Match(name) is null && ModelCatalog.GuessFamily(name) is null))
        {
            le.Dispose();
            return;
        }

        // Prefer the Classic entry of the same device.
        var classic = _byClassicId.Values.FirstOrDefault(d => IsSameDevice(d, le.BluetoothAddress, name));
        if (classic is not null)
        {
            classic.AttachLe(le);
            _byLeId[id] = classic;
            return;
        }

        var sony = new PairedSonyDevice(id, ModelCatalog.StripLePrefix(name), le.BluetoothAddress, null);
        sony.AttachLe(le);
        _byLeId[id] = sony;
        Log.Info($"Paired Sony device \"{name}\" (Bluetooth LE only)");
        DeviceAdded?.Invoke(sony);
    }

    private static bool IsSameDevice(PairedSonyDevice device, ulong address, string name) =>
        device.BluetoothAddress == address ||
        string.Equals(ModelCatalog.StripLePrefix(device.Name), ModelCatalog.StripLePrefix(name), StringComparison.OrdinalIgnoreCase);

    private Task OnUpdatedAsync(DeviceInformationUpdate update, bool isLe)
    {
        bool unpaired = update.Properties.TryGetValue(IsPairedProperty, out var paired) && paired is false;
        if (unpaired) return OnRemovedAsync(update.Id);

        // A device we skipped may now have its SDP records cached.
        if (!isLe && _notSony.Contains(update.Id)) return OnClassicAddedAsync(update.Id);
        return Task.CompletedTask;
    }

    private Task OnRemovedAsync(string id)
    {
        _notSony.Remove(id);
        if (_byClassicId.Remove(id, out var device))
        {
            if (device.LeDeviceId is { } leId) _byLeId.Remove(leId);
            DeviceRemoved?.Invoke(device);
            device.Dispose();
        }
        else if (_byLeId.Remove(id, out var leDevice))
        {
            if (leDevice.IsClassic) leDevice.DetachLe();
            else
            {
                DeviceRemoved?.Invoke(leDevice);
                leDevice.Dispose();
            }
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        foreach (var watcher in new[] { _classicWatcher, _leWatcher })
        {
            try
            {
                if (watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
            }
            catch { /* already stopped */ }
        }
        foreach (var device in _byClassicId.Values.Concat(_byLeId.Values).Distinct()) device.Dispose();
        _byClassicId.Clear();
        _byLeId.Clear();
        _musicCentre.Dispose();
    }
}
