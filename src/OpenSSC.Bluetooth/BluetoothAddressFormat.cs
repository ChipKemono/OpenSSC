using System.Globalization;
namespace OpenSSC.Bluetooth;

public static class BluetoothAddressFormat
{
    /// <summary>Formats a 48-bit address as "XX:XX:XX:XX:XX:XX", the form the protocol uses for hosts.</summary>
    public static string ToText(ulong address)
    {
        var hex = address.ToString("X12", CultureInfo.InvariantCulture);
        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }

    /// <summary>Reads an address in any common spelling, including Windows' "(XX:XX:XX:XX:XX:XX)".</summary>
    public static bool TryParse(string text, out ulong address)
    {
        var hex = string.Concat(text.Where(char.IsAsciiHexDigit));
        address = 0;
        return hex.Length == 12 && ulong.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out address);
    }
}
