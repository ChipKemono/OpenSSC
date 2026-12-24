using Tmds.DBus.Protocol;

namespace OpenSSC.Bluetooth.BlueZ;

/// <summary>A Bluetooth adapter as BlueZ describes it.</summary>
internal sealed record BlueZAdapter(string Path, string Address, bool IsPowered)
{
    public static BlueZAdapter From(string path, IReadOnlyDictionary<string, VariantValue> values) =>
        new(path, values.Text("Address") ?? "", values.Flag("Powered"));
}

/// <summary>A device as BlueZ describes it: paired, or seen in a search a moment ago.</summary>
/// <param name="Name">The name the device gave itself, or else the one the user gave it here. Null when neither is known.</param>
/// <param name="IsClassic">It uses Bluetooth Classic, perhaps next to Bluetooth LE.</param>
/// <param name="IsConnected">For a Classic device: over Classic. Its Bluetooth LE side can be connected without it.</param>
/// <param name="Services">The services BlueZ has cached.</param>
/// <param name="ServicesResolved">Reading the services has finished on this connection.</param>
/// <param name="Rssi">Signal strength; only known while a search is running and the device is in range.</param>
/// <param name="FastPairData">What it advertises for Google Fast Pair, if anything.</param>
internal sealed record BlueZDevice(string Path, string Adapter, ulong Address, bool HasPublicAddress, string? Name, bool IsClassic, bool IsPaired,
    bool IsConnected, IReadOnlyList<Guid> Services, bool ServicesResolved, short? Rssi, byte[]? FastPairData)
{
    private const string FastPairService = "0000fe2c-0000-1000-8000-00805f9b34fb";

    public static readonly Guid AudioSink = new("0000110b-0000-1000-8000-00805f9b34fb");

    /// <summary>The properties this record is made of that matter for a paired device; the others change all the time during a search.</summary>
    public static bool IsAboutPairedDevice(BlueZChange change) =>
        change.Kind == BlueZChangeKind.Reset ||
        (change.Interface is BlueZBus.DeviceInterface or BlueZBus.ClassicBearerInterface &&
         (change.Kind != BlueZChangeKind.Updated || change.Values.Keys.Any(k => k is "Paired" or "Connected" or "UUIDs" or "Name" or "Alias" or "Class" or "ServicesResolved")));

    public static BlueZDevice? From(string path, IReadOnlyDictionary<string, Dictionary<string, VariantValue>> interfaces)
    {
        if (!interfaces.TryGetValue(BlueZBus.DeviceInterface, out var values)) return null;
        if (!BluetoothAddressFormat.TryParse(values.Text("Address") ?? "", out ulong address)) return null;

        // A device that was only ever seen over Bluetooth LE has no class of device.
        bool isClassic = values.ContainsKey("Class");
        // Newer versions of BlueZ say it for each kind of connection.
        bool isConnected = isClassic && interfaces.TryGetValue(BlueZBus.ClassicBearerInterface, out var bearer) && bearer.ContainsKey("Connected")
            ? bearer.Flag("Connected")
            : values.Flag("Connected");
        return new(path, values.TryGetValue("Adapter", out var adapter) && adapter.Type == VariantValueType.ObjectPath ? adapter.GetObjectPathAsString() : "",
            address, values.Text("AddressType") != "random", values.Text("Name") ?? values.Text("Alias"), isClassic, values.Flag("Paired"), isConnected,
            [.. values.Texts("UUIDs").Select(u => Guid.TryParse(u, out var id) ? id : Guid.Empty)], values.Flag("ServicesResolved"),
            values.TryGetValue("RSSI", out var rssi) && rssi.Type == VariantValueType.Int16 ? rssi.GetInt16() : null, ReadFastPair(values));
    }

    private static byte[]? ReadFastPair(Dictionary<string, VariantValue> values)
    {
        if (!values.TryGetValue("ServiceData", out var all) || all.Type != VariantValueType.Dictionary) return null;
        for (int i = 0; i < all.Count; i++)
        {
            var (key, value) = all.GetDictionaryEntry(i);
            if (!key.GetString().Equals(FastPairService, StringComparison.OrdinalIgnoreCase)) continue;
            return value.Bytes();
        }
        return null;
    }
}

/// <summary>Reads D-Bus values without failing on one that is missing or has another type.</summary>
internal static class VariantReading
{
    public static string? Text(this IReadOnlyDictionary<string, VariantValue> values, string key) => !values.TryGetValue(key, out var value) ? null : value.Type switch
    {
        VariantValueType.String => value.GetString(),
        VariantValueType.ObjectPath => value.GetObjectPathAsString(),
        _ => null,
    };

    public static bool Flag(this IReadOnlyDictionary<string, VariantValue> values, string key) =>
        values.TryGetValue(key, out var value) && value.Type == VariantValueType.Bool && value.GetBool();

    public static string[] Texts(this IReadOnlyDictionary<string, VariantValue> values, string key) =>
        values.TryGetValue(key, out var value) && value is { Type: VariantValueType.Array, ItemType: VariantValueType.String } ? value.GetArray<string>() : [];

    public static byte[]? Bytes(this VariantValue value)
    {
        if (value.Type == VariantValueType.Variant) value = value.GetVariantValue();
        return value is { Type: VariantValueType.Array, ItemType: VariantValueType.Byte } ? value.GetArray<byte>() : null;
    }
}
