using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Bluetooth.Discovery;

/// <summary>
/// Tracks the Sony devices paired with this PC. Only paired devices are ever reported: when a device is
/// unpaired it is removed. A paired device counts as Sony when BlueZ knows it to have the Sony control
/// service, or its name matches the model catalogue.
/// <para>
/// BlueZ usually has one object for a device with both Bluetooth Classic and LE. When the LE side uses
/// another address it is a second object, which is merged into the first.
/// </para>
/// <para>Events are raised on a background thread, one at a time.</para>
/// </summary>
public sealed class PairedDeviceWatcher : IAsyncDisposable
{
    private readonly BlueZBus _bus;
    private readonly MusicCentreListener _musicCentre;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, PairedSonyDevice> _listed = [];
    private readonly HashSet<string> _ambiguous = [];
    private int _epoch;
    private bool _disposed;

    public PairedDeviceWatcher() : this(BlueZBus.Shared) { }

    internal PairedDeviceWatcher(BlueZBus bus)
    {
        _bus = bus;
        _musicCentre = new MusicCentreListener(bus);
    }

    public event Action<PairedSonyDevice>? DeviceAdded;
    public event Action<PairedSonyDevice>? DeviceRemoved;

    /// <summary>Call it after the <see cref="BluetoothAdapterMonitor"/> has started, which connects to the bus.</summary>
    public void Start()
    {
        if (!_bus.IsConnected) throw new InvalidOperationException("There is no connection to the D-Bus system bus.");
        _epoch = _bus.Epoch;
        _bus.Changed += OnChanged;
        Update();
    }

    /// <summary>To call when the Bluetooth radio comes back on: what was offered to devices before may be gone then.</summary>
    public void OnRadioTurnedOn() => _musicCentre.OfferAgain();

    private void OnChanged(BlueZChange change)
    {
        if (!BlueZDevice.IsAboutPairedDevice(change)) return;
        Update();
        if (_epoch == _bus.Epoch) return;
        _epoch = _bus.Epoch;
        _musicCentre.OfferAgain();
    }

    /// <summary>
    /// Works out which devices should be listed and brings the list in line. Looking at everything each
    /// time means it doesn't matter in which order BlueZ reports a device, its name and its services.
    /// </summary>
    private void Update()
    {
        lock (_gate)
        {
            if (_disposed) return;
            var wanted = FindSonyDevices();
            foreach (var path in _listed.Keys.Except(wanted.Keys).ToList())
            {
                _listed.Remove(path, out var gone);
                DeviceRemoved?.Invoke(gone!);
                gone!.Dispose();
            }
            foreach (var (path, (device, twin)) in wanted)
            {
                if (_listed.TryGetValue(path, out var known))
                {
                    known.Update(device, twin);
                    continue;
                }
                var sony = PairedSonyDevice.Create(_bus, device, twin, _musicCentre);
                _listed[path] = sony;
                Log.Info($"Paired Sony device \"{sony.Name}\" ({sony.Model?.Model ?? "model not in catalogue"}, " +
                         $"{(device.IsClassic ? sony.RfcommService?.ToString() ?? "no known control service" : "Bluetooth LE only")})");
                DeviceAdded?.Invoke(sony);
            }
        }
    }

    private Dictionary<string, (BlueZDevice Device, BlueZDevice? Twin)> FindSonyDevices()
    {
        var paired = _bus.Devices.Where(d => d.IsPaired).ToList();
        // With two adapters a device can be paired with both. Show the one in use.
        var classic = paired.Where(d => d.IsClassic && (IsSony(d) || RfcommTransport.FindService(d) is not null))
            .GroupBy(d => d.Address).Select(same => same.FirstOrDefault(d => d.IsConnected) ?? same.First()).ToList();
        var result = classic.ToDictionary(d => d.Path, d => (d, (BlueZDevice?)null));

        foreach (var le in paired.Where(d => !d.IsClassic && IsSony(d)))
        {
            var sameName = classic.Where(d => string.Equals(ModelCatalog.StripLePrefix(d.Name ?? ""), ModelCatalog.StripLePrefix(le.Name ?? ""), StringComparison.OrdinalIgnoreCase)).ToList();
            if (sameName is [var one]) result[one.Path] = (one, le);
            else if (sameName.Count == 0) result[le.Path] = (le, null);
            // It adds nothing the Classic entries can't do, so better to leave it out than to guess.
            else if (_ambiguous.Add(le.Path)) Log.Info($"Several paired devices are called \"{le.Name}\"; can't tell which one its Bluetooth LE entry belongs to");
        }
        return result;
    }

    /// <summary>By its name, or because it is listed already: giving a device another name doesn't take it off the list.</summary>
    private bool IsSony(BlueZDevice device) =>
        ModelCatalog.Match(device.Name) is not null || ModelCatalog.GuessFamily(device.Name) is not null || _listed.ContainsKey(device.Path);

    public ValueTask DisposeAsync()
    {
        _bus.Changed -= OnChanged;
        lock (_gate)
        {
            _disposed = true;
            foreach (var device in _listed.Values) device.Dispose();
            _listed.Clear();
        }
        _musicCentre.Dispose();
        return ValueTask.CompletedTask;
    }
}
