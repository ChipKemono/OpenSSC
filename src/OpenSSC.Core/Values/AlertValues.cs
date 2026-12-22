namespace OpenSSC.Core.Values;

/// <summary>A device's request for confirmation, in words: a title and an explanation.</summary>
public sealed record AlertText(string Title, string Message, string ConfirmText = "Continue", string CancelText = "Not now");

/// <summary>
/// The confirmations a device can ask the host for (spec §4.9 "alerts and confirmations", §6.4).
/// The device sends a message-type code; the codes below are the ones from the public protocol
/// headers that matter on a PC, described in OpenSSC's own words. Generation 1 and generation 2
/// number their messages differently.
/// </summary>
public static class AlertValues
{
    /// <summary>Action type byte: the device only wants an acknowledgement, not a yes/no answer.</summary>
    public const byte ConfirmationOnly = 0x00;

    public const byte Negative = 0x00;
    public const byte Positive = 0x01;

    private const string Disconnects =
        "The device will disconnect briefly to apply the change, then reconnect.";

    public static AlertText? Describe(bool generation2, byte messageType) =>
        generation2 ? Gen2(messageType) : Gen1(messageType);

    private static AlertText? Gen1(byte type) => type switch
    {
        0x01 => new("Change the connection setting?", Disconnects),
        0x02 => new("Change the button assignment?", Disconnects),
        0x03 => new("Disconnect for the firmware update?", "The device needs to disconnect to finish updating its firmware."),
        0x05 => new("Voice assistant already assigned",
            "That voice assistant can't be assigned to two controls at once.", "OK", "Cancel"),
        0x06 => new("Turn on multipoint?",
            "To connect to two devices at once, the headphones need to disconnect and reconnect. " + Disconnects),
        0x07 => new("Turn off multipoint?",
            "With multipoint off, the headphones stay connected to one device at a time. " + Disconnects),
        0x08 => new("Use more battery?",
            "Using the equaliser and upscaling together makes the battery run down faster."),
        _ => null,
    };

    private static AlertText? Gen2(byte type) => type switch
    {
        0x00 => new("Change the connection setting?", Disconnects),
        0x01 => new("Change the button assignment?", Disconnects),
        0x02 => new("Disconnect for the firmware update?", "The device needs to disconnect to finish updating its firmware."),
        0x05 => new("Voice assistant already assigned",
            "That voice assistant can't be assigned to two controls at once.", "OK", "Cancel"),
        0x06 => new("Change multipoint?",
            "LDAC can't be used while connected to two devices, so it will be turned off. " + Disconnects),
        0x07 => new("Change multipoint?", Disconnects),
        0x08 or 0x2B => new("Use more battery?",
            "The sound settings you chose make the battery run down faster."),
        0x0A or 0x0B => new("Turn off the touch controls?",
            "You won't be able to control playback, calls or noise cancelling by touch until you turn them back on." +
            (type == 0x0B ? " " + Disconnects : "")),
        0x0C or 0x0D => new("Turn on the touch controls?",
            "The touch controls will respond to taps and swipes again." + (type == 0x0D ? " " + Disconnects : "")),
        0x1C or 0x76 => new("Prefer sound quality?", "This allows LDAC but may cause more drop-outs. " + Disconnects),
        0x77 => new("Prefer a stable connection?", "This reduces drop-outs but turns off LDAC. " + Disconnects),
        0x29 or 0x50 => new("LDAC unavailable", "LDAC can't be used while the Bluetooth LE connection is on.", "OK", "Cancel"),
        0x2A => new("LDAC unavailable", "LDAC is only available when the connection prefers sound quality.", "OK", "Cancel"),
        0x70 or 0x71 or 0x72 => new("Connect to two devices with LDAC?",
            "Using LDAC while connected to two devices can make the sound cut out more often."),

        // STAMINA mode on speakers (ULT FIELD series and others)
        0x82 => new("Turn off STAMINA mode?",
            "ULT sound modes and the lighting effects come back on, so the battery runs down faster.", "Turn off", "Keep on"),
        0x83 => new("Turn off STAMINA mode?",
            "ULT sound modes come back on, so the battery runs down faster.", "Turn off", "Keep on"),
        0x84 => new("Turn on STAMINA mode?",
            "STAMINA mode turns off ULT sound modes and the speaker's lighting effects to make the battery last longer.",
            "Turn on", "Cancel"),
        0x85 => new("Turn on STAMINA mode?",
            "STAMINA mode turns off ULT sound modes to make the battery last longer.", "Turn on", "Cancel"),
        0x86 => new("Turn off STAMINA mode?",
            "Choosing this sound mode turns off STAMINA mode, and the lighting effects come back on.", "Continue", "Cancel"),
        0x87 => new("Turn off STAMINA mode?",
            "Choosing this sound mode turns off STAMINA mode.", "Continue", "Cancel"),
        0x88 => new("Turn off STAMINA mode?",
            "Turning on the lights turns off STAMINA mode.", "Continue", "Cancel"),

        0x80 => new("Turn on TV sound booster?", "Some other sound features are turned off while it is on."),
        0x81 => new("Turn off TV sound booster?", "The sound features it replaced come back on."),
        _ => null,
    };
}
