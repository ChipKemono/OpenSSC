using System.Text.RegularExpressions;

namespace OpenSSC.Core.Diagnostics;

/// <summary>Keeps personal details out of the log, which people are asked to share when something doesn't work.</summary>
public static partial class LogText
{
    /// <summary>
    /// Enough of a message to say which one it is: its first two bytes and its length. For lines that
    /// are written even when the user has turned the logging of traffic off.
    /// </summary>
    public static string Brief(ReadOnlySpan<byte> payload) => payload.Length <= 2
        ? Convert.ToHexString(payload)
        : $"{Convert.ToHexString(payload[..2])}… ({payload.Length} bytes)";

    /// <summary>
    /// Hides the second half of every Bluetooth address in a line, both as text and as the ASCII text
    /// devices put in their messages. The first half names the manufacturer, which helps to tell
    /// devices apart. The length stays the same, so traffic can still be read.
    /// </summary>
    public static string MaskAddresses(string line)
    {
        line = Address().Replace(line, m => m.Value[..9] + "··:··:··");
        return AddressInTraffic().Replace(line, m => m.Value[..18] + new string('·', m.Length - 18));
    }

    [GeneratedRegex(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b")]
    private static partial Regex Address();

    /// <summary>"XX:XX:XX:XX:XX:XX" in ASCII, written as hexadecimal: 34 characters.</summary>
    [GeneratedRegex("(?:(?:3[0-9]|4[1-6]|6[1-6]){2}3A){5}(?:3[0-9]|4[1-6]|6[1-6]){2}")]
    private static partial Regex AddressInTraffic();
}
