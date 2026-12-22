using System.Text;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Messages;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>The message pattern [group + operation, sub-function, fields] and the helpers that read fields (spec §4.3 and §4.9).</summary>
public class MessageTests
{
    private static readonly SettingAddress Address = new(ControlTable.Table1, 0xF0, 0x02);

    [Theory] // spec §4.3, operation numbering
    [InlineData(Operation.CapabilityQuery, "F002")]
    [InlineData(Operation.CapabilityReply, "F102")]
    [InlineData(Operation.StatusQuery, "F202")]
    [InlineData(Operation.StatusReply, "F302")]
    [InlineData(Operation.StatusSet, "F402")]
    [InlineData(Operation.StatusNotify, "F502")]
    [InlineData(Operation.ParameterQuery, "F602")]
    [InlineData(Operation.ParameterReply, "F702")]
    [InlineData(Operation.ParameterSet, "F802")]
    [InlineData(Operation.ParameterNotify, "F902")]
    [InlineData(Operation.ExtendedQuery, "FA02")]
    [InlineData(Operation.ExtendedReply, "FB02")]
    [InlineData(Operation.ExtendedSet, "FC02")]
    [InlineData(Operation.ExtendedNotify, "FD02")]
    public void Build_AddsTheOperationToTheGroup(Operation operation, string expected)
    {
        Assert.Equal(expected, Hex(Address.Build(operation)));
        Assert.Equal(expected + "01FF", Hex(Address.Build(operation, 0x01, 0xFF)));
    }

    [Theory]
    [InlineData("F302 01", "F402 01")] // status reply and notification
    [InlineData("F502 01", "F402 01")]
    [InlineData("F702 01AABB", "F802 01AABB")] // parameter
    [InlineData("F902 01AABB", "F802 01AABB")]
    [InlineData("FB02 0102", "FC02 0102")] // extended parameter
    [InlineData("FD02 0102", "FC02 0102")]
    public void ToSet_ChangesOnlyTheId(string received, string expected)
    {
        var message = T1(received);
        Assert.Equal(Hex(Bytes(expected)), Hex(Address.ToSet(message)));
        Assert.Equal(Hex(Bytes(received)), Hex(message.Payload)); // the kept message isn't edited
    }

    [Fact]
    public void Matches_NeedsTheSameTableGroupAndSubFunction()
    {
        Assert.True(Address.IsParameter(T1("F702")));
        Assert.True(Address.IsParameter(T1("F90200")));
        Assert.True(Address.IsStatus(T1("F302")) && Address.IsStatus(T1("F502")));
        Assert.True(Address.IsExtended(T1("FB02")) && Address.IsExtended(T1("FD02")));
        Assert.True(Address.IsCapability(T1("F102")));
        Assert.All(["F502", "F902", "FD02"], hex => Assert.True(Address.IsNotification(T1(hex))));
        Assert.All(["F102", "F302", "F702", "FB02"], hex => Assert.False(Address.IsNotification(T1(hex))));

        Assert.False(Address.IsParameter(T2("F702")));
        Assert.False(Address.IsParameter(T1("F703")));
        Assert.False(Address.IsParameter(T1("E702")));
        Assert.False(Address.IsParameter(T1("F802"))); // a set is ours, not the device's
        Assert.False(Address.IsParameter(T1("F7")));
        Assert.False(Address.IsParameter(T1("")));
    }

    [Theory] // spec §4.2: 1C and 1E are the unacknowledged forms of 0C and 0E
    [InlineData(0x0C, ControlTable.Table1)]
    [InlineData(0x1C, ControlTable.Table1)]
    [InlineData(0x0E, ControlTable.Table2)]
    [InlineData(0x1E, ControlTable.Table2)]
    public void FromFrame_TakesTheTableFromTheFrameType(byte type, ControlTable table) =>
        Assert.Equal(table, ProtocolMessage.FromFrame(new Frame(type, 0, [0x01]))!.Table);

    [Fact]
    public void FromFrame_IgnoresEveryOtherType()
    {
        foreach (int type in Enumerable.Range(0, 256).Except([0x0C, 0x1C, 0x0E, 0x1E]))
            Assert.Null(ProtocolMessage.FromFrame(new Frame((byte)type, 0, [0x01])));
    }

