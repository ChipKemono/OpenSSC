namespace OpenSSC.Bluetooth.FastPair;

/// <summary>A Fast Pair provider advertising nearby.</summary>
/// <param name="ModelId">The 24-bit Fast Pair model ID as six hex digits (discoverable adverts only).</param>
/// <param name="IsDiscoverable">True when the device is in pairing mode.</param>
/// <param name="IsPublicAddress">
/// True when the advert comes from the device's public address. Many dual-mode devices use the same
/// public address for Bluetooth LE and Classic, so it can be paired directly.
/// </param>
public sealed record FastPairAdvertisement(string? ModelId, bool IsDiscoverable, ulong LeAddress, string? LocalName, short Rssi,
    bool IsPublicAddress = false)
{
    /// <summary>
    /// Reads one advertised service data section with a 16-bit UUID. Returns false when it isn't Fast
    /// Pair's. <paramref name="modelId"/> is null unless the device is in pairing mode.
    /// </summary>
    public static bool TryReadServiceData(ReadOnlySpan<byte> data, out string? modelId)
    {
        modelId = null;
        if (data is not [0x2C, 0xFE, .. var rest]) return false;
        if (rest.Length == 3) modelId = Convert.ToHexString(rest);
        return true;
    }
}
