using System.Text;

namespace OpenSSC.Core.Messages;

/// <summary>
/// Bounds-checked helpers for reading payload fields. Every method returns false or null instead
/// of throwing, because devices and firmware versions vary and a short message must never crash.
/// </summary>
public static class PayloadReader
{
    /// <summary>Length of a host address in text form, "XX:XX:XX:XX:XX:XX" (spec §4.9).</summary>
    public const int AddressLength = 17;

    /// <summary>Reads one length byte followed by that many bytes of text.</summary>
    public static bool TryReadPrefixedString(byte[] payload, int offset, out string text, out int next)
    {
        text = "";
        next = offset;
        if (offset >= payload.Length) return false;
        int length = payload[offset];
        if (offset + 1 + length > payload.Length) return false;
        text = Encoding.UTF8.GetString(payload, offset + 1, length).TrimEnd('\0', ' ');
        next = offset + 1 + length;
        return true;
    }

    public static string? ReadPrefixedString(byte[] payload, int offset) =>
        TryReadPrefixedString(payload, offset, out var text, out _) ? text : null;

    public static bool TryReadAddress(byte[] payload, int offset, out string address)
    {
        address = "";
        if (offset + AddressLength > payload.Length) return false;
        address = Encoding.ASCII.GetString(payload, offset, AddressLength);
        return true;
    }

    public static byte[] EncodeAddress(string address)
    {
        var bytes = Encoding.ASCII.GetBytes(address.ToUpperInvariant());
        if (bytes.Length != AddressLength)
            throw new ArgumentException($"Expected a 17-character address, got \"{address}\"", nameof(address));
        return bytes;
    }

    public static int? ReadUInt16BigEndian(byte[] payload, int offset) =>
        offset + 2 <= payload.Length ? (payload[offset] << 8) | payload[offset + 1] : null;

    public static sbyte? ReadSByte(byte[] payload, int offset) =>
        offset < payload.Length ? unchecked((sbyte)payload[offset]) : null;
}
