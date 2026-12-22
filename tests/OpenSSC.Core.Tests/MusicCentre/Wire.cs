using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Messages the way the protocol notes write them: hexadecimal, spaced as you like, with
/// <c>'text'</c> for a length byte and the text in UTF-8. So <c>07 00 'HT'</c> is 07 00 02 48 54.
/// </summary>
internal static class Wire
{
    public static byte[] Bytes(string message)
    {
        var bytes = new List<byte>();
        var parts = message.Split('\'');
        for (int i = 0; i < parts.Length; i++)
        {
            byte[] part = i % 2 == 0 ? Convert.FromHexString(parts[i].Replace(" ", "")) : Encoding.UTF8.GetBytes(parts[i]);
            if (i % 2 == 1) bytes.Add((byte)part.Length);
            bytes.AddRange(part);
        }
        return bytes.ToArray();
    }

    /// <summary>The message as plain hexadecimal, to compare with what a session sent.</summary>
    public static string Hex(string message) => Convert.ToHexString(Bytes(message));

    /// <summary>A range as "minimum..maximum step", whatever the computer's language.</summary>
    public static string Range(double minimum, double maximum, double step) =>
        string.Create(CultureInfo.InvariantCulture, $"{minimum}..{maximum} step {step}");

    public static byte[] Zip(string json, string entry = "settings_tree.json")
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        using (var stream = zip.CreateEntry(entry).Open())
            stream.Write(Encoding.UTF8.GetBytes(json));
        return buffer.ToArray();
    }
}
