using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Storage.Streams;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>A Fast Pair provider advertising nearby.</summary>
/// <param name="ModelId">The 24-bit Fast Pair model ID as six hex digits (discoverable adverts only).</param>
/// <param name="IsDiscoverable">True when the device is in pairing mode.</param>
public sealed record FastPairAdvertisement(string? ModelId, bool IsDiscoverable, ulong LeAddress, string? LocalName, short Rssi);

/// <summary>
/// Listens for Google Fast Pair advertisements: service data for the 16-bit service UUID 0xFE2C.
/// A device in pairing mode advertises exactly its 3-byte model ID; once paired to an account it
/// advertises a longer, non-discoverable payload instead (Fast Pair specification).
/// </summary>
public sealed class FastPairScanner : IDisposable
{
    private const byte ServiceData16BitUuid = 0x16;
    private const ushort FastPairServiceUuid = 0xFE2C;

    private BluetoothLEAdvertisementWatcher? _watcher;

    /// <summary>Adverts weaker than this are ignored, so only devices close to the PC trigger a pop-up.</summary>
    public short MinimumRssi { get; set; } = -78;

    /// <summary>Raised on a background thread for each nearby discoverable advert.</summary>
    public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen;

    public bool IsRunning => _watcher?.Status == BluetoothLEAdvertisementWatcherStatus.Started;

    public void Start()
    {
        if (_watcher is not null) return;
        try
        {
            _watcher = new BluetoothLEAdvertisementWatcher { ScanningMode = BluetoothLEScanningMode.Active };
            _watcher.Received += OnReceived;
            _watcher.Start();
            Log.Info("Fast Pair scanner started");
        }
        catch (Exception ex)
        {
            Log.Error("Fast Pair scanner could not start", ex);
            _watcher = null;
        }
    }

    public void Stop()
    {
        if (_watcher is null) return;
        try { _watcher.Stop(); } catch { /* already stopped */ }
        _watcher.Received -= OnReceived;
        _watcher = null;
        Log.Info("Fast Pair scanner stopped");
    }

    private void OnReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
    {
        foreach (var section in args.Advertisement.DataSections)
        {
            if (section.DataType != ServiceData16BitUuid || section.Data.Length < 2) continue;
            var data = new byte[section.Data.Length];
            using (var reader = DataReader.FromBuffer(section.Data)) reader.ReadBytes(data);
            if ((data[0] | (data[1] << 8)) != FastPairServiceUuid) continue;

            bool discoverable = data.Length == 5;
            if (!discoverable || args.RawSignalStrengthInDBm < MinimumRssi) return;

            var advert = new FastPairAdvertisement(Convert.ToHexString(data, 2, 3), true, args.BluetoothAddress,
                args.Advertisement.LocalName, args.RawSignalStrengthInDBm);
            DiscoverableDeviceSeen?.Invoke(advert);
            return;
        }
    }

    public void Dispose() => Stop();
}
