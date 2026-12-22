namespace OpenSSC.Core.Framing;

/// <summary>
/// Builds wire frames (spec §4.1):
/// <c>0x3E | escaped( type, sequence, length (uint32 BE), payload, checksum ) | 0x3C</c>.
/// The checksum is the low byte of the sum of every byte from type to the end of the payload.
/// </summary>
public static class FrameEncoder
{
    public const byte StartMarker = 0x3E;
    public const byte EndMarker = 0x3C;
    public const byte EscapeMarker = 0x3D;

    /// <summary>Escaped bytes are sent as 0x3D followed by the byte with this bit cleared.</summary>
    public const byte EscapeMask = 0x10;

    public static byte[] Encode(byte type, byte sequence, ReadOnlySpan<byte> payload)
    {
        var body = new byte[6 + payload.Length + 1];
        body[0] = type;
        body[1] = sequence;
        body[2] = (byte)(payload.Length >> 24);
        body[3] = (byte)(payload.Length >> 16);
        body[4] = (byte)(payload.Length >> 8);
        body[5] = (byte)payload.Length;
        payload.CopyTo(body.AsSpan(6));
        body[^1] = Checksum(body.AsSpan(0, body.Length - 1));

        var output = new List<byte>(body.Length + 8) { StartMarker };
        foreach (var b in body)
        {
            if (b is StartMarker or EndMarker or EscapeMarker)
            {
                output.Add(EscapeMarker);
                output.Add((byte)(b & ~EscapeMask));
            }
            else
            {
                output.Add(b);
            }
        }
        output.Add(EndMarker);
        return output.ToArray();
    }

    public static byte[] EncodeAck(byte sequence) => Encode(FrameType.Ack, sequence, ReadOnlySpan<byte>.Empty);

    internal static byte Checksum(ReadOnlySpan<byte> bytes)
    {
        byte sum = 0;
        foreach (var b in bytes) sum += b;
        return sum;
    }
}
