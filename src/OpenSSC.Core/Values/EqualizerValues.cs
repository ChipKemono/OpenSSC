namespace OpenSSC.Core.Values;

/// <summary>Equaliser and sound-effect values (spec §5.4).</summary>
public static class EqualizerValues
{
    public const byte PresetOff = 0x00;
    public const byte PresetCustom = 0xA0;
    public const byte PresetUnspecified = 0xFF;

    /// <summary>Codes 0xA0 to 0xA5 are the user's own curves; band edits are only stored there.</summary>
    public static bool IsUserPreset(byte code) => code is >= 0xA0 and <= 0xA5;

    public static string PresetName(byte code) => code switch
    {
        0x00 => "Off",
        0x01 => "Rock",
        0x02 => "Pop",
        0x03 => "Jazz",
        0x04 => "Dance",
        0x05 => "EDM",
        0x06 => "R&B / Hip-hop",
        0x07 => "Acoustic",
        0x10 => "Bright",
        0x11 => "Excited",
        0x12 => "Mellow",
        0x13 => "Relaxed",
        0x14 => "Vocal",
        0x15 => "Treble boost",
        0x16 => "Bass boost",
        0x17 => "Speech",
        0x20 => "Gaming",
        0x21 => "Shooter 1",
        0x22 => "Shooter 2",
        0x23 => "Shooter 3",
        0x30 => "Heavy bass",
        0x31 => "Clear treble",
        0x32 => "Bass and treble boost",
        0x33 => "Bass and treble cut",
        0xA0 => "Custom",
        >= 0xA1 and <= 0xA5 => $"User {code - 0xA0}",
        >= 0xB0 and <= 0xBB => $"Artist preset {code - 0xAF}",
        0xFF => "Unspecified",
        _ => $"Preset 0x{code:X2}",
    };

    /// <summary>The preset list most headphones offer, used when the device does not send its own list.</summary>
    public static IReadOnlyList<byte> DefaultPresets { get; } =
        [0x00, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0xA0, 0xA1, 0xA2];

    public static IReadOnlyList<ValueOption> HighPowerBassModes { get; } =
    [
        new(0x00, "Off"),
        new(0x01, "Level 1"),
        new(0x02, "Level 2"),
    ];

    /// <summary>Sound-effect type (EQ sub-function 0x30, confirmed on a ULT FIELD 7).</summary>
    public static string SoundEffectName(byte code, bool highPowerBassSeries) => code switch
    {
        0x00 => highPowerBassSeries ? "Off" : "None",
        0x01 => "Bass boost",
        0x02 => highPowerBassSeries ? "ULT 1 · Deep bass" : "Bass mode 1",
        0x03 => highPowerBassSeries ? "ULT 2 · Punchy bass" : "Bass mode 2",
        0x04 => "Custom",
        0x05 => "Flat",
        0x06 => "Venue",
        0xFF => "None",
        _ => $"Effect 0x{code:X2}",
    };

    public const byte SoundEffectCustom = 0x04;

    public static string PresetUnavailableReason(byte code) => code switch
    {
        0x00 => "Unavailable during a call",
        0x01 => "Unavailable in demonstration mode",
        0x02 => "Unavailable while a playback profile is active",
        _ => "Currently unavailable",
    };

    /// <summary>Generation 1 virtual venue (0x40 group, sub-function 0x01).</summary>
    public static IReadOnlyList<ValueOption> VirtualVenues { get; } =
    [
        new(0x00, "Off"),
        new(0x01, "Arena"),
        new(0x02, "Club"),
        new(0x03, "Outdoor stage"),
        new(0x04, "Concert hall"),
    ];

    /// <summary>Generation 1 sound position (0x40 group, sub-function 0x02).</summary>
    public static IReadOnlyList<ValueOption> SoundPositions { get; } =
    [
        new(0x00, "Off"),
        new(0x03, "Front"),
        new(0x01, "Front left"),
        new(0x02, "Front right"),
        new(0x11, "Rear left"),
        new(0x12, "Rear right"),
    ];

    /// <summary>Band layouts with fixed frequencies (spec §5.4), keyed by band count.</summary>
    public static (string[] Labels, int RawCentre, int RawMax)? KnownBandLayout(int count) => count switch
    {
        6 => (["Clear Bass", "400", "1k", "2.5k", "6.3k", "16k"], 10, 20),
        5 => (["400", "1k", "2.5k", "6.3k", "16k"], 10, 20),
        10 => (["31", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k"], 6, 12),
        _ => null,
    };
}
