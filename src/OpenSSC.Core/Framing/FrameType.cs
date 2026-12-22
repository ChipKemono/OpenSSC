namespace OpenSSC.Core.Framing;

/// <summary>
/// Frame types of the Sony framed control protocol (spec §4.2). The type selects the payload
/// table and whether the receiver must acknowledge the frame.
/// </summary>
public static class FrameType
{
    /// <summary>Music Centre "Tandem" messages, used by older speakers, soundbars and audio systems.</summary>
    public const byte Generic = 0x00;
    public const byte Ack = 0x01;
    /// <summary>Music Centre "MC1" messages, used by later Music Centre speakers.</summary>
    public const byte SpeakerTable1 = 0x02;
    public const byte HomeTheatre = 0x07;
    public const byte SubProtocolA = 0x09;
    public const byte SubProtocolB = 0x0A;
    /// <summary>Control data, table 1: almost every headphone and speaker setting.</summary>
    public const byte ControlTable1 = 0x0C;
    public const byte Common = 0x0D;
    /// <summary>Control data, table 2: device management, voice prompts, lighting, party features.</summary>
    public const byte ControlTable2 = 0x0E;
    public const byte LargeHomeTheatre = 0x27;
    public const byte LargeControl = 0x2C;
    public const byte LargeCommon = 0x2D;

    /// <summary>True for frame types the receiver must acknowledge.</summary>
    public static bool NeedsAck(byte type) => type is
        Generic or SpeakerTable1 or HomeTheatre or SubProtocolA or SubProtocolB or
        ControlTable1 or Common or ControlTable2 or LargeHomeTheatre or LargeControl or LargeCommon;

    /// <summary>
    /// Unacknowledged variants are the acknowledged type plus 0x10 and share its payload table.
    /// Returns the acknowledged type for those, or the type unchanged.
    /// </summary>
    public static byte PayloadTable(byte type) =>
        type is 0x10 or 0x12 or 0x19 or 0x1A or 0x1C or 0x1D or 0x1E ? (byte)(type - 0x10) : type;
}
