namespace OpenSSC.Bluetooth;

public static class BluetoothAddressFormat
{
    /// <summary>Formats a 48-bit address as "XX:XX:XX:XX:XX:XX", the form the protocol uses for hosts.</summary>
    public static string ToText(ulong address)
    {
        var hex = address.ToString("X12");
        return string.Join(":", Enumerable.Range(0, 6).Select(i => hex.Substring(i * 2, 2)));
    }
}
