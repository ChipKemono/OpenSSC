using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;
using static OpenSSC.Core.Messages.MessageGroups;

namespace OpenSSC.ViewModels.Features.Generic;

/// <summary>
/// Every simple on/off or list setting OpenSSC knows, with the capability IDs that enable it
/// (spec §5.1). Sub-functions not stated in the spec follow its pattern of sub-function =
/// capability ID minus the group base; those, and value positions inferred from the shared
/// conventions, are marked experimental.
/// <para>To add a setting of this kind, add a definition here. Nothing else is needed.</para>
/// </summary>
public static class SettingDefinitions
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1;
    private const ProtocolGeneration G2 = ProtocolGeneration.Gen2;

    private static SettingAddress T1(byte group, byte sub) => new(ControlTable.Table1, group, sub);
    private static SettingAddress T2(byte group, byte sub) => new(ControlTable.Table2, group, sub);

    private static IReadOnlyList<ValueOption> SoundEffects { get; } =
        new byte[] { 0x00, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06 }.Select(c => new ValueOption(c, EqualizerValues.SoundEffectName(c, false))).ToArray();

    private static IReadOnlyList<ValueOption> SyncOffsets { get; } =
        Enumerable.Range(0, 6).Select(i => new ValueOption((byte)i, $"{i * 10} ms")).ToArray();

    private const string UpscalingFallback = "DSEE upscaling";
    private const string UpscalingDescription = "Upscales compressed music to restore detail lost in compression";

    /// <summary>The model's DSEE version, from the catalogue, until the device names it itself.</summary>
    private static string? UpscalingTitle(FeatureContext c) => c.Model?.Upscaling;

    /// <summary>Generation 2 upscaling indicator: common status 0x13 / 0x15, sub-function 0x03, variant at offset 2.</summary>
    private static string? Gen2UpscalingIndicator(ProtocolMessage m) =>
        m.Table == ControlTable.Table1 && m.Id is 0x13 or 0x15 && m.SubFunction == 0x03 && m.ByteAt(2) is { } v
            ? CommonValues.UpscalingName(v) : null;

    /// <summary>Generation 1 upscaling indicator: reply 0x15 / notification 0x17, variant at offset 2.</summary>
    private static string? Gen1UpscalingIndicator(ProtocolMessage m) =>
        m.Table == ControlTable.Table1 && m.Id is Gen1Table1.UpscalingIndicatorReply or Gen1Table1.UpscalingIndicatorNotify &&
        m.ByteAt(2) is { } v ? CommonValues.UpscalingName(v) : null;

    public static IReadOnlyList<SettingDefinition> All { get; } =
    [
        // ---------------------------------------------------------------- Sound
        new()
        {
            Title = UpscalingFallback, Description = UpscalingDescription,
            Glyph = Glyphs.Music, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x01), Capabilities = [0xE2], Coding = OnOffCoding.OneIsOn,
            ExclusiveGroup = "upscaling", Experimental = false,
            TitleFor = UpscalingTitle, TitleFromMessage = Gen2UpscalingIndicator,
        },
        new()
        {
            Title = UpscalingFallback, Description = UpscalingDescription,
            Glyph = Glyphs.Music, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x0B), Capabilities = [0xED], Coding = OnOffCoding.OneIsOn,
            ExclusiveGroup = "upscaling",
            TitleFor = UpscalingTitle, TitleFromMessage = Gen2UpscalingIndicator,
        },
        new()
        {
            Title = UpscalingFallback, Description = UpscalingDescription,
            Glyph = Glyphs.Music, Section = FeatureSection.Sound, Generation = G1,
            Address = T1(Gen1Table1.Audio, 0x02), Capabilities = [0xE2], ValueOffset = 3, Coding = OnOffCoding.OneIsOn,
            Experimental = false,
            TitleFor = UpscalingTitle, TitleFromMessage = Gen1UpscalingIndicator,
        },
        new()
        {
            Title = "Spatial sound", Description = "Places music around you, as if from speakers in the room",
            Glyph = Glyphs.Spatial, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Spatial, 0x00), Capabilities = [0xB0],
        },
        new()
        {
            Title = "Sound field optimisation", Description = "Tunes the sound to the space around the speaker",
            Glyph = Glyphs.Speaker, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Calibration, 0x30), Capabilities = [0x83],
            UnavailableReason = SpeakerValues.SoundFieldBlocker, Experimental = false,
        },
        new()
        {
            Title = "Sound leakage reduction", Description = "Keeps your music from being heard by people nearby",
            Glyph = Glyphs.Shield, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x07), Capabilities = [0xE9],
        },
        new()
        {
            Title = "TV audio clarity", Description = "Makes TV dialogue easier to follow",
            Glyph = Glyphs.Television, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Calibration, 0x31), Capabilities = [0x84],
        },
        new()
        {
            Title = "TV audio sync", Description = "Delays the sound to line up with the picture",
            Glyph = Glyphs.Timer, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Calibration, 0x31), Capabilities = [0x84], ValueOffset = 3, Options = SyncOffsets,
            QueryStatus = false,
        },
        new()
        {
            Title = "Button sound effect", Description = "The sound effect the device's own button switches to",
            Glyph = Glyphs.Equalizer, Section = FeatureSection.Sound, Generation = G2,
            Address = T1(Gen2Table1.Equalizer, 0x40), Capabilities = [0x58], Options = SoundEffects,
        },
        new()
        {
            Title = "Virtual venue", Description = "Simulates listening in a larger space",
            Glyph = Glyphs.Spatial, Section = FeatureSection.Sound, Generation = G1,
            Address = T1(Gen1Table1.VirtualSound, 0x01), Capabilities = [0x41], ValueOffset = -1,
            Options = EqualizerValues.VirtualVenues,
        },
        new()
        {
            Title = "Sound position", Description = "Moves the sound image around you",
            Glyph = Glyphs.Spatial, Section = FeatureSection.Sound, Generation = G1,
            Address = T1(Gen1Table1.VirtualSound, 0x02), Capabilities = [0x42], ValueOffset = -1,
            Options = EqualizerValues.SoundPositions,
        },

        // ---------------------------------------------------------------- Noise control
        new()
        {
            Title = "Adjust noise control by activity", Description = "Changes noise control when you're walking, travelling or staying put",
            Glyph = Glyphs.Ambient, Section = FeatureSection.NoiseControl, Generation = G2,
            Address = T1(Gen2Table1.Sensing, 0x00), Capabilities = [0x70],
        },
        new()
        {
            Title = "Adaptive control", Description = "Lets the device adapt its settings to your surroundings",
            Glyph = Glyphs.Ambient, Section = FeatureSection.NoiseControl, Generation = G2,
            Address = T1(Gen2Table1.Sensing, 0x01), Capabilities = [0x71],
        },

        // ---------------------------------------------------------------- Controls
        new()
        {
            Title = "Pause when taken off", Description = "Pauses music when you take it off and resumes when you put it back on",
            Glyph = Glyphs.Eye, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x01), Capabilities = [0xF1],
        },
        new()
        {
            Title = "Pause when taken off", Description = "Pauses music when you take it off and resumes when you put it back on",
            Glyph = Glyphs.Eye, Section = FeatureSection.Controls, Generation = G1,
            Address = T1(Gen1Table1.System, 0x03), Capabilities = [0xF3], ValueOffset = 3, Coding = OnOffCoding.OneIsOn,
            Experimental = false,
        },
        new()
        {
            Title = "Start playback automatically", Description = "Resumes music when the device connects or is put on",
            Glyph = Glyphs.Play, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.Spatial, 0x01), Capabilities = [0xB1], ExclusiveGroup = "autoplay",
        },
        new()
        {
            Title = "Start playback automatically", Description = "Resumes music when the device connects or is put on",
            Glyph = Glyphs.Play, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.Spatial, 0x02), Capabilities = [0xB8], ExclusiveGroup = "autoplay",
        },
        new()
        {
            Title = "Voice assistant", Description = "The assistant the device's button or wake word calls",
            Glyph = Glyphs.Microphone, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x04), Capabilities = [0xF4], Options = ControlValues.VoiceAssistants,
        },
        new()
        {
            Title = "Wake word", Description = "Start the voice assistant by speaking its wake word",
            Glyph = Glyphs.Microphone, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x05), Capabilities = [0xF5],
        },
        new()
        {
            Title = "Head gestures", Description = "Nod or shake your head to answer calls and dismiss notifications",
            Glyph = Glyphs.Gesture, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x0F), Capabilities = [0xFF],
        },
        new()
        {
            Title = "Automatic volume", Description = "Adjusts volume to the noise around you",
            Glyph = Glyphs.Volume, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x0A), Capabilities = [0xFA],
        },
        new()
        {
            Title = "Vibration", Description = "Vibrate for alerts and confirmations",
            Glyph = Glyphs.Vibrate, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x00), Capabilities = [0xF0],
        },
        new()
        {
            Title = "Vibration", Description = "Vibrate for alerts and confirmations",
            Glyph = Glyphs.Vibrate, Section = FeatureSection.Controls, Generation = G1,
            Address = T1(Gen1Table1.System, 0x01), Capabilities = [0xF1], ValueOffset = -1, Coding = OnOffCoding.OneIsOn,
        },
        new()
        {
            Title = "Microphone control", Description = "Mute and unmute the microphone from the headphone controls",
            Glyph = Glyphs.Microphone, Section = FeatureSection.Controls, Generation = G2,
            Address = T2(Gen2Table2.System, 0x0B), Capabilities = [0xF9],
        },
        new()
        {
            Title = "Ear tip material", Description = "Used by the fit test and the noise cancelling optimiser",
            Glyph = Glyphs.Earbuds, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x07), Capabilities = [0xF7], Options = ControlValues.EarTipMaterials,
            QueryStatus = false,
        },
        new()
        {
            Title = "Ear tip size", Description = "Used by the fit test and the noise cancelling optimiser",
            Glyph = Glyphs.Earbuds, Section = FeatureSection.Controls, Generation = G2,
            Address = T1(Gen2Table1.System, 0x07), Capabilities = [0xF7], ValueOffset = 3, Options = ControlValues.EarTipSizes,
            QueryStatus = false,
        },

        // ---------------------------------------------------------------- Lights & party
        new()
        {
            Title = "Default light colour", Description = "The colour the lights use when no other effect is chosen",
            Glyph = Glyphs.Palette, Section = FeatureSection.Lighting, Generation = G2,
            Address = T2(Gen2Table2.System, 0x10), Capabilities = [0xFE], Options = SpeakerValues.DefaultLightingColours,
        },
        // ---------------------------------------------------------------- Connections
        new()
        {
            Title = "Keep sound on the playing device", Description = "Stops another connected device from taking over playback",
            Glyph = Glyphs.Swap, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.DeviceManagement, 0x01), Capabilities = [0x31], QueryStatus = false, Experimental = false,
        },
        new()
        {
            Title = "Music hand-over", Description = "Moves playback between your devices automatically",
            Glyph = Glyphs.Swap, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.DeviceManagement, 0x03), Capabilities = [0x34],
        },
        new()
        {
            Title = "Switch to the playing device", Description = "Connects automatically to the device that starts playing",
            Glyph = Glyphs.Shuffle, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.System, 0x09), Capabilities = [0xF7], ExclusiveGroup = "autoswitch",
        },
        new()
        {
            Title = "Switch to the playing device", Description = "Connects automatically to the device that starts playing",
            Glyph = Glyphs.Shuffle, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.System, 0x0A), Capabilities = [0xF8], ExclusiveGroup = "autoswitch",
        },
        new()
        {
            Title = "Input", Description = "Where the speaker takes its sound from",
            Glyph = Glyphs.Input, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.System, 0x0C), Capabilities = [0xFA], Options = SpeakerValues.InputSources,
            OptionsFromCapability = true, ModelOptions = m => m?.InputSources,
        },
        new()
        {
            Title = "Bluetooth connection quality", Description = "Sound quality allows LDAC; a stable connection reduces drop-outs",
            Glyph = Glyphs.Network, Section = FeatureSection.Connections, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x00), Capabilities = [0xE1], Options = ConnectionValues.ConnectionPriorities,
            ExclusiveGroup = "priority", Experimental = false,
        },
        new()
        {
            Title = "Bluetooth connection quality", Description = "Sound quality allows LDAC; a stable connection reduces drop-outs",
            Glyph = Glyphs.Network, Section = FeatureSection.Connections, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x02), Capabilities = [0xE3], Options = ConnectionValues.ConnectionPriorities,
            ExclusiveGroup = "priority",
        },
        new()
        {
            Title = "Bluetooth connection quality", Description = "Sound quality allows LDAC; a stable connection reduces drop-outs",
            Glyph = Glyphs.Network, Section = FeatureSection.Connections, Generation = G1,
            Address = T1(Gen1Table1.Audio, 0x01), Capabilities = [0xE1], ValueOffset = -1, Options = ConnectionValues.ConnectionPriorities,
        },
        new()
        {
            Title = "Audio connection", Description = "Classic Bluetooth audio, or LE Audio for lower power and latency",
            Glyph = Glyphs.Bluetooth, Section = FeatureSection.Connections, Generation = G2,
            Address = T1(Gen2Table1.Audio, 0x05), Capabilities = [0xE7], Options = ConnectionValues.ConnectionModes,
        },
        new()
        {
            Title = "LE Audio mode", Description = "Prefer a reliable connection, or the lowest latency for games and video",
            Glyph = Glyphs.Game, Section = FeatureSection.Connections, Generation = G2,
            Address = T2(Gen2Table2.LeAudio, 0x02), Capabilities = [0x62], Options = ConnectionValues.LeConnectionModes,
        },
        new()
        {
            Title = "Bluetooth LE connection", Description = "Allow connections over Bluetooth Low Energy",
            Glyph = Glyphs.Bluetooth, Section = FeatureSection.Connections, Generation = G2,
            Address = T1(Gen2Table1.Spatial, 0x10), Capabilities = [0xB2],
        },

        // ---------------------------------------------------------------- Battery & power
        new()
        {
            Title = "Battery care", Description = "Stops charging early to slow battery wear",
            Glyph = Glyphs.Leaf, Section = FeatureSection.Power, Generation = G2,
            Address = T1(Gen2Table1.Power, 0x0C), Capabilities = [0x2C], ExclusiveGroup = "batterycare", Experimental = false,
        },
        new()
        {
            Title = "Battery care", Description = "Stops charging early to slow battery wear",
            Glyph = Glyphs.Leaf, Section = FeatureSection.Power, Generation = G2,
            Address = T2(Gen2Table2.Power, 0x01), Capabilities = [0x22], ExclusiveGroup = "batterycare", Experimental = false,
        },
        new()
        {
            Title = "Power saving", Description = "Saves battery by limiting some features",
            Glyph = Glyphs.Leaf, Section = FeatureSection.Power, Generation = G2,
            Address = T1(Gen2Table1.Power, 0x06), Capabilities = [0x26],
        },
        new()
        {
            Title = "Power saving", Description = "Saves battery by limiting some features",
            Glyph = Glyphs.Leaf, Section = FeatureSection.Power, Generation = G1,
            Address = T1(Gen1Table1.System, 0x02), Capabilities = [0xF2], ValueOffset = -1, Coding = OnOffCoding.OneIsOn,
        },
        new()
        {
            Title = "Extended battery life", Description = "Makes the battery last longer by limiting some features",
            SpeakerTitle = "STAMINA mode",
            SpeakerDescription = "Turns off ULT sound modes and the lighting effects to make the battery last longer",
            Glyph = Glyphs.Leaf, Section = FeatureSection.Power, Generation = G2,
            Address = T1(Gen2Table1.Power, 0x0E), Capabilities = [0x2E],
        },
        new()
        {
            Title = "Auto standby", Description = "Turns off after about 15 minutes without sound",
            Glyph = Glyphs.Standby, Section = FeatureSection.Power, Generation = G2,
            Address = T2(Gen2Table2.Power, 0x00), Capabilities = [0x20],
        },
        new()
        {
            Title = "Connect from standby", Description = "Lets your devices wake it and connect while it's switched off",
            Glyph = Glyphs.Standby, Section = FeatureSection.Power, Generation = G2,
            Address = T1(Gen2Table1.Power, 0x0D), Capabilities = [0x2D],
        },
        new()
        {
            Title = "Touch panel light", Description = "Turns the touch panel light off automatically",
            Glyph = Glyphs.Lightbulb, Section = FeatureSection.Power, Generation = G2,
            Address = T1(Gen2Table1.Power, 0x0F), Capabilities = [0x2F],
        },

        // ---------------------------------------------------------------- System
        new()
        {
            Title = "Voice prompts", Description = "Spoken guidance for power, connections and modes",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x01), Capabilities = [0x41], ExclusiveGroup = "prompts",
        },
        new()
        {
            Title = "Voice prompts", Description = "Spoken guidance for power, connections and modes",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x02), Capabilities = [0x42], ExclusiveGroup = "prompts",
        },
        new()
        {
            Title = "Voice prompts", Description = "Spoken guidance for power, connections and modes",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x20), Capabilities = [0x44], ExclusiveGroup = "prompts",
        },
        new()
        {
            Title = "Voice prompts", Description = "Spoken guidance for power, connections and modes",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x00), Capabilities = [0x40], ExclusiveGroup = "prompts",
        },
        new()
        {
            Title = "Voice prompts", Description = "Spoken guidance for power, connections and modes",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G1,
            Address = T2(Gen1Table2.VoicePrompts, 0x01), Capabilities = [0x39], QuerySuffix = [0x01], ValueOffset = 3,
            Coding = OnOffCoding.OneIsOn, Experimental = false,
        },
        new()
        {
            Title = "Voice prompt language", Description = "The language of the spoken guidance",
            Glyph = Glyphs.Language, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x01), Capabilities = [0x41], ValueOffset = 3,
            Options = ControlValues.VoicePromptLanguages, ExclusiveGroup = "language", QueryStatus = false,
        },
        new()
        {
            Title = "Voice prompt language", Description = "The language of the spoken guidance",
            Glyph = Glyphs.Language, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x02), Capabilities = [0x42], ValueOffset = 3,
            Options = ControlValues.VoicePromptLanguages, ExclusiveGroup = "language", QueryStatus = false,
        },
        new()
        {
            Title = "Voice prompt language", Description = "The language of the spoken guidance",
            Glyph = Glyphs.Language, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x20), Capabilities = [0x44], ValueOffset = 3,
            Options = ControlValues.VoicePromptLanguages, ExclusiveGroup = "language", QueryStatus = false,
        },
        new()
        {
            Title = "Spoken battery level", Description = "Announces the battery level when you turn it on",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x30), Capabilities = [0x46],
        },
        new()
        {
            Title = "Power on and off sound", Description = "Plays a sound when you turn it on or off",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x31), Capabilities = [0x47],
        },
        new()
        {
            Title = "Effect beeps", Description = "Short beeps when you change settings on the device",
            Glyph = Glyphs.Bell, Section = FeatureSection.System, Generation = G2,
            Address = T2(Gen2Table2.VoicePrompts, 0x32), Capabilities = [0x48],
        },
    ];
}
