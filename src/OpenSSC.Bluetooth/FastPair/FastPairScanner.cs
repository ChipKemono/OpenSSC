using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>A Fast Pair provider advertising nearby.</summary>
/// <param name="ModelId">The 24-bit Fast Pair model ID as six hex digits (discoverable adverts only).</param>
/// <param name="IsDiscoverable">True when the device is in pairing mode.</param>
/// <param name="IsPublicAddress">
/// True when the advert comes from the device's public address. Many dual-mode devices use the same
/// public address for Bluetooth LE and Classic, so it can be paired directly.
/// </param>
public sealed record FastPairAdvertisement(string? ModelId, bool IsDiscoverable, ulong LeAddress, string? LocalName, short Rssi,
    bool IsPublicAddress = false);

/// <summary>
/// Listens for Google Fast Pair advertisements: service data for the 16-bit service UUID 0xFE2C.
/// A device in pairing mode advertises exactly its 3-byte model ID; once paired to an account it
/// advertises a longer, non-discoverable payload instead (Fast Pair specification).
/// <para>
/// Windows stops an advertisement watcher on its own when the radio is reset, turned off or busy;
/// the scanner then starts again after a short pause, so pop-ups don't stop for good.
/// </para>
/// </summary>
public sealed class FastPairScanner : IDisposable
{
    private const byte ServiceData16BitUuid = 0x16;
    private const ushort FastPairServiceUuid = 0xFE2C;
    private static readonly TimeSpan FirstRestartDelay = TimeSpan.FromSeconds(10), LongestRestartDelay = TimeSpan.FromMinutes(5);
    private const int LoggedDevices = 200;

    private readonly object _gate = new();
    private readonly HashSet<ulong> _logged = [];
    private BluetoothLEAdvertisementWatcher? _watcher;
    private bool _wanted;
    private TimeSpan _restartDelay = FirstRestartDelay;

    /// <summary>Adverts weaker than this are ignored, so only devices near the PC trigger a pop-up.</summary>
    public short MinimumRssi { get; set; } = -85;

    /// <summary>Raised on a background thread for each nearby discoverable advert.</summary>
    public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen;

    public bool IsRunning => _watcher?.Status == BluetoothLEAdvertisementWatcherStatus.Started;

    public void Start()
    {
        lock (_gate)
        {
            _wanted = true;
            if (_watcher is not null) return;
            try
            {
                var watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
                watcher.Received += OnReceived;
                watcher.Stopped += OnStopped;
                watcher.Start();
                _watcher = watcher;
                Log.Info("Fast Pair scanner started");
            }
            catch (Exception ex)
            {
                _watcher = null;
                ScheduleRestart($"could not start ({ex.Message})");
            }
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            _wanted = false;
            _restartDelay = FirstRestartDelay;
            if (_watcher is not { } watcher) return;
            _watcher = null;
            watcher.Received -= OnReceived;
            watcher.Stopped -= OnStopped;
            try { watcher.Stop(); } catch { /* already stopped */ }
            Log.Info("Fast Pair scanner stopped");
        }
    }

    private void OnStopped(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementWatcherStoppedEventArgs args)
    {
        lock (_gate)
        {
            if (_watcher != sender) return; // stopped on purpose
            _watcher = null;
            sender.Received -= OnReceived;
            sender.Stopped -= OnStopped;
            ScheduleRestart($"was stopped by Windows ({args.Error})");
        }
    }

    /// <summary>Tries again later, and less often each time: the radio may be off for hours. Call with the lock held.</summary>
    private void ScheduleRestart(string why)
    {
        var delay = _restartDelay;
        if (delay == FirstRestartDelay) Log.Warn($"Fast Pair scanner {why}; trying again every now and then");
        _restartDelay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, LongestRestartDelay.Ticks));
        RestartAsync(delay).LogFailure("Restarting the Fast Pair scanner");
    }

    private async Task RestartAsync(TimeSpan delay)
    {
        await Task.Delay(delay).ConfigureAwait(false);
        bool restart;
        lock (_gate) restart = _wanted && _watcher is null;
        if (restart) Start();
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        lock (_gate) _restartDelay = FirstRestartDelay; // it works
        foreach (var section in args.Advertisement.DataSections)
        {
            if (section.DataType != ServiceData16BitUuid || section.Data.Length < 2) continue;
            var data = new byte[section.Data.Length];
            using (var reader = DataReader.FromBuffer(section.Data)) reader.ReadBytes(data);
            if ((data[0] | (data[1] << 8)) != FastPairServiceUuid) continue;

            bool discoverable = data.Length == 5;
            bool isPublic = args.BluetoothAddressType == BluetoothAddressType.Public;
            LogFirstSighting(args, data, discoverable, isPublic);
            if (!discoverable || args.RawSignalStrengthInDBm < MinimumRssi) return;

            var advert = new FastPairAdvertisement(Convert.ToHexString(data, 2, 3), true, args.BluetoothAddress,
                args.Advertisement.LocalName, args.RawSignalStrengthInDBm, isPublic);
            DiscoverableDeviceSeen?.Invoke(advert);
            return;
        }
    }

    /// <summary>
    /// One log line per advertising device, so a log shows whether Fast Pair adverts reach the PC at
    /// all and why one didn't lead to a pop-up (not in pairing mode, or too far away). These can be
    /// other people's devices, so their names and addresses are left out.
    /// </summary>
    private void LogFirstSighting(BluetoothLEAdvertisementReceivedEventArgs args, byte[] data, bool discoverable, bool isPublic)
    {
        lock (_gate)
        {
            if (_logged.Count >= LoggedDevices || !_logged.Add(args.BluetoothAddress)) return;
        }
        string kind = discoverable ? $"in pairing mode, model 0x{Convert.ToHexString(data, 2, 3)}" : "not in pairing mode";
        string weak = args.RawSignalStrengthInDBm < MinimumRssi ? $", too far away (below {MinimumRssi} dBm)" : "";
        Log.Info($"Fast Pair advert from {(isPublic ? "public" : "random")} address: {kind}, " +
                 $"{args.RawSignalStrengthInDBm} dBm{weak}");
    }

    public void Dispose() => Stop();
}
