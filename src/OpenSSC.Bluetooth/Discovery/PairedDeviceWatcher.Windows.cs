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
public sealed class PairedDeviceWatcher : IAsyncDisposable
{
    private const string IsPairedProperty = "System.Devices.Aep.IsPaired";
    private static readonly string[] RequestedProperties = [IsPairedProperty, "System.Devices.Aep.IsConnected"];

    private readonly Lock _queueGate = new();
    private Task _queue = Task.CompletedTask;
    private bool _disposed;
    private readonly Dictionary<string, PairedSonyDevice> _byClassicId = new();
    private readonly Dictionary<string, PairedSonyDevice> _byLeId = new();

    /// <summary>Entries that weren't recognisably Sony, or that Windows couldn't open. Looked at again when they change.</summary>
    private readonly HashSet<string> _skipped = new();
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
        watcher.Stopped += (sender, _) =>
        {
            if (!_disposed) Log.Warn($"Windows stopped reporting paired {(isLe ? "Bluetooth LE" : "Bluetooth")} devices ({sender.Status})");
        };
        return watcher;
    }

    /// <summary>Handles one watcher callback after the other, in the order they came, so merging never races.</summary>
    private void Enqueue(Func<Task> work)
    {
        lock (_queueGate)
        {
            if (!_disposed) _queue = RunAfterAsync(_queue, work);
        }
    }

    private static async Task RunAfterAsync(Task previous, Func<Task> work)
    {
        await previous.ConfigureAwait(false);
        try { await Task.Run(work).ConfigureAwait(false); }
        catch (Exception ex) { Log.Error("Paired-device watcher", ex); }
    }

    /// <summary>To call when the Bluetooth radio comes back on: what was offered to devices before is gone then.</summary>
    public void OnRadioTurnedOn() => _musicCentre.OfferAgain();

    private async Task OnClassicAddedAsync(string id)
    {
        if (_byClassicId.ContainsKey(id)) return;
        _skipped.Add(id); // until it is listed
        var device = await BluetoothDevice.FromIdAsync(id);
        if (device is null)
        {
            Log.Warn("Windows couldn't open a paired Bluetooth device; trying again when it changes");
            return;
        }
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
            device.Dispose();
            return;
        }
        _skipped.Remove(id);

        // An LE-only entry for the same device may already be listed: merge it in.
        var (leTwin, _) = FindSame(_byLeId.Values.Where(d => !d.IsClassic), device.BluetoothAddress, name);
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
        if (twinLeId is not null) await AttachTwinAsync(sony, twinLeId);

        Log.Info($"Paired Sony device \"{name}\" ({sony.Model?.Model ?? "model not in catalogue"}, " +
                 $"{service?.ToString() ?? "no cached control service"})");
        DeviceAdded?.Invoke(sony);
    }

    /// <summary>
    /// Gives a Classic entry its Bluetooth LE side. The device works without it, so it is listed even
    /// when Windows can't open that side; the next change to it tries again.
    /// </summary>
    private async Task AttachTwinAsync(PairedSonyDevice sony, string leId)
    {
        try
        {
            if (await BluetoothLEDevice.FromIdAsync(leId) is { } le)
            {
                sony.AttachLe(le);
                _byLeId[leId] = sony;
                return;
            }
            Log.Warn($"[{sony.Name}] Windows couldn't open its Bluetooth LE side");
        }
        catch (Exception ex)
        {
            Log.Warn($"[{sony.Name}] Windows couldn't open its Bluetooth LE side: {ex.Message}");
        }
        _skipped.Add(leId);
    }

    private async Task OnLeAddedAsync(string id)
    {
        if (_byLeId.ContainsKey(id)) return;
        _skipped.Add(id); // until it is listed
        var le = await BluetoothLEDevice.FromIdAsync(id);
        if (le is null)
        {
            Log.Warn("Windows couldn't open a paired Bluetooth LE device; trying again when it changes");
            return;
        }
        string name = le.Name ?? "";
        if (!le.DeviceInformation.Pairing.IsPaired || (ModelCatalog.Match(name) is null && ModelCatalog.GuessFamily(name) is null))
        {
            le.Dispose();
            return;
        }

        // Prefer the Classic entry of the same device.
        var (classic, several) = FindSame(_byClassicId.Values, le.BluetoothAddress, name);
        if (several)
        {
            // It adds nothing the Classic entries can't do, so better to leave it out than to guess.
            Log.Info($"Several paired devices are called \"{name}\"; can't tell which one its Bluetooth LE entry belongs to");
            le.Dispose();
            return;
        }
        _skipped.Remove(id);
        if (classic is not null)
        {
            if (classic.LeDeviceId is { } replaced) _byLeId.Remove(replaced);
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

    /// <summary>
    /// The entry for the same device: the one with this address, or else the only one with this name.
    /// Windows can list a device's Bluetooth LE side under another address.
    /// </summary>
    private static (PairedSonyDevice? Device, bool Several) FindSame(IEnumerable<PairedSonyDevice> devices, ulong address, string name)
    {
        var all = devices.ToList();
        if (all.FirstOrDefault(d => d.BluetoothAddress == address) is { } exact) return (exact, false);
        var named = all.Where(d => string.Equals(ModelCatalog.StripLePrefix(d.Name), ModelCatalog.StripLePrefix(name), StringComparison.OrdinalIgnoreCase)).ToList();
        return named.Count == 1 ? (named[0], false) : (null, named.Count > 1);
    }

    private Task OnUpdatedAsync(DeviceInformationUpdate update, bool isLe)
    {
        bool unpaired = update.Properties.TryGetValue(IsPairedProperty, out var paired) && paired is false;
        if (unpaired) return OnRemovedAsync(update.Id);

        // A device we skipped may now have its SDP records cached, or its name.
        if (!_skipped.Contains(update.Id)) return Task.CompletedTask;
        return isLe ? OnLeAddedAsync(update.Id) : OnClassicAddedAsync(update.Id);
    }

    private Task OnRemovedAsync(string id)
    {
        _skipped.Remove(id);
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

    public async ValueTask DisposeAsync()
    {
        Task queue;
        lock (_queueGate)
        {
            _disposed = true;
            queue = _queue;
        }
        foreach (var watcher in new[] { _classicWatcher, _leWatcher })
        {
            try
            {
                if (watcher?.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) watcher.Stop();
            }
            catch { /* already stopped */ }
        }
        _musicCentre.Dispose();
        try
        {
            await queue.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            Log.Warn("Windows is still busy with a paired device; leaving it");
            return;
        }
        foreach (var device in _byClassicId.Values.Concat(_byLeId.Values).Distinct()) device.Dispose();
        _byClassicId.Clear();
        _byLeId.Clear();
    }
}
