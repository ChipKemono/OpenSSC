using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Diagnostics;
using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.FastPair;

public static class NearbyDevices
{
    /// <summary>The way to find and pair devices on this system.</summary>
    public static INearbyDevices Create() => new BlueZNearbyDevices(BlueZBus.Shared);
}

/// <summary>
/// Finds and pairs devices through BlueZ.
/// <para>
/// A search takes most of the radio's time, which makes sound stutter. So OpenSSC listens for Fast Pair
/// adverts in short bursts, and not at all while a Bluetooth audio device is connected. Adverts that
/// another program's search picks up, such as the Bluetooth settings', are used too.
/// </para>
/// </summary>
/// <param name="pause">Time between two bursts, for tests; the default when null.</param>
internal sealed class BlueZNearbyDevices(BlueZBus bus, TimeSpan? pause = null) : INearbyDevices
{
    private static readonly TimeSpan Burst = TimeSpan.FromSeconds(4), DefaultPause = TimeSpan.FromSeconds(16);
    private const short MinimumRssi = -85;
    private const int LoggedDevices = 200;

    private readonly TimeSpan _pause = pause ?? DefaultPause;

    /// <summary>
    /// One search at a time: BlueZ has one filter for the whole connection. Pairing keeps searches away
    /// as well, and doesn't wait for one: the user has pressed a button.
    /// </summary>
    private readonly SemaphoreSlim _radio = new(1, 1);
    private CancellationTokenSource? _search;
    private int _pairings;
    private readonly Lock _gate = new();
    private readonly HashSet<string> _logged = [];
    private CancellationTokenSource? _scanning;

    public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen;

    public void StartScanning()
    {
        lock (_gate)
        {
            if (_scanning is not null) return;
            _scanning = new CancellationTokenSource();
            ScanAsync(_scanning.Token).LogFailure("Listening for Fast Pair devices");
        }
    }

    public void StopScanning()
    {
        lock (_gate)
        {
            if (_scanning is null) return;
            _scanning.Cancel();
            _scanning = null;
        }
        Log.Info("Fast Pair scanner stopped");
    }

