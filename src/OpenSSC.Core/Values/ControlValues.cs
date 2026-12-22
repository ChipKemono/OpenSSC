namespace OpenSSC.Core.Values;

/// <summary>Buttons, wear, voice and call values (spec §5.7).</summary>
public static class ControlValues
{
    public static string KeyPresetName(byte code, bool generation2) => code switch
    {
        0x00 => "Noise control",
        0x10 => "Volume",
        0x20 => "Play, pause and skip",
        0x21 => generation2 ? "Playback (variant 2)" : $"Preset 0x{code:X2}",
        0x22 => generation2 ? "Playback (variant 3)" : $"Preset 0x{code:X2}",
        0x30 => "Phone's voice assistant",
        0x31 => "Google Assistant",
        0x32 => "Amazon Alexa",
        0x33 => "Tencent Xiaowei",
        0x34 when generation2 => "Device voice assistant",
        0x35 when generation2 => "Quick access 1",
        0x36 when generation2 => "Quick access 2",
        0x37 when generation2 => "Other voice assistant",
        0x38 when generation2 => "Meeting app",
        // Spec §5.7 gives only the range. That they follow 0x30 to 0x38 in order is inferred.
        >= 0x39 and <= 0x41 when generation2 => $"{KeyPresetName((byte)(code - 0x09), true)} (limited on LE Audio)",
        0x45 when generation2 => "Noise control and microphone",
        0x46 when generation2 => "Noise control and playback profile",
        0x47 when generation2 => "Noise control (variant 3)",
        0x70 when generation2 => "Game and chat mix",
        0x71 when generation2 => "Custom 1",
        0x72 when generation2 => "Custom 2",
        0xFF => "No function",
        _ => $"Preset 0x{code:X2}",
    };

    /// <summary>The functions most devices offer; anything the device reports is added on top.</summary>
    public static IReadOnlyList<byte> CommonKeyPresets(bool generation2) => generation2
        ? [0x00, 0x10, 0x20, 0x30, 0x31, 0x32, 0xFF]
        : [0x00, 0x10, 0x20, 0x30, 0x31, 0x32, 0xFF];

    public static IReadOnlyList<ValueOption> VoiceAssistants { get; } =
    [
        new(0x30, "Phone's voice assistant"),
        new(0x31, "Google Assistant"),
        new(0x32, "Amazon Alexa"),
        new(0x33, "Tencent Xiaowei"),
        new(0x34, "Device voice assistant"),
        new(0x3F, "Enabled on another device"),
        new(0xFF, "None"),
    ];

    public static IReadOnlyList<ValueOption> ConversationSensitivities { get; } =
    [
        new(0x00, "Automatic"),
        new(0x01, "High"),
        new(0x02, "Low"),
    ];

    /// <summary>Return timeouts. Durations come from the device's capability reply, units unknown.</summary>
    public static string ConversationTimeoutName(byte code) => code switch
    {
        0x00 => "Short",
        0x01 => "Standard",
        0x02 => "Long",
        0x03 => "Don't end automatically",
        _ => $"Option 0x{code:X2}",
    };

    public static IReadOnlyList<ValueOption> EarTipMaterials { get; } =
    [
        new(0x01, "Polyurethane foam"),
        new(0x02, "Hybrid silicone"),
        new(0x03, "Soft-fit"),
        new(0x00, "Other"),
        new(0xFF, "Not set"),
    ];

    public static IReadOnlyList<ValueOption> EarTipSizes { get; } =
    [
        new(0x00, "Extra small"),
        new(0x01, "Small"),
        new(0x02, "Medium"),
        new(0x03, "Large"),
        new(0x04, "Extra large"),
        new(0xFF, "Not set"),
    ];

    public const byte ResetSettingsOnly = 0x00;
    public const byte ResetFactory = 0x01;

    /// <summary>Playback commands (playback group).</summary>
    public const byte PlaybackPause = 0x01;
    public const byte PlaybackNext = 0x02;
    public const byte PlaybackPrevious = 0x03;
    public const byte PlaybackPlay = 0x07;

    public static string PlaybackStateName(byte code) => code switch
    {
        0x01 => "Playing",
        0x02 => "Paused",
        0x03 => "Stopped",
        _ => "Unknown",
    };

    /// <summary>Voice-prompt languages (generation 2, table 2).</summary>
    public static IReadOnlyList<ValueOption> VoicePromptLanguages { get; } =
    [
        new(0x01, "English"),
        new(0x02, "French"),
        new(0x03, "German"),
        new(0x04, "Spanish"),
        new(0x05, "Italian"),
        new(0x06, "Portuguese"),
        new(0x0D, "Portuguese (Brazil)"),
        new(0x07, "Dutch"),
        new(0x08, "Swedish"),
        new(0x09, "Finnish"),
        new(0x0A, "Russian"),
        new(0x0B, "Japanese"),
        new(0x0F, "Korean"),
        new(0x10, "Turkish"),
        new(0xF0, "Chinese"),
    ];
}
