using OpenSSC.Core.Messages;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Messages written as hexadecimal text, so a test reads like the protocol description.</summary>
internal static class Wire
{
    public static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", ""));
    public static ProtocolMessage T1(string hex) => new(ControlTable.Table1, Bytes(hex));
    public static ProtocolMessage T2(string hex) => new(ControlTable.Table2, Bytes(hex));
    public static string Hex(byte[] bytes) => Convert.ToHexString(bytes);

    /// <summary>The message cut short at every length, from empty to one byte missing.</summary>
    public static IEnumerable<ProtocolMessage> Truncations(ProtocolMessage m) =>
        Enumerable.Range(0, m.Length).Select(length => new ProtocolMessage(m.Table, m.Payload[..length]));
}
