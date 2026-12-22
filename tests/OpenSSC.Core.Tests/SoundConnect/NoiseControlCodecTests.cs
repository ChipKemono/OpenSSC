using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using static OpenSSC.Core.Codecs.NoiseMode;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>
/// Every noise-control layout of both generations, A6 and A7 (spec §4.9 "Noise and ambient control", values in §5.3).
/// Generation 2: [id, layout, change state, effect, fields]. Generation 1: [id, layout, effect, NC kind, NC value,
/// ambient kind, voice, level].
/// </summary>
public class NoiseControlCodecTests
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1, G2 = ProtocolGeneration.Gen2;

    [Theory] // capability to layout: spec §5.1, generation 2 table 1
    [InlineData(G2, "61:01 64:13 65:14 66:21 67:22 6A:16 6B:17 6C:18 6D:19")]
    [InlineData(G1, "61:01 62:02 63:03")] // spec §4.9, generation-1 layout selector
    public void LayoutForCapability(ProtocolGeneration generation, string expected)
    {
        byte? LayoutFor(byte id) => generation == G2 ? NoiseControlCodec.Gen2LayoutFor(id) : NoiseControlCodec.Gen1LayoutFor(id);
        var found = Enumerable.Range(0, 256).Where(id => LayoutFor((byte)id) is not null).ToList();

        Assert.Equal(expected, string.Join(' ', found.Select(id => $"{id:X2}:{LayoutFor((byte)id):X2}")));
        Assert.All(found, id => Assert.True(NoiseControlCodec.IsSupportedLayout(generation, LayoutFor((byte)id)!.Value)));
    }

    [Theory]
    [InlineData(0x01, "6601")]
    [InlineData(0x17, "6617")]
    [InlineData(0x22, "6622")]
    public void Query(byte layout, string expected) => Assert.Equal(expected, Hex(NoiseControlCodec.Query(layout)));

    /// <summary>Message, mode, voice, level, strength, adaptation state, sensitivity.</summary>
    public static TheoryData<string, NoiseMode, bool, int, int?, int?, int?> Gen2Replies => new()
    {
        // 01: NC on/off (00 = on)
        { "6701 0101 00", NoiseCancelling, false, 0, null, null, null },
        { "6701 0101 01", Off, false, 0, null, null, null },
        { "6701 0100 00", Off, false, 0, null, null, null },
        // 13: NC on/off, voice, level
        { "6713 0101 00 00 14", NoiseCancelling, false, 20, null, null, null },
        { "6713 0101 01 01 05", Ambient, true, 5, null, null, null },
        { "6713 0100 01 00 0A", Off, false, 10, null, null, null },
        // 14: NC strength (00 = off), voice, level
        { "6714 0101 02 00 14", NoiseCancelling, false, 20, 2, null, null },
        { "6714 0101 05 00 14", NoiseCancelling, false, 20, 5, null, null },
        { "6714 0101 00 01 0A", Ambient, true, 10, null, null, null },
        { "6714 0100 01 00 0A", Off, false, 10, 1, null, null },
        // 16: mode, NC strength, voice, level
        { "6716 0101 00 03 00 14", NoiseCancelling, false, 20, 3, null, null },
        { "6716 0101 01 02 01 07", Ambient, true, 7, 2, null, null },
        { "6716 0100 01 02 00 07", Off, false, 7, 2, null, null },
        // 17: mode, voice, level (observed on a WH-1000XM5)
        { "6717 0101 00 00 14", NoiseCancelling, false, 20, null, null, null },
        { "6717 0101 01 01 01", Ambient, true, 1, null, null, null },
        { "6717 0100 01 00 FF", Off, false, 255, null, null, null },
        // 18: as 17
        { "6718 0101 00 00 14", NoiseCancelling, false, 20, null, null, null },
        { "6718 0101 01 01 05", Ambient, true, 5, null, null, null },
        { "6718 0100 00 00 05", Off, false, 5, null, null, null },
        // 19: as 17, then noise adaptation (00 on, 01 off, 02 paused) and its sensitivity
        { "6719 0101 00 00 14 00 00", NoiseCancelling, false, 20, null, 0, 0 },
        { "6719 0101 01 01 05 01 02", Ambient, true, 5, null, 1, 2 },
        { "6719 0100 01 00 05 02 01", Off, false, 5, null, 2, 1 },
        // 21: voice, ambient on/off (00 = on)
        { "6721 0101 01 00", Ambient, true, 0, null, null, null },
        { "6721 0101 00 01", Off, false, 0, null, null, null },
        { "6721 0100 00 00", Off, false, 0, null, null, null },
        // 22: voice, level
        { "6722 0101 01 0F", Ambient, true, 15, null, null, null },
        { "6722 0100 00 0F", Off, false, 15, null, null, null },
    };

    [Theory, MemberData(nameof(Gen2Replies))]
    public void Gen2_Decode(string hex, NoiseMode mode, bool voice, int level, int? strength, int? adaptation, int? sensitivity)
    {
        var reply = T1(hex);
        var state = NoiseControlCodec.Decode(reply, G2)!;
        Assert.Equal((reply[1], mode, false, voice, level), (state.Layout, state.Mode, state.ChangeInProgress, state.VoiceFocus, state.AmbientLevel));
        Assert.Equal((strength, adaptation, sensitivity), (state.Strength, state.AdaptationState, state.AdaptationSensitivity));

        // A notification has the same layout, and change state 00 means "in progress" (spec §6.4).
        var changing = T1("69" + Hex(reply.Payload)[2..4] + "00" + Hex(reply.Payload)[6..]);
        Assert.Equal(state with { ChangeInProgress = true }, NoiseControlCodec.Decode(changing, G2));
    }

    [Theory, MemberData(nameof(Gen2Replies))]
    public void Gen2_CutShortIsRefusedAtEveryLength(string hex, NoiseMode mode, bool voice, int level, int? strength, int? adaptation, int? sensitivity)
    {
        _ = (mode, voice, level, strength, adaptation, sensitivity);
        Assert.All(Truncations(T1(hex)), m => Assert.Null(NoiseControlCodec.Decode(m, G2)));
    }

    [Theory]
    [InlineData(G2, 0x01, "NoiseCancelling")]
    [InlineData(G2, 0x13, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus")]
    [InlineData(G2, 0x14, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus, Strength")]
    [InlineData(G2, 0x16, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus, Strength")]
    [InlineData(G2, 0x17, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus")]
    [InlineData(G2, 0x18, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus")]
    [InlineData(G2, 0x19, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus, Adaptation")]
    [InlineData(G2, 0x21, "Ambient, VoiceFocus")]
    [InlineData(G2, 0x22, "Ambient, AmbientLevel, VoiceFocus")]
    [InlineData(G1, 0x01, "NoiseCancelling")]
    [InlineData(G1, 0x02, "NoiseCancelling, Ambient, AmbientLevel, VoiceFocus")]
    [InlineData(G1, 0x03, "Ambient, AmbientLevel, VoiceFocus")]
    public void Features_FollowTheLayoutsFields(ProtocolGeneration generation, byte layout, string features) =>
        Assert.Equal(features, NoiseControlCodec.Decode(T1($"67{layout:X2}01010000000000"), generation)!.Features.ToString());

    [Theory] // spec §4.9 lists 11, 12 and 15 as not determined, and 30 and 40 as other things
    [InlineData(G2, "02 03 11 12 15 20 23 30 40 FF")]
    [InlineData(G1, "00 04 13 17 22 FF")]
    public void OtherLayouts_AreRefused(ProtocolGeneration generation, string layouts)
    {
        foreach (byte layout in Bytes(layouts))
        {
            Assert.Null(NoiseControlCodec.Decode(T1($"67{layout:X2}01010000000000"), generation));
            Assert.False(NoiseControlCodec.IsSupportedLayout(generation, layout));
        }
    }

    [Theory] // table 2, our own query and set, and another group
    [InlineData(2, "67170101000014")]
    [InlineData(1, "66170101000014")]
    [InlineData(1, "68170101000014")]
    [InlineData(1, "77170101000014")]
    public void OtherMessages_AreRefused(int table, string hex) =>
        Assert.Null(NoiseControlCodec.Decode(table == 1 ? T1(hex) : T2(hex), G2));

    /// <summary>Last report, then the request (mode, voice, level, strength, adaptation, sensitivity), then the exact set.</summary>
    public static TheoryData<string, NoiseMode, bool?, int?, int?, int?, int?, string> Gen2Sets => new()
    {
        { "6701010001", NoiseCancelling, null, null, null, null, null, "6801010100" },
        { "6701010100", Off, null, null, null, null, null, "6801010001" },

        { "67130101000014", Ambient, true, 5, null, null, null, "68130101010105" },
        { "67130101010105", NoiseCancelling, null, null, null, null, null, "68130101000105" },
        { "67130101000014", Off, null, null, null, null, null, "68130100000014" },

        { "67140101020014", Ambient, false, 10, null, null, null, "6814010100000A" },
        { "67140101020014", NoiseCancelling, null, null, 3, null, null, "68140101030014" },
        { "67140101050014", NoiseCancelling, true, null, null, null, null, "68140101050114" },
        { "67140101020014", Off, null, null, null, null, null, "68140100020014" },

        { "6716010100020014", Ambient, true, 7, null, null, null, "6816010101020107" },
        { "6716010101020107", NoiseCancelling, null, null, 1, null, null, "6816010100010107" },
        { "6716010100020014", Off, null, null, null, null, null, "6816010000020014" },

        { "67170101010014", NoiseCancelling, false, 20, null, null, null, "68170101000014" },
        { "67170101000014", Ambient, true, 5, null, null, null, "68170101010105" },
        { "67170101010005", Off, null, null, null, null, null, "68170100010005" },
        { "67170000010005", Ambient, null, null, null, null, null, "68170101010005" }, // a set is always "change complete"

        { "67180101000014", Ambient, true, 5, null, null, null, "68180101010105" },
        { "67180101010105", NoiseCancelling, null, null, null, null, null, "68180101000105" },
        { "67180101000014", Off, null, null, null, null, null, "68180100000014" },

        { "671901010000140000", Ambient, false, 12, null, null, null, "6819010101000C0000" },
        { "671901010000140000", NoiseCancelling, null, null, null, 1, null, "681901010000140100" },
        { "671901010000140000", NoiseCancelling, null, null, null, null, 2, "681901010000140002" },
        { "671901010000140102", Off, null, null, null, null, null, "681901000000140102" },

        { "672101010000", Ambient, true, null, null, null, null, "682101010100" },
        { "672101000101", Ambient, null, null, null, null, null, "682101010100" },
        { "672101010000", Off, null, null, null, null, null, "682101000001" },

        { "67220101000A", Ambient, true, 15, null, null, null, "68220101010F" },
        { "67220101000A", Off, null, null, null, null, null, "68220100000A" },

        // Bytes after the known fields go back as they came.
        { "67170101000014AB", Ambient, null, null, null, null, null, "68170101010014AB" },
    };

    [Theory, MemberData(nameof(Gen2Sets))]
    public void Gen2_Encode(string last, NoiseMode mode, bool? voice, int? level, int? strength, int? adaptation, int? sensitivity, string expected) =>
        AssertEncodes(G2, last, new(mode, voice, level, (byte?)strength, (byte?)adaptation, (byte?)sensitivity), expected);

    [Theory] // 00 off, 01 on, 10 adjusting, 11 adjusted
    [InlineData("6702 11 02 02 01 00 00", NoiseCancelling, false, false, 0)] // public WH-1000XM4 traffic
    [InlineData("6702 10 02 02 01 00 00", NoiseCancelling, true, false, 0)]
    [InlineData("6702 01 02 01 01 00 00", NoiseCancelling, false, false, 0)]
    [InlineData("6702 11 02 00 01 01 0F", Ambient, false, true, 15)]
    [InlineData("6702 00 02 02 01 00 00", Off, false, false, 0)]
    [InlineData("6701 11 02 02 01 00 00", NoiseCancelling, false, false, 0)]
    [InlineData("6701 11 02 00 01 00 00", Off, false, false, 0)]
    [InlineData("6703 11 00 00 01 00 0C", Ambient, false, false, 12)]
    [InlineData("6703 00 00 00 01 00 0C", Off, false, false, 12)]
    public void Gen1_Decode(string hex, NoiseMode mode, bool changing, bool voice, int level)
    {
        var state = NoiseControlCodec.Decode(T1(hex), G1)!;
        Assert.Equal((mode, changing, voice, level), (state.Mode, state.ChangeInProgress, state.VoiceFocus, state.AmbientLevel));
        Assert.Equal(state, NoiseControlCodec.Decode(T1("69" + hex[2..]), G1));
    }

    [Theory]
    [InlineData("6702110200010014", NoiseCancelling, null, null, "6802110202010000")] // level 0 while cancelling, as in public traffic
    [InlineData("6702110202010000", Ambient, false, 12, "680211020001000C")]
    [InlineData("6702110202010000", Ambient, true, 20, "6802110200010114")]
    [InlineData("6702110202010000", Off, null, null, "6802000202010000")]
    [InlineData("6702100202010000", NoiseCancelling, null, null, "6802110202010000")]
    [InlineData("670200000001000A", NoiseCancelling, null, null, "6802110001010000")] // NC kind 00 is on/off, so on is 01
    [InlineData("6701000200", NoiseCancelling, null, null, "6801110202")]
    [InlineData("6701110202", Off, null, null, "6801000202")]
    [InlineData("670300000001000A", Ambient, true, 5, "6803110000010105")]
    [InlineData("670311000001000A", Off, null, null, "680300000001000A")]
    public void Gen1_Encode(string last, NoiseMode mode, bool? voice, int? level, string expected) =>
        AssertEncodes(G1, last, new(mode, voice, level), expected);

    private static void AssertEncodes(ProtocolGeneration generation, string last, NoiseControlRequest request, string expected)
    {
        var report = T1(last);
        var set = NoiseControlCodec.Encode(report, generation, request);
        Assert.Equal(expected, Hex(set));
        Assert.Equal(last, Hex(report.Payload)); // the kept report isn't edited

        // The device answers with the same fields in a notification: it must read back as what was asked for.
        var state = NoiseControlCodec.Decode(T1("69" + expected[2..]), generation)!;
        Assert.Equal(request.Mode, state.Mode);
        Assert.False(state.ChangeInProgress);
    }

    /// <summary>Characterisation: records what the code sends today, not confirmed by a source.</summary>
    public class Characterisation
    {
        [Theory]
        [InlineData(300, "681701010100FF")]
        [InlineData(-5, "68170101010000")]
        public void Gen2_LevelIsClampedToAByte(int level, string expected) =>
            Assert.Equal(expected, Hex(NoiseControlCodec.Encode(T1("67170101010014"), G2, new(Ambient, AmbientLevel: level))));

        [Theory] // spec §5.3 allows 0 to 20 on generation 1; the code never sends 0 in ambient mode
        [InlineData(0, "6802110200010001")]
        [InlineData(99, "6802110200010014")]
        [InlineData(null, "680211020001000A")] // nothing asked and nothing kept: level 10
        public void Gen1_LevelIsClampedToOneToTwenty(int? level, string expected) =>
            Assert.Equal(expected, Hex(NoiseControlCodec.Encode(T1("6702110202010000"), G1, new(Ambient, AmbientLevel: level))));

        [Fact] // leaving ambient on layout 14 has no strength to go back to
        public void Gen2_Layout14_FallsBackToMaximumStrength() =>
            Assert.Equal("68140101020014", Hex(NoiseControlCodec.Encode(T1("67140101000014"), G2, new(NoiseCancelling))));

        [Theory]
        [InlineData("6702110202", "6802110202010000", 5)] // missing voice and level read as "normal" and 0...
        [InlineData("67021102020100", "6802110202010000", 5)]
        public void Gen1_ShortReportsAreFilledUp(string last, string complete, int shortest)
        {
            var state = NoiseControlCodec.Decode(T1(last), G1)!;
            Assert.Equal((NoiseCancelling, false, 0), (state.Mode, state.VoiceFocus, state.AmbientLevel));
            // ...and the set is padded to its full eight bytes.
            var set = NoiseControlCodec.Encode(T1(last), G1, new(NoiseCancelling));
            Assert.Equal(8, set.Length);
            Assert.StartsWith(complete[..(shortest * 2)], Hex(set));
            Assert.All(Truncations(T1(last[..(shortest * 2)])), m => Assert.Null(NoiseControlCodec.Decode(m, G1)));
        }
    }
}
