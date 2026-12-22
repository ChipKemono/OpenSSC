using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Protocol information (S1) and capability lists (S2, S3).</summary>
public class CapabilityTests
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1, G2 = ProtocolGeneration.Gen2;

    [Theory] // spec §4.9: revision at 2 to 5, table availability at 6 and 7 with 00 = available; generation 1 sends four bytes
    [InlineData("0100 00002100 0000", G2, 0x2100u, true, true)]
    [InlineData("0100 01020304 0000", G2, 0x01020304u, true, true)]
    [InlineData("0100 FFFFFFFF 0000", G2, 0xFFFFFFFFu, true, true)]
    [InlineData("0100 00002100 0001", G2, 0x2100u, true, false)]
    [InlineData("0100 00002100 0100", G2, 0x2100u, false, true)]
    [InlineData("0100 00002100 0000 AABB", G2, 0x2100u, true, true)]
    [InlineData("0100 0200", G1, null, true, false)]
    public void ProtocolInfo_ReadsRevisionAndTables(string hex, ProtocolGeneration generation, uint? revision, bool table1, bool table2)
    {
        var info = ProtocolInfo.Decode(Bytes(hex));
        Assert.Equal(generation, info.Generation);
        Assert.Equal(revision, info.Revision);
        Assert.Equal(table1, info.Table1Available);
        Assert.Equal(table2, info.Table2Available);
    }

    [Fact]
    public void ProtocolInfo_AnythingShorterThanEightBytesIsGeneration1()
    {
        var full = Bytes("0100 00002100 0000");
        for (int length = 0; length < full.Length; length++)
        {
            var info = ProtocolInfo.Decode(full[..length]);
            Assert.Equal(G1, info.Generation);
            Assert.False(info.Table2Available);
        }
    }

    [Theory] // PROTOCOLS.md S2: "(ID, detail) pairs or single IDs; the length decides, otherwise the generation"
    [InlineData("0700 03 5401 5500 8302", G2, "54:01 55:00 83:02")]
    [InlineData("0700 03 5401 5500 8302", G1, "54:01 55:00 83:02")]
    [InlineData("0700 04 11135162", G1, "11 13 51 62")]
    [InlineData("0700 04 11135162", G2, "11 13 51 62")]
    [InlineData("0700 03 5401 5500", G2, "54:01 55:00")]    // one pair short
    [InlineData("0700 03 5401 5500 83", G2, "54:01 55:00")] // half a pair is dropped
    [InlineData("0700 03 1113", G1, "11 13")]
    [InlineData("0700 02 1113 5162 61", G1, "11 13")]       // more than declared
    [InlineData("0700 02 1113 5162 61", G2, "11:13 51:62")]
    [InlineData("0700 00", G2, "")]
    [InlineData("0700 FF", G1, "")]
    [InlineData("0700", G2, "")]
    [InlineData("", G2, "")]
    public void CapabilityList_TakesTheEntryWidthFromTheLength(string hex, ProtocolGeneration generation, string expected) =>
        Assert.Equal(expected, string.Join(' ', CapabilityParser.Parse(T1(hex), generation)
            .Select(c => c.Detail is { } detail ? $"{c.Id:X2}:{detail:X2}" : $"{c.Id:X2}")));

    [Fact]
    public void CapabilityList_KeepsTheTableItCameFrom()
    {
        var set = new CapabilitySet([.. CapabilityParser.Parse(T1("0700 01 3000"), G2), .. CapabilityParser.Parse(T2("0700 01 3200"), G2)], isKnown: true);

        Assert.True(set.Has(ControlTable.Table1, 0x30));
        Assert.False(set.Has(ControlTable.Table2, 0x30));
        Assert.True(set.HasAny(ControlTable.Table2, 0x30, 0x32));
        Assert.False(set.HasAny(ControlTable.Table1, 0x32, 0x33));
        Assert.False(CapabilitySet.Unknown.IsKnown);
        Assert.False(CapabilitySet.Unknown.Has(ControlTable.Table1, 0x00));
    }
}