    [Fact]
    public void Fields_AreSafeToReadOnAnEmptyMessage()
    {
        var empty = T1("");
        Assert.Equal(0, empty.Id);
        Assert.Null(empty.SubFunction);
        Assert.Null(empty.ByteAt(0));
        Assert.Null(empty.ByteAt(-1));
        Assert.True(empty.HasBytes(0));
        Assert.False(empty.HasBytes(1));
    }

    [Theory] // spec §4.9: generation 2 uses 00 = on, generation 1 uses 01 = on
    [InlineData(OnOffCoding.ZeroIsOn, 0x00, 0x01)]
    [InlineData(OnOffCoding.OneIsOn, 0x01, 0x00)]
    public void OnOff_UsesTheCodingBothWays(OnOffCoding coding, byte on, byte off)
    {
        Assert.Equal(on, OnOff.Encode(true, coding));
        Assert.Equal(off, OnOff.Encode(false, coding));
        Assert.True(OnOff.Decode(on, coding));
        Assert.False(OnOff.Decode(off, coding));
        Assert.All(Enumerable.Range(2, 254), v => Assert.Null(OnOff.Decode((byte)v, coding)));
    }

    // ------------------------------------------------------------------ PayloadReader

    [Theory]
    [InlineData("0548656C6C6F", 0, "Hello", 6)]
    [InlineData("AA0548656C6C6FBB", 1, "Hello", 7)]
    [InlineData("00", 0, "", 1)]
    [InlineData("0441420000", 0, "AB", 5)] // padding is dropped but still counts
    [InlineData("0341C3A9", 0, "Aé", 4)]   // UTF-8
    public void PrefixedString_ReadsTheTextAndWhereItEnds(string hex, int offset, string text, int next)
    {
        Assert.True(PayloadReader.TryReadPrefixedString(Bytes(hex), offset, out var read, out int end));
        Assert.Equal(text, read);
        Assert.Equal(next, end);
        Assert.Equal(text, PayloadReader.ReadPrefixedString(Bytes(hex), offset));
    }

    [Fact]
    public void PrefixedString_CutShortIsRefusedAtEveryLength()
    {
        var full = Bytes("0548656C6C6F");
        for (int length = 0; length < full.Length; length++)
        {
            Assert.False(PayloadReader.TryReadPrefixedString(full[..length], 0, out var text, out int next));
            Assert.Equal("", text);
            Assert.Equal(0, next);
            Assert.Null(PayloadReader.ReadPrefixedString(full[..length], 0));
        }
    }

    [Fact]
    public void Address_IsSeventeenCharacters() // spec §4.9, "17 characters in colon-separated hexadecimal form"
    {
        const string hex = "41343A43333A46303A38353A31443A3031";
        Assert.Equal(hex, Hex(PayloadReader.EncodeAddress("A4:C3:F0:85:1D:01")));
        Assert.Equal(hex, Hex(PayloadReader.EncodeAddress("a4:c3:f0:85:1d:01")));
        Assert.True(PayloadReader.TryReadAddress(Bytes(hex), 0, out var address));
        Assert.Equal("A4:C3:F0:85:1D:01", address);
        Assert.False(PayloadReader.TryReadAddress(Bytes(hex), 1, out _));
        Assert.Throws<ArgumentException>(() => PayloadReader.EncodeAddress("A4:C3:F0:85:1D"));
    }

    [Fact]
    public void Numbers_AreBigEndianAndSigned()
    {
        var bytes = Bytes("01 90 80 FF");
        Assert.Equal(400, PayloadReader.ReadUInt16BigEndian(bytes, 0));
        Assert.Equal(0x80FF, PayloadReader.ReadUInt16BigEndian(bytes, 2));
        Assert.Null(PayloadReader.ReadUInt16BigEndian(bytes, 3));
        Assert.Equal((sbyte)1, PayloadReader.ReadSByte(bytes, 0));
        Assert.Equal((sbyte)-128, PayloadReader.ReadSByte(bytes, 2));
        Assert.Equal((sbyte)-1, PayloadReader.ReadSByte(bytes, 3));
        Assert.Null(PayloadReader.ReadSByte(bytes, 4));
    }

    [Fact]
    public void Text_KeepsNonAsciiNames()
    {
        var name = Encoding.UTF8.GetBytes("Büro");
        Assert.Equal("Büro", PayloadReader.ReadPrefixedString([(byte)name.Length, .. name], 0));
    }
}
