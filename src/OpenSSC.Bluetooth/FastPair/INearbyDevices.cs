namespace OpenSSC.Bluetooth.FastPair;

/// <summary>How a pairing went.</summary>
/// <param name="Problem">When it failed: what happened and what to do, for the user.</param>
public sealed record PairingResult(bool IsPaired, string? Problem = null);

/// <summary>Finds and pairs devices near this PC. The app uses Windows; tests use a stand-in.</summary>
public interface INearbyDevices : IDisposable
{
    /// <summary>Raised on a background thread for each advert of a nearby device in pairing mode.</summary>
    event Action<FastPairAdvertisement>? DiscoverableDeviceSeen;

    void StartScanning();
    void StopScanning();

    /// <summary>Looks for the device behind an advert. Null when none was found in time.</summary>
    Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken);

    /// <summary>
    /// Pairs a device. When Windows and the device both show a number,
    /// <paramref name="confirmPin"/> asks the user whether they are the same.
    /// </summary>
    Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin);
}

/// <summary>Finds and pairs devices through Windows.</summary>
public sealed class WindowsNearbyDevices : INearbyDevices
{
    private readonly FastPairScanner _scanner = new();

    public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen
    {
        add => _scanner.DiscoverableDeviceSeen += value;
        remove => _scanner.DiscoverableDeviceSeen -= value;
    }

    public void StartScanning() => _scanner.Start();
    public void StopScanning() => _scanner.Stop();

    public Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken) =>
        NearbyDeviceFinder.FindAsync(advert, knownModelName, timeout, cancellationToken);

    public Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin) => BluetoothPairing.PairAsync(deviceId, confirmPin);

    public void Dispose() => _scanner.Dispose();
}
