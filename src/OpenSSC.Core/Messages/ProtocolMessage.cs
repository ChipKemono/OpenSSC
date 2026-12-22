using OpenSSC.Core.Framing;

namespace OpenSSC.Core.Messages;

/// <summary>The two control-data tables (frame types 0x0C and 0x0E) that carry device settings.</summary>
public enum ControlTable : byte
{
    Table1 = FrameType.ControlTable1,
    Table2 = FrameType.ControlTable2,
}

/// <summary>
/// One control message: the table it travelled in and its payload. Byte 0 is the message ID and,
/// in most messages, byte 1 is the sub-function selector that picks the layout (spec §4.3).
/// </summary>
public sealed class ProtocolMessage(ControlTable table, byte[] payload)
{
    public ControlTable Table { get; } = table;
    public byte[] Payload { get; } = payload;

    public byte Id => Payload.Length > 0 ? Payload[0] : (byte)0;

    /// <summary>The sub-function selector, or null for a one-byte message.</summary>
    public byte? SubFunction => Payload.Length > 1 ? Payload[1] : null;

    public int Length => Payload.Length;

    public byte this[int index] => Payload[index];

    /// <summary>True when the payload has at least <paramref name="count"/> bytes.</summary>
    public bool HasBytes(int count) => Payload.Length >= count;

    /// <summary>The byte at <paramref name="index"/>, or null when the payload is shorter.</summary>
    public byte? ByteAt(int index) => index >= 0 && index < Payload.Length ? Payload[index] : null;

    public static ProtocolMessage? FromFrame(Frame frame) => FrameType.PayloadTable(frame.Type) switch
    {
        FrameType.ControlTable1 => new ProtocolMessage(ControlTable.Table1, frame.Payload),
        FrameType.ControlTable2 => new ProtocolMessage(ControlTable.Table2, frame.Payload),
        _ => null,
    };

    public override string ToString() =>
        $"{(Table == ControlTable.Table1 ? "T1" : "T2")} {Convert.ToHexString(Payload)}";
}
