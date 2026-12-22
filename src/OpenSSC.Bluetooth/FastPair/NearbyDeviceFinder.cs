using OpenSSC.Core.Catalog;
using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace OpenSSC.Bluetooth.FastPair;

/// <summary>An unpaired Sony device found nearby, ready to pair through Windows.</summary>
public sealed record NearbyDevice(string Id, string Name, ModelInfo? Model, string? FastPairModelId);

/// <summary>
/// Turns a Fast Pair advert into a pairable Bluetooth Classic device. The provider's Classic
/// address is only revealed through Fast Pair's encrypted key-based pairing, which needs Google's
/// per-model keys, so OpenSSC runs a short Classic inquiry instead and picks the unpaired Sony
/// device whose name matches what the advert (or an earlier pairing of the same model) told us.
/// </summary>
public static class NearbyDeviceFinder
{
    public static async Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout)
    {
        string? leName = string.IsNullOrWhiteSpace(advert.LocalName) ? null : ModelCatalog.StripLePrefix(advert.LocalName);
        var candidates = new List<DeviceInformation>();
        var best = new TaskCompletionSource<DeviceInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);

        bool IsExact(string name) =>
            (leName is not null && name.Equals(leName, StringComparison.OrdinalIgnoreCase)) ||
            (knownModelName is not null && ModelCatalog.Match(name)?.Model == knownModelName);

        var watcher = DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromPairingState(false), null,
            DeviceInformationKind.AssociationEndpoint);
        watcher.Added += (_, info) =>
        {
            if (string.IsNullOrWhiteSpace(info.Name) || info.Name.StartsWith("LE_", StringComparison.OrdinalIgnoreCase)) return;
            if (IsExact(info.Name)) best.TrySetResult(info);
            else if (ModelCatalog.Match(info.Name) is not null) lock (candidates) candidates.Add(info);
        };

        watcher.Start();
        try
        {
            await Task.WhenAny(best.Task, Task.Delay(timeout));
        }
        finally
        {
            try { watcher.Stop(); } catch { /* already stopped */ }
        }

        DeviceInformation? found = best.Task.IsCompleted ? best.Task.Result : null;
        if (found is null)
        {
            lock (candidates)
            {
                // Without a name to go on, only offer a device when exactly one Sony device is in pairing range.
                if (candidates.Count == 1) found = candidates[0];
                else if (candidates.Count > 1) Log.Info($"Fast Pair: {candidates.Count} unpaired Sony devices nearby, can't tell which one advertised");
            }
        }
        return found is null ? null : new NearbyDevice(found.Id, found.Name, ModelCatalog.Match(found.Name), advert.ModelId);
    }
}
