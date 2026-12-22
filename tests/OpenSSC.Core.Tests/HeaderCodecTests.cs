using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests;

/// <summary>
/// The messages behind the page header and the device's questions. Characterisation tests: the bytes
/// are what OpenSSC sent and read before this code moved into codecs.
/// </summary>
public class HeaderCodecTests
{
    private const ProtocolGeneration Gen1 = ProtocolGeneration.Gen1, Gen2 = ProtocolGeneration.Gen2;

    private static ProtocolMessage T1(string hex) => new(ControlTable.Table1, Convert.FromHexString(hex));

    [Fact]
    public void Queries()
    {
        Assert.Equal("1202", Convert.ToHexString(StreamStatusCodec.CodecQuery(Gen2)));
        Assert.Equal("1203", Convert.ToHexString(StreamStatusCodec.UpscalingQuery(Gen2)));
        Assert.Equal("1800", Convert.ToHexString(StreamStatusCodec.CodecQuery(Gen1)));
        Assert.Equal("1400", Convert.ToHexString(StreamStatusCodec.UpscalingQuery(Gen1)));
    }

    [Theory]
    [InlineData(Gen2, "130210", 0x10)]
    [InlineData(Gen2, "150202", 0x02)]
    [InlineData(Gen2, "130310", null)]
    [InlineData(Gen2, "1302", null)]
    [InlineData(Gen2, "190010", null)]
    [InlineData(Gen1, "190010", 0x10)]
    [InlineData(Gen1, "1B0002", 0x02)]
    [InlineData(Gen1, "1900", null)]
    [InlineData(Gen1, "130210", null)]
    public void Codec(ProtocolGeneration generation, string message, int? code)
    {
        Assert.Equal(code, StreamStatusCodec.DecodeCodec(T1(message), generation));
        Assert.Null(StreamStatusCodec.DecodeCodec(new ProtocolMessage(ControlTable.Table2, T1(message).Payload), generation));
    }

    [Theory]
    [InlineData(Gen2, "13030201", 0x02, true)]
    [InlineData(Gen2, "15030202", 0x02, false)]
    [InlineData(Gen2, "130302", 0x02, false)]
    [InlineData(Gen1, "15000101", 0x01, true)]
    [InlineData(Gen1, "17000100", 0x01, false)]
    [InlineData(Gen2, "1303", null, false)]
    [InlineData(Gen2, "13020201", null, false)]
    [InlineData(Gen1, "13030201", null, false)]
    public void Upscaling(ProtocolGeneration generation, string message, int? variant, bool isActive)
    {
        var status = StreamStatusCodec.DecodeUpscaling(T1(message), generation);
        Assert.Equal(variant, status?.Variant);
        Assert.Equal(isActive, status?.IsActive ?? false);
    }

    [Theory]
    [InlineData(Gen2, "99018401", 0x01, 0x84, false, false)]
    [InlineData(Gen2, "99018400", 0x01, 0x84, false, true)]
    [InlineData(Gen2, "990184", 0x01, 0x84, false, false)]
    [InlineData(Gen2, "99020300", 0x02, 0x03, true, false)]
    [InlineData(Gen1, "99020300", 0x02, 0x03, false, true)]
    [InlineData(Gen1, "99000601", 0x00, 0x06, false, false)]
    public void Alerts(ProtocolGeneration generation, string message, byte kind, byte type, bool asksForSide, bool isNotice) =>
        Assert.Equal(new DeviceAlert(kind, type, asksForSide, isNotice), AlertCodec.Decode(T1(message), generation));

    [Fact]
    public void AlertAnswers_RepeatTheKindAndMessage()
    {
        Assert.Equal("98018401", Convert.ToHexString(AlertCodec.Answer(new DeviceAlert(0x01, 0x84, false, false), 0x01)));
        Assert.Equal("98020302", Convert.ToHexString(AlertCodec.Answer(new DeviceAlert(0x02, 0x03, true, false), 0x02)));
        Assert.Null(AlertCodec.Decode(T1("9901"), Gen2));
        Assert.Null(AlertCodec.Decode(T1("97018401"), Gen2));
        Assert.Null(AlertCodec.Decode(new ProtocolMessage(ControlTable.Table2, T1("99018401").Payload), Gen2));
    }
}
