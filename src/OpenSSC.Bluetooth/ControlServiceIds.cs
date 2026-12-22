using OpenSSC.Core.Sessions;

namespace OpenSSC.Bluetooth;

/// <summary>Service and characteristic UUIDs of the Sony control channel (spec §2.1).</summary>
public static class ControlServiceIds
{
    public static readonly Guid RfcommGen1 = new("96CC203E-5068-46AD-B32D-E316F5E069BA");
    public static readonly Guid RfcommGen2 = new("956C7B26-D49A-4BA8-B03F-B17D393CB6E2");

    /// <summary>Byte-reversed spellings that some host stacks report for the same services.</summary>
    public static readonly Guid RfcommGen1Reversed = new("BA69E0F5-16E3-2DB3-AD46-68503E20CC96");
    public static readonly Guid RfcommGen2Reversed = new("E2B63C39-7DB1-3FB0-A84B-9AD4267B6C95");

    /// <summary>Every RFCOMM spelling with the generation it implies, canonical forms first.</summary>
    public static IReadOnlyList<(Guid Uuid, ProtocolGeneration Generation)> RfcommServices { get; } =
    [
        (RfcommGen2, ProtocolGeneration.Gen2),
        (RfcommGen1, ProtocolGeneration.Gen1),
        (RfcommGen2Reversed, ProtocolGeneration.Gen2),
        (RfcommGen1Reversed, ProtocolGeneration.Gen1),
    ];

    /// <summary>All Sony GATT UUIDs share this base; only the first group differs.</summary>
    public static Guid Gatt(uint shortId) => new($"{shortId:X8}-6BC7-4802-8E9A-723CECA4BD8F");

    /// <summary>A GATT control service with its host-to-device and device-to-host characteristics.</summary>
    public sealed record GattFamily(string Name, Guid Service, Guid HostToDevice, Guid DeviceToHost, ProtocolGeneration? Generation);

    public static IReadOnlyList<GattFamily> GattFamilies { get; } =
    [
        new("headphones", Gatt(0x5B833E20), Gatt(0x5B833C60), Gatt(0x5B833C61), ProtocolGeneration.Gen2),
        new("speaker", Gatt(0x5B833E21), Gatt(0x5B833C62), Gatt(0x5B833C63), ProtocolGeneration.Gen2),
        new("speaker (generation 1)", Gatt(0x5B833E23), Gatt(0x5B833C62), Gatt(0x5B833C63), ProtocolGeneration.Gen1),
        new("party speaker", Gatt(0x5B833E24), Gatt(0x5B833C64), Gatt(0x5B833C65), ProtocolGeneration.Gen1),
        new("home theatre", Gatt(0x5B833E25), Gatt(0x5B833C66), Gatt(0x5B833C67), null),
    ];

    /// <summary>GATT session support characteristics (spec §6.2).</summary>
    public static readonly Guid GattReadyFlag = Gatt(0x5B833C90);
    public static readonly Guid GattWritableLength = Gatt(0x5B833C91);
    public static readonly Guid GattMtuDetermination = Gatt(0x5B833C93);
    public static readonly Guid GattOptimalMtu = Gatt(0x5B833C94);
}
