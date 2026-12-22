using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using static OpenSSC.Core.Messages.MessageGroups;

namespace OpenSSC.Core.Codecs;

/// <summary>What upscaling does with the current stream.</summary>
/// <param name="Variant">Which DSEE version, see <see cref="Values.CommonValues.UpscalingName"/>.</param>
/// <param name="State">0x01 while it is working; null when the message ends before it.</param>
public readonly record struct UpscalingStatus(byte Variant, byte? State)
{
    public bool IsActive => State == 0x01;
}

/// <summary>
/// The audio codec in use and the upscaling indicator (spec §4.9). Generation 2: common status query
/// 0x12, reply 0x13, notification 0x15, with sub-function 0x02 (codec) or 0x03 (upscaling).
/// Generation 1 has separate messages: codec 0x18, 0x19 and 0x1B, upscaling 0x14, 0x15 and 0x17.
/// The value starts at offset 2 in all of them.
/// </summary>
public static class StreamStatusCodec
{
    private const byte CodecSub = 0x02, UpscalingSub = 0x03;

    public static byte[] CodecQuery(ProtocolGeneration generation) => generation == ProtocolGeneration.Gen2
        ? [(byte)(Gen2Table1.Common + Operation.StatusQuery), CodecSub]
        : [Gen1Table1.CodecQuery, 0x00];

    public static byte[] UpscalingQuery(ProtocolGeneration generation) => generation == ProtocolGeneration.Gen2
        ? [(byte)(Gen2Table1.Common + Operation.StatusQuery), UpscalingSub]
        : [Gen1Table1.UpscalingIndicatorQuery, 0x00];

    /// <summary>The codec's code (see <see cref="Values.CommonValues.CodecName"/>), or null for any other message.</summary>
    public static byte? DecodeCodec(ProtocolMessage m, ProtocolGeneration generation) =>
        m.Table == ControlTable.Table1 && (generation == ProtocolGeneration.Gen2
            ? IsGen2Status(m) && m.SubFunction == CodecSub
            : m.Id is Gen1Table1.CodecReply or Gen1Table1.CodecNotify)
            ? m.ByteAt(2) : null;

    public static UpscalingStatus? DecodeUpscaling(ProtocolMessage m, ProtocolGeneration generation) =>
        m.Table == ControlTable.Table1 && (generation == ProtocolGeneration.Gen2
            ? IsGen2Status(m) && m.SubFunction == UpscalingSub
            : m.Id is Gen1Table1.UpscalingIndicatorReply or Gen1Table1.UpscalingIndicatorNotify) &&
        m.ByteAt(2) is { } variant ? new UpscalingStatus(variant, m.ByteAt(3)) : null;

    private static bool IsGen2Status(ProtocolMessage m) =>
        m.Id is (byte)(Gen2Table1.Common + Operation.StatusReply) or (byte)(Gen2Table1.Common + Operation.StatusNotify);
}
