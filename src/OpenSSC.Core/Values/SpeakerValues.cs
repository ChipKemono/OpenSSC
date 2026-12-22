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

    /// <summary>DJ effects (spec §5.11; sampler names from the public protocol headers).</summary>
    public static IReadOnlyList<ValueOption> DjEffects { get; } =
    [
        new(0x00, "Off"),
        new(0x01, "Isolator"),
        new(0x02, "Flanger"),
        new(0x0B, "Custom EQ"),
        new(0x03, "Sampler · Drums"),
        new(0x0F, "Sampler · Drum kit"),
        new(0x0C, "Sampler · Drum roll"),
        new(0x0E, "Sampler · Clap"),
        new(0x04, "Sampler · Crowd"),
        new(0x05, "Sampler · Phaser"),
        new(0x06, "Sampler · Rhythm"),
        new(0x07, "Sampler · Scratch"),
        new(0x08, "Sampler · Voice"),
        new(0x09, "Sampler · Horn"),
        new(0x0A, "Sampler · Robot"),
        new(0x0D, "Sampler · Explosion"),
    ];

    public const byte DjOff = 0x00;

    /// <summary>DJ effects that are one-shot sounds played by tapping the pad, rather than filters swept across it.</summary>
    public static bool IsSampler(byte effect) => effect is (>= 0x03 and <= 0x0A) or (>= 0x0C and <= 0x0F);

    /// <summary>Touch-pad operation byte of the party extended set (spec §4.6 group 0x70, +C).</summary>
    public const byte PadDown = 0x00, PadUp = 0x01, PadMove = 0x02;

    /// <summary>Why a party feature is unavailable (spec §5.11 "party feature disabled reason").</summary>
    public static string? PartyDisabledReason(byte code) => code switch
    {
        0x00 => "TV sound booster",
        0x01 => "demonstration mode",
        0x02 => "someone speaking",
        _ => null,
    };

    /// <summary>Microphone state in the karaoke status (spec §5.11).</summary>
    public const byte MicPluggedIn = 0x00;

    /// <summary>
    /// What blocks sound-field optimisation, by the code the speaker reports after the availability byte
    /// (observed on a ULT FIELD 7).
    /// </summary>
    public static string? SoundFieldBlocker(byte code) => code switch
    {
        0x01 => "a custom sound effect",
        0x02 => "sound field optimisation",
        0x03 => "STAMINA mode",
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
