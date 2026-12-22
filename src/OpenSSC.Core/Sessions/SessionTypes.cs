namespace OpenSSC.Core.Sessions;

/// <summary>
/// Protocol generation (spec §2). A device's generation is identified by the RFCOMM service UUID
/// it advertises and confirmed by the length of its protocol-information reply.
/// </summary>
public enum ProtocolGeneration
{
    Gen1 = 1,
    Gen2 = 2,
}

/// <summary>Protocol session states, spec §6.1 (states A to F).</summary>
public enum SessionState
{
    /// <summary>A. No control link.</summary>
    NoLink,
    /// <summary>B. RFCOMM channel or GATT session open.</summary>
    BearerOpen,
    /// <summary>C. First frame exchanged and acknowledged.</summary>
    Synchronised,
    /// <summary>D. Protocol-information reply received: revision and table availability known.</summary>
    ProtocolIdentified,
    /// <summary>E. Capability lists received.</summary>
    CapabilitiesKnown,
    /// <summary>F. Initial state read; settings can be used.</summary>
    Operational,
}

/// <summary>The protocol-information reply (spec §4.9).</summary>
public sealed record ProtocolInfo(uint? Revision, bool Table1Available, bool Table2Available, int ReplyLength)
{
    /// <summary>Generation-2 devices answer with eight bytes; generation 1 with four.</summary>
    public ProtocolGeneration Generation => ReplyLength >= 8 ? ProtocolGeneration.Gen2 : ProtocolGeneration.Gen1;

    public static ProtocolInfo Decode(byte[] p)
    {
        uint? revision = p.Length >= 6 ? (uint)((p[2] << 24) | (p[3] << 16) | (p[4] << 8) | p[5]) : null;
        bool table1 = p.Length < 7 || p[6] == 0x00;
        bool table2 = p.Length >= 8 && p[7] == 0x00;
        return new ProtocolInfo(revision, table1, table2, p.Length);
    }
}

/// <summary>What the device says about itself (device-information messages, spec §4.9).</summary>
public sealed record DeviceIdentity(string? ModelName, string? FirmwareVersion, byte? Series, byte? Colour)
{
    public static DeviceIdentity Empty { get; } = new(null, null, null, null);
}

/// <summary>Timing knobs for a session. Tests shorten them; the defaults suit real devices.</summary>
public sealed record SessionOptions
{
    /// <summary>
    /// Pause after the channel opens. One public source saw a device ignore the very first frame
    /// sent straight after the RFCOMM channel opened (spec §6.1).
    /// </summary>
    public TimeSpan SettleDelay { get; init; } = TimeSpan.FromMilliseconds(300);

    /// <summary>How long to wait for a reply after the request has been acknowledged.</summary>
    public TimeSpan ReplyTimeout { get; init; } = TimeSpan.FromMilliseconds(2500);

    public TimeSpan AckTimeout { get; init; } = Link.FrameLink.DefaultAckTimeout;
}

/// <summary>Raised when a session cannot reach the operational state.</summary>
public sealed class SessionException(string message) : Exception(message);
