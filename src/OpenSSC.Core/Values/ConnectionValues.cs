namespace OpenSSC.Core.Values;

/// <summary>Action on a host in the device's own pairing list (spec §5.8).</summary>
public enum HostAction : byte
{
    Disconnect = 0x00,
    Connect = 0x01,
    Unpair = 0x02,
}

/// <summary>Connected-device management and connection values (spec §5.5 and §5.8).</summary>
public static class ConnectionValues
{
    public static IReadOnlyList<ValueOption> ConnectionPriorities { get; } =
    [
        new(0x00, "Prefer sound quality"),
        new(0x01, "Prefer stable connection"),
    ];

    public static IReadOnlyList<ValueOption> ConnectionModes { get; } =
    [
        new(0x00, "Classic Bluetooth audio"),
        new(0x01, "LE Audio"),
    ];

    public static IReadOnlyList<ValueOption> LeConnectionModes { get; } =
    [
        new(0x00, "High reliability"),
        new(0x01, "Low latency"),
        new(0x02, "Low latency (equaliser limited)"),
    ];

    /// <summary>
    /// Result codes for connect, disconnect and unpair. The high nibble is the action, the low
    /// nibble the outcome: 0 success, 1 error, 2 in progress, 3 busy.
    /// </summary>
    public static bool IsInProgress(byte result) => (result & 0x0F) == 0x02;
    public static bool IsSuccess(byte result) => (result & 0x0F) == 0x00;

    public static string HostResultText(byte result) => ((result >> 4), result & 0x0F) switch
    {
        (_, 0x00) => "Done",
        (0x0, 0x01) => "Couldn't disconnect",
        (0x1, 0x01) => "Couldn't connect. Make sure the device is on and in range",
        (0x2, 0x01) => "Couldn't unpair",
        (0x3, 0x01) => "Couldn't pair",
        (_, 0x03) => "The device is busy. Try again in a moment",
        _ => $"Result 0x{result:X2}",
    };

    public static string SourceSwitchResultText(byte result) => result switch
    {
        0x00 => "Done",
        0x01 => "Couldn't switch playback",
        0x02 => "Can't switch playback during a call",
        0x03 => "That device isn't streaming audio",
        0x04 => "A voice assistant is active",
        _ => $"Couldn't switch playback (0x{result:X2})",
    };
}
