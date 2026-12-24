namespace OpenSSC.Bluetooth.FastPair;

public static class NearbyDevices
{
    /// <summary>The way to find and pair devices on this system.</summary>
    public static INearbyDevices Create() => new WindowsNearbyDevices();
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
