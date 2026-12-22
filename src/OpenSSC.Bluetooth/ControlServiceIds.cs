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

    /// <summary>Music Centre (SongPal) services, for devices older than Sound Connect.</summary>
    public static readonly Guid MusicCentreTandem = new("B9B213CE-EEAB-49E4-8FD9-AA478ED1B26B");
    public static readonly Guid MusicCentreMc1 = new("764CBF0D-BBCB-438F-A8BB-6B92759D6053");
    public static readonly Guid MusicCentreTandemReversed = new("6BB2D18E-47AA-D98F-E449-ABEECE13B2B9");
    public static readonly Guid MusicCentreMc1Reversed = new("53609D75-926B-BBA8-8F43-CBBB0DBF4C76");

    /// <summary>
    /// The service a host offers so that Music Centre devices can connect to it. Some devices open
    /// the channel themselves instead of offering a service of their own.
    /// </summary>
    public static readonly Guid MusicCentreHost = new("91819D50-5D72-4478-A001-29EB2C763568");

    /// <summary>An RFCOMM control service, with the protocol spoken on it.</summary>
    /// <param name="Generation">The Sound Connect generation it implies; null for Music Centre.</param>
    public sealed record RfcommService(Guid Uuid, ControlProtocol Protocol, ProtocolGeneration? Generation = null)
    {
        public override string ToString() => Protocol switch
        {
            ControlProtocol.MusicCentreTandem => "Music Centre (Tandem) service",
            ControlProtocol.MusicCentreMc1 => "Music Centre (MC1) service",
            _ => $"generation {(int?)Generation} service",
        };
    }

    /// <summary>
    /// Every RFCOMM spelling, in order of preference: Sound Connect first, as it covers the most, then
    /// the later Music Centre protocol, then the original one. Canonical forms come first.
    /// </summary>
    public static IReadOnlyList<RfcommService> RfcommServices { get; } =
    [
        new(RfcommGen2, ControlProtocol.SoundConnect, ProtocolGeneration.Gen2),
        new(RfcommGen1, ControlProtocol.SoundConnect, ProtocolGeneration.Gen1),
        new(RfcommGen2Reversed, ControlProtocol.SoundConnect, ProtocolGeneration.Gen2),
        new(RfcommGen1Reversed, ControlProtocol.SoundConnect, ProtocolGeneration.Gen1),
        new(MusicCentreMc1, ControlProtocol.MusicCentreMc1),
        new(MusicCentreMc1Reversed, ControlProtocol.MusicCentreMc1),
        new(MusicCentreTandem, ControlProtocol.MusicCentreTandem),
        new(MusicCentreTandemReversed, ControlProtocol.MusicCentreTandem),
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

    /// <summary>GATT session support characteristics (spec §6.2). OpenSSC doesn't read the ready flag.</summary>
    public static readonly Guid GattReadyFlag = Gatt(0x5B833C90);
    public static readonly Guid GattWritableLength = Gatt(0x5B833C91);
    public static readonly Guid GattMtuDetermination = Gatt(0x5B833C93);
    public static readonly Guid GattOptimalMtu = Gatt(0x5B833C94);
}
