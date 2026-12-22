namespace OpenSSC.Core.Values;

/// <summary>Speaker-family values (spec §5.11).</summary>
public static class SpeakerValues
{
    public const byte LightsOff = 0x00;

    /// <summary>Lighting modes as named on the ULT FIELD 7 (confirmed with the device's own mode list).</summary>
    public static IReadOnlyList<ValueOption> LightingModes { get; } =
    [
        new(0x01, "Delightful"),
        new(0x02, "Rave"),
        new(0x03, "Chill"),
        new(0x04, "Strobe"),
        new(0x05, "Gradation"),
        new(0x07, "Party · All flashing"),
        new(0x08, "Party · Random"),
        new(0x09, "Party · Circle"),
        new(0x0A, "Beat"),
        new(0x0B, "Wave"),
        new(0x0C, "Mellow"),
        new(0x0D, "Hot"),
        new(0x0E, "Cool"),
        new(0x0F, "Cute"),
        new(0x10, "Fresh"),
        new(0x11, "Calm daylight"),
    ];

    public static IReadOnlyList<ValueOption> DefaultLightingColours { get; } =
    [
        new(0x00, "Multicolour"),
        new(0x01, "White"),
        new(0x02, "Custom colour"),
    ];

    public static IReadOnlyList<ValueOption> InputSources { get; } =
    [
        new(0x02, "Bluetooth"),
        new(0x00, "Analogue input"),
        new(0x01, "USB"),
        new(0x06, "USB-C"),
        new(0x03, "Optical"),
        new(0x04, "RCA"),
        new(0x05, "XLR"),
    ];

    public static IReadOnlyList<ValueOption> DjEffects { get; } =
    [
        new(0x00, "Off"),
        new(0x01, "Isolator"),
        new(0x02, "Flanger"),
        new(0x0B, "Custom EQ"),
        .. Enumerable.Range(0x03, 8).Select(c => new ValueOption((byte)c, $"Sampler {c - 2}")),
        .. Enumerable.Range(0x0C, 4).Select(c => new ValueOption((byte)c, $"Sampler {c - 3}")),
    ];

    /// <summary>
    /// What blocks sound-field optimisation, by the code the speaker reports after the availability byte
    /// (observed on a ULT FIELD 7).
    /// </summary>
    public static string? SoundFieldBlocker(byte code) => code switch
    {
        0x01 => "a custom sound effect",
        0x02 => "sound field optimisation",
        0x03 => "battery-saving mode",
        0x04 => "Stereo Pair",
        0x05 => "TV sound booster",
        0x06 => "Party Connect",
        0x07 => "a hands-free call",
        0x08 => "Party Chain (transmitter)",
        0x09 => "Party Chain (receiver)",
        0x0A => "Auracast (transmitter)",
        0x0B => "Auracast (receiver)",
        _ => null,
    };

    /// <summary>USB-port moisture state (table 2 power group, sub-function 0x02).</summary>
    public const byte UsbMoistureDetected = 0x00;
}
