using System.Buffers.Binary;
using System.Text;

namespace OpenSSC.Core.MusicCentre;

/// <summary>
/// Reads a payload field by field. Reading past the end throws <see cref="MalformedMessageException"/>,
/// which callers treat as "this message is shorter than it should be" and skip it.
/// </summary>
internal ref struct PayloadCursor(ReadOnlySpan<byte> payload, int position = 0)
{
    private readonly ReadOnlySpan<byte> _payload = payload;

    public int Position { get; private set; } = position;
    public readonly int Remaining => _payload.Length - Position;

    public byte Byte() => Take(1)[0];
    public sbyte SByte() => unchecked((sbyte)Take(1)[0]);
    public ushort UInt16() => BinaryPrimitives.ReadUInt16BigEndian(Take(2));
    public short Int16() => BinaryPrimitives.ReadInt16BigEndian(Take(2));
    public int Int32() => BinaryPrimitives.ReadInt32BigEndian(Take(4));
    public uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(4));
    public float Single() => BinaryPrimitives.ReadSingleBigEndian(Take(4));

    /// <summary>A length byte, then that many bytes of UTF-8.</summary>
    public string Text() => Text(Byte());

    public string Text(int length) => Encoding.UTF8.GetString(Take(length)).TrimEnd('\0', ' ');

    public ReadOnlySpan<byte> Take(int count)
    {
        if (count > Remaining) throw new MalformedMessageException($"{count} bytes expected at {Position}, {Remaining} left");
        var taken = _payload.Slice(Position, count);
        Position += count;
        return taken;
    }
}

/// <summary>A message is shorter than its own contents say.</summary>
internal sealed class MalformedMessageException(string message) : Exception(message);

internal static class PayloadText
{
    /// <summary>A length byte and the UTF-8 text, cut to at most <paramref name="maximum"/> bytes on a character boundary.</summary>
    public static byte[] Prefixed(string text, int maximum = 255)
    {
        while (Encoding.UTF8.GetByteCount(text) > maximum)
            text = text[..^(text.Length > 1 && char.IsLowSurrogate(text[^1]) ? 2 : 1)];
        var bytes = Encoding.UTF8.GetBytes(text);
        return [(byte)bytes.Length, .. bytes];
    }

    /// <summary>A number from 0 to 99 as two decimal digits in one byte.</summary>
    public static byte Bcd(int value) => (byte)(((value / 10) << 4) | (value % 10));

    /// <summary>
    /// Makes a text identifier readable. Some devices send an identifier, such as "SOUND_FIELD",
    /// where Sony's app looks up a translated string.
    /// </summary>
    public static string Humanise(string id)
    {
        if (id.Contains(' ') || id.Length == 0) return id;
        var words = new StringBuilder();
        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            if (c is '_' or '-' or '.')
            {
                if (words.Length > 0 && words[^1] != ' ') words.Append(' ');
                continue;
            }
            bool newWord = i > 0 && char.IsUpper(c) && char.IsLower(id[i - 1]);
            if (newWord) words.Append(' ');
            words.Append(words.Length == 0 ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
        }
        return words.ToString().Trim();
    }
}
