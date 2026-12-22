using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;
using static OpenSSC.Core.Messages.MessageGroups;

namespace OpenSSC.Core.Codecs;

public enum BatteryKind
{
    /// <summary>One battery (headband devices and speakers).</summary>
    Single,
    /// <summary>Left and right earbuds.</summary>
    LeftRight,
    /// <summary>Charging case.</summary>
    Case,
}

public readonly record struct BatteryLevel(int Percent, ChargingState State)
{
    public bool IsCharging => State == ChargingState.Charging;
}

/// <summary>One decoded battery message. Left/right readings fill both sides.</summary>
public sealed record BatteryReading(BatteryKind Kind, BatteryLevel? Primary, BatteryLevel? Right, int? LowThreshold);

/// <summary>
/// Battery messages (spec §4.9). Generation 2: power-group status query 0x22, reply 0x23,
/// notification 0x25. Generation 1: query 0x10, reply 0x11, notification 0x13.
/// Sub-function 0x00 single, 0x01 left/right, 0x02 case; generation 2 adds 0x08 to 0x0A with a low threshold.
/// </summary>
public static class BatteryCodec
{
    public static byte SubFunction(BatteryKind kind, bool withThreshold) => (kind, withThreshold) switch
    {
        (BatteryKind.Single, false) => 0x00,
        (BatteryKind.LeftRight, false) => 0x01,
        (BatteryKind.Case, false) => 0x02,
        (BatteryKind.Single, true) => 0x08,
        (BatteryKind.LeftRight, true) => 0x09,
        _ => 0x0A,
    };

    public static byte[] Query(ProtocolGeneration generation, BatteryKind kind, bool withThreshold) =>
        generation == ProtocolGeneration.Gen2
            ? [(byte)(Gen2Table1.Power + Operation.StatusQuery), SubFunction(kind, withThreshold)]
            : [Gen1Table1.BatteryQuery, SubFunction(kind, false)];

    public static BatteryReading? Decode(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (m.Table != ControlTable.Table1 || !m.HasBytes(4)) return null;
        bool isBattery = generation == ProtocolGeneration.Gen2
            ? m.Id is (byte)(Gen2Table1.Power + Operation.StatusReply) or (byte)(Gen2Table1.Power + Operation.StatusNotify)
            : m.Id is Gen1Table1.BatteryReply or Gen1Table1.BatteryNotify;
        if (!isBattery) return null;

        var p = m.Payload;
        bool threshold = m.SubFunction is 0x08 or 0x09 or 0x0A;
        switch (m.SubFunction)
        {
            case 0x00 or 0x08:
                return new BatteryReading(BatteryKind.Single, Level(p, 2), null, threshold ? m.ByteAt(4) : null);
            case 0x02 or 0x0A:
                return new BatteryReading(BatteryKind.Case, Level(p, 2), null, threshold ? m.ByteAt(4) : null);
            case 0x01 or 0x09 when m.HasBytes(6):
                // Left level, left state, right level, right state. A level of 0 with "unknown"
                // state usually means that earbud is in the case or out of range.
                return new BatteryReading(BatteryKind.LeftRight, Level(p, 2), Level(p, 4), threshold ? m.ByteAt(6) : null);
            default:
                return null;
        }
    }

    private static BatteryLevel Level(byte[] p, int offset) =>
        new(Math.Clamp((int)p[offset], 0, 100), (ChargingState)Math.Min(p[offset + 1], (byte)0x03));
}
