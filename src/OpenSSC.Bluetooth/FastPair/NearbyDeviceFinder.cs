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
/// <para>
/// When the advert comes from a public address, that is usually the Classic address too, so the
/// device is looked up there first, with no search at all.
/// </para>
/// </summary>
public static class NearbyDeviceFinder
{
    public static async Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (advert.IsPublicAddress && await FromPublicAddressAsync(advert) is { } direct) return direct;
        cancellationToken.ThrowIfCancellationRequested();
        return await SearchAsync(advert, knownModelName, timeout, cancellationToken);
    }

    private static async Task<NearbyDevice?> FromPublicAddressAsync(FastPairAdvertisement advert)
    {
        try
        {
            using var device = await BluetoothDevice.FromBluetoothAddressAsync(advert.LeAddress);
            if (device is null || device.DeviceInformation.Pairing.IsPaired) return null;
            var model = ModelCatalog.Match(device.Name) ?? ModelCatalog.Match(advert.LocalName);
            if (model is null && ModelCatalog.GuessFamily(device.Name) is null) return null;
            Log.Info($"Fast Pair: found \"{device.Name}\" at the advertised address");
            return new NearbyDevice(device.DeviceId, string.IsNullOrWhiteSpace(device.Name) ? model?.DisplayName ?? "Sony device" : device.Name,
                model, advert.ModelId);
        }
        catch (Exception ex)
        {
            Log.Info($"Fast Pair: no Classic device at the advertised address ({ex.GetType().Name}); searching instead");
            return null;
        }
    }

    private static async Task<NearbyDevice?> SearchAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken)
    {
        string? leName = string.IsNullOrWhiteSpace(advert.LocalName) ? null : ModelCatalog.StripLePrefix(advert.LocalName);
        var candidates = new List<DeviceInformation>();
        var best = new TaskCompletionSource<DeviceInformation?>(TaskCreationOptions.RunContinuationsAsynchronously);

        bool IsExact(string name) =>
            (leName is not null && name.Equals(leName, StringComparison.OrdinalIgnoreCase)) ||
            (knownModelName is not null && ModelCatalog.Match(name)?.Model == knownModelName);

        var watcher = DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromPairingState(false), null,
            DeviceInformationKind.AssociationEndpoint);
        var seen = new Dictionary<string, DeviceInformation>();
        void Consider(DeviceInformation info)
        {
            if (string.IsNullOrWhiteSpace(info.Name) || info.Name.StartsWith("LE_", StringComparison.OrdinalIgnoreCase)) return;
            if (IsExact(info.Name)) best.TrySetResult(info);
            else if (ModelCatalog.Match(info.Name) is not null)
                lock (candidates) if (candidates.All(c => c.Id != info.Id)) candidates.Add(info);
        }
        watcher.Added += (_, info) =>
        {
            lock (seen) seen[info.Id] = info;
            Consider(info);
        };
        // A device found by the search often gets its name a moment later, in an update.
        watcher.Updated += (_, update) =>
        {
            DeviceInformation? info;
            lock (seen) seen.TryGetValue(update.Id, out info);
            if (info is null) return;
            info.Update(update);
            Consider(info);
        };

        watcher.Start();
        try
        {
            await best.Task.WaitAsync(timeout, cancellationToken);
        }
        catch (TimeoutException) { /* decide with what was seen */ }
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
