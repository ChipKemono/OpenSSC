using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>The preset equaliser, A13 and A14, and the custom equaliser, A15 (spec §4.9 "Equaliser" and §5.4).</summary>
public class EqualizerCodecTests
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1, G2 = ProtocolGeneration.Gen2;

    [Theory] // "A set with N = 0 selects the preset only"
    [InlineData(0x00, 0x10, null, "58001000")]
    [InlineData(0x01, 0x16, null, "58011600")] // generation 1
    [InlineData(0x02, 0x14, null, "58021400")]
    [InlineData(0x03, 0x10, 0x02, "5803100200")]
    [InlineData(0x04, 0xA0, null, "5804A000")]
    public void SelectPreset(byte sub, byte preset, int? bassMode, string expected) =>
        Assert.Equal(expected, Hex(EqualizerCodec.SelectPreset(sub, preset, (byte?)bassMode)));

    [Theory]
    [InlineData(0x00, 0xA0, null, new[] { 10, 12, 11, 10, 9, 10 }, "5800A0060A0C0B0A090A")]
    [InlineData(0x01, 0xA1, null, new[] { 0, 20, 10, 10, 10, 10 }, "5801A10600140A0A0A0A")]
    [InlineData(0x03, 0xA0, 0x01, new[] { 10, 11 }, "5803A001020A0B")]
    [InlineData(0x04, 0xA0, null, new[] { 6, 6, 6, 6, 6, 6, 6, 6, 6, 12 }, "5804A00A0606060606060606060C")]
    [InlineData(0x00, 0xA0, null, new[] { -1, 300 }, "5800A00200FF")] // values that don't fit are clamped
    public void SetBands(byte sub, byte preset, int? bassMode, int[] bands, string expected)
    {
        var set = EqualizerCodec.SetBands(sub, preset, (byte?)bassMode, bands);
        Assert.Equal(expected, Hex(set));

        var state = EqualizerCodec.Decode(T1("59" + expected[2..]), G2)!;
        Assert.Equal((preset, (byte?)bassMode), (state.Preset, state.BassMode));
        Assert.Equal(bands.Select(b => Math.Clamp(b, 0, 255)), state.Bands);
    }

    [Theory]
    [InlineData(G2, "5700 10 06 0A0C0B0A090A", 0x10, null, "10 12 11 10 9 10")]
    [InlineData(G2, "5900 FF 00", 0xFF, null, "")]
    [InlineData(G2, "5703 10 02 03 0A0B0C", 0x10, 0x02, "10 11 12")]
    [InlineData(G2, "5704 A0 02 0014", 0xA0, null, "0 20")]
    [InlineData(G1, "5701 10 06 0A0A0A0A0A0A", 0x10, null, "10 10 10 10 10 10")]
    [InlineData(G1, "5703 10 02 0A0B", 0x10, null, "10 11")]      // generation 1 has no bass-mode byte
    [InlineData(G2, "5700 10 06 0A0C", 0x10, null, "10 12")]      // fewer bands than declared
    [InlineData(G2, "5700 10 02 0A0C0B", 0x10, null, "10 12")]    // more
    [InlineData(G2, "5703 10 02", 0x10, 0x02, "")]
    public void Decode(ProtocolGeneration generation, string hex, byte preset, int? bassMode, string bands)
    {
        var state = EqualizerCodec.Decode(T1(hex), generation)!;
        Assert.Equal((preset, (byte?)bassMode), (state.Preset, state.BassMode));
        Assert.Equal(bands, string.Join(' ', state.Bands));
    }

    [Fact]
    public void Decode_NeedsPresetAndCount()
    {
        foreach (var message in Truncations(T1("5700100A"))) Assert.Null(EqualizerCodec.Decode(message, G2));
        foreach (var message in Truncations(T1("5700 10 06 0A0C0B0A090A")).Skip(4))
            Assert.Equal(message.Length - 4, EqualizerCodec.Decode(message, G2)!.Bands.Count);
    }

    [Theory]
    [InlineData("5100", null, null)]
    [InlineData("5100 06", 6, null)]
    [InlineData("5100 06 15", 6, 21)]
    [InlineData("5100 0A 0D", 10, 13)]
    [InlineData("5100 00 01", null, null)] // no bands, one step
    [InlineData("5100 11 41", null, null)] // more than any known device has
    public void Capability_ReadsPlausibleSizes(string hex, int? bands, int? steps)
    {
        var capability = EqualizerCodec.DecodeCapability(T1(hex));
        Assert.Equal((bands, steps), (capability.BandCount, capability.Steps));
        Assert.Null(capability.Presets);
    }

    /// <summary>Characterisation: records what the code accepts today, not confirmed by a source. The preset list's layout is a guess.</summary>
    public class PresetListCharacterisation
    {
        private const string TwoPresets = "5100 0615 02 10 03414243 11 00";

        [Fact]
        public void NamesAreOptional() =>
            Assert.Equal([(0x10, "ABC"), (0x11, null)], EqualizerCodec.DecodeCapability(T1(TwoPresets)).Presets!);

        [Fact]
        public void AnyOtherLengthIsRefused()
        {
            Assert.All(Truncations(T1(TwoPresets)), m => Assert.Null(EqualizerCodec.DecodeCapability(m).Presets));
            Assert.Null(EqualizerCodec.DecodeCapability(T1(TwoPresets + "00")).Presets);
            Assert.Null(EqualizerCodec.DecodeCapability(T1("5100 0615 00")).Presets);
        }
    }

    // ------------------------------------------------------------------ custom equaliser

    [Theory] // capability: band count, step count
    [InlineData("5131 07 15", 7, 21)]
    [InlineData("5131 10 0D", 16, 13)]
    [InlineData("5131 07 00", 7, 21)] // no steps given: the 21 of a ULT FIELD 7
    public void Custom_Capability(string hex, int bands, int steps) =>
        Assert.Equal((bands, steps), CustomEqCodec.DecodeCapability(T1(hex)));

    [Theory]
    [InlineData("5131 00 15")]
    [InlineData("5131 11 15")]
    [InlineData("5131 07")]
    [InlineData("5130 07 15")]
    [InlineData("5331 07 15")]
    public void Custom_CapabilityRefusesOtherShapes(string hex) => Assert.Null(CustomEqCodec.DecodeCapability(T1(hex)));

    [Theory] // label types (spec §5.4): 00 none, 01 hertz, 02 kilohertz, 10 device-specific
    [InlineData("5B31 07 01003F 0100A0 010190 0103E8 010BB8 011770 013E80", "63 | 160 | 400 | 1k | 3k | 6k | 16k")] // ULT FIELD 7
    [InlineData("5D31 04 100001 020010 000000 100002", "Clear Bass | 16k | Band 3 | Band 4")]
    [InlineData("5B31 02 01003F 0100", "63 | Band 2")] // cut short
    [InlineData("5B31 02", "Band 1 | Band 2")]
    [InlineData("5B31 00", "")]
    public void Custom_BandLabels(string hex, string expected) =>
        Assert.Equal(expected, string.Join(" | ", CustomEqCodec.DecodeBandLabels(T1(hex))!));

    [Fact]
    public void Custom_BandsRoundTrip()
    {
        int[] bands = [10, 12, 13, 10, 9, 10, 11];
        var set = CustomEqCodec.SetBands(bands);

        Assert.Equal("5831070A0C0D0A090A0B", Hex(set));
        Assert.Equal(bands, CustomEqCodec.DecodeBands(T1("5731070A0C0D0A090A0B")));
        Assert.Equal(bands, CustomEqCodec.DecodeBands(T1("5931070A0C0D0A090A0B")));
        Assert.Equal("58310200FF", Hex(CustomEqCodec.SetBands([-3, 999])));
    }

    [Fact]
    public void Custom_OtherMessagesAreRefused()
    {
        foreach (string hex in new[] { "", "57", "5731", "573007", "583107", "5631" })
        {
            Assert.Null(CustomEqCodec.DecodeBands(T1(hex)));
            Assert.Null(CustomEqCodec.DecodeBandLabels(T1(hex)));
        }
        Assert.Null(CustomEqCodec.DecodeBands(T2("5731010A")));
    }
}