    private async Task ScanAsync(CancellationToken ct)
    {
        await bus.StartAsync().WaitAsync(ct).ConfigureAwait(false);
        Log.Info("Fast Pair scanner started");
        bool wasQuiet = false, failed = false;
        bus.Changed += OnChanged;
        try
        {
            while (true)
            {
                bool quiet = bus.Devices.Any(d => d.IsConnected && d.Services.Contains(BlueZDevice.AudioSink));
                if (quiet && !wasQuiet) Log.Info("Fast Pair scanner waits: a Bluetooth audio device is connected, and scanning can make its sound stutter");
                wasQuiet = quiet;
                try
                {
                    if (!quiet && bus.Adapter is { IsPowered: true } adapter) await SearchAsync(adapter.Path, "le", static () => false, Burst, ct).ConfigureAwait(false);
                    failed = false;
                }
                catch (DBusErrorReplyException ex)
                {
                    if (!failed) Log.Warn($"Fast Pair scanner could not search ({ex.Message}); trying again every now and then");
                    failed = true;
                }
                await Task.Delay(_pause, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            bus.Changed -= OnChanged;
        }
    }

    private void OnChanged(BlueZChange change)
    {
        // The signal strength comes with every advert. The data stays with the device after its last one.
        if (change.Interface != BlueZBus.DeviceInterface || !change.Values.ContainsKey("RSSI")) return;
        if (bus.Device(change.Path) is not { FastPairData: { } data, Rssi: { } rssi } device) return;
        if (!FastPairAdvertisement.TryReadServiceData([0x2C, 0xFE, .. data], out var modelId)) return;

        LogFirstSighting(device, modelId, rssi);
        if (modelId is null || device.IsPaired || rssi < MinimumRssi) return;
        DiscoverableDeviceSeen?.Invoke(new(modelId, true, device.Address, device.Name, rssi, device.HasPublicAddress));
    }

    /// <summary>
    /// One log line per advertising device, so a log shows whether Fast Pair adverts reach the PC at
    /// all and why one didn't lead to a pop-up. These can be other people's devices, so their names and
    /// addresses are left out.
    /// </summary>
    private void LogFirstSighting(BlueZDevice device, string? modelId, short rssi)
    {
        lock (_gate)
            if (_logged.Count >= LoggedDevices || !_logged.Add(device.Path)) return;
        string kind = modelId is not null ? $"in pairing mode, model 0x{modelId}" : "not in pairing mode";
        string weak = rssi < MinimumRssi ? $", too far away (below {MinimumRssi} dBm)" : "";
        Log.Info($"Fast Pair advert from {(device.HasPublicAddress ? "public" : "random")} address: {kind}, {rssi} dBm{weak}");
    }

    /// <summary>Searches until the condition holds, the time is up, or the user starts pairing.</summary>
    /// <param name="transport">"le" or "bredr" (Bluetooth Classic).</param>
    private async Task SearchAsync(string adapter, string transport, Func<bool> done, TimeSpan time, CancellationToken ct)
    {
        await _radio.WaitAsync(ct).ConfigureAwait(false);
        using var search = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            lock (_gate)
            {
                if (_pairings > 0) return;
                _search = search;
            }
            await SearchNowAsync(adapter, transport, done, time, search.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* for pairing */ }
        finally
        {
            lock (_gate) _search = null;
            _radio.Release();
        }
    }

    private async Task SearchNowAsync(string adapter, string transport, Func<bool> done, TimeSpan time, CancellationToken ct)
    {
        await bus.CallAsync(adapter, BlueZBus.AdapterInterface, "SetDiscoveryFilter", "a{sv}",
            (ref MessageWriter w) => w.WriteDictionary(new Dictionary<string, VariantValue> { ["Transport"] = transport }), ct).ConfigureAwait(false);
        await bus.CallAsync(adapter, BlueZBus.AdapterInterface, "StartDiscovery", ct).ConfigureAwait(false);
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timer.CancelAfter(time);
        try { await bus.WaitUntilAsync(done, timer.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* the time is up */ }
        finally
        {
            try { await bus.CallAsync(adapter, BlueZBus.AdapterInterface, "StopDiscovery", CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception ex) when (ex is DBusExceptionBase or TimeoutException) { /* the adapter may be off or gone */ }
        }
    }

    /// <summary>
    /// Fast Pair doesn't reveal the device's Classic address (that needs Google's keys), so this
    /// searches for the unpaired Sony device that fits the advert: the same address, the same name, or
    /// the model that was behind this advert before. Otherwise the only Sony device in pairing range.
    /// </summary>
    public async Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (bus.Adapter is not { IsPowered: true } adapter) return null;
        string? leName = string.IsNullOrWhiteSpace(advert.LocalName) ? null : ModelCatalog.StripLePrefix(advert.LocalName);

        bool IsExact(BlueZDevice d) =>
            (advert.IsPublicAddress && d.Address == advert.LeAddress) ||
            (leName is not null && d.Name!.Equals(leName, StringComparison.OrdinalIgnoreCase)) ||
            (knownModelName is not null && ModelCatalog.Match(d.Name)?.Model == knownModelName);

        // Once seen, a device counts, also when it goes quiet before the search ends.
        var seen = new Dictionary<string, BlueZDevice>();
        BlueZDevice? exact = null;
        bool Look()
        {
            lock (seen)
            {
                foreach (var device in bus.Devices)
                {
                    if (device is not { IsClassic: true, IsPaired: false, Rssi: not null } || device.Adapter != adapter.Path) continue;
                    if (ModelCatalog.Match(device.Name) is null && ModelCatalog.GuessFamily(device.Name) is null) continue;
                    seen[device.Path] = device;
                    if (IsExact(device)) exact ??= device;
                }
                return exact is not null;
            }
        }

        await SearchAsync(adapter.Path, "bredr", Look, timeout, cancellationToken).ConfigureAwait(false);
        BlueZDevice? found;
        lock (seen)
        {
            var models = seen.Values.Where(d => ModelCatalog.Match(d.Name) is not null).ToList();
            found = exact ?? (models is [var only] ? only : null);
            if (found is null && models.Count > 1) Log.Info($"Fast Pair: {models.Count} unpaired Sony devices nearby, can't tell which one advertised");
        }
        return found is null ? null : new NearbyDevice(found.Path, found.Name!, ModelCatalog.Match(found.Name), advert.ModelId);
    }

    public async Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin)
    {
        lock (_gate)
        {
            _pairings++;
            _search?.Cancel();
        }
        await _radio.WaitAsync().ConfigureAwait(false);
        try
        {
            // BlueZ forgets a device it hasn't seen for half a minute, and the pop-up can be open for longer.
            if (bus.Device(deviceId) is null && bus.Adapter is { IsPowered: true } adapter)
                await SearchNowAsync(adapter.Path, "bredr", () => bus.Device(deviceId) is not null, TimeSpan.FromSeconds(15), CancellationToken.None).ConfigureAwait(false);
            return await BluetoothPairing.PairAsync(bus, deviceId, confirmPin).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate) _pairings--;
            _radio.Release();
        }
    }

    public void Dispose() => StopScanning();
}
