using OpenSSC.Core.Framing;

namespace OpenSSC.Core.Tests;

public class FramingTests
{
    [Fact]
    public void Encode_ProducesMarkersLengthAndChecksum()
    {
        var bytes = FrameEncoder.Encode(0x0C, 0x00, [0x00, 0x00]);

        // 3E | 0C 00 00000002 0000 | checksum 0x0E | 3C
        Assert.Equal(Convert.FromHexString("3E0C00000000020000" + "0E" + "3C"), bytes);
    }

    [Theory]
    [InlineData(0x3C, "3D2C")]
    [InlineData(0x3D, "3D2D")]
    [InlineData(0x3E, "3D2E")]
    public void Encode_EscapesMarkerBytes(byte value, string escaped)
    {
        var hex = Convert.ToHexString(FrameEncoder.Encode(0x0C, 0x01, [value]));

        Assert.Contains(escaped, hex[2..^2]);
        Assert.DoesNotContain("3C", hex[2..^2].Replace(escaped, ""));
    }

    [Fact]
    public void Decoder_RoundTripsFramesSplitAcrossChunks()
    {
        byte[] payload = [0x67, 0x17, 0x3C, 0x3D, 0x3E, 0xFF];
        var wire = FrameEncoder.Encode(0x0E, 0x01, payload).Concat(FrameEncoder.EncodeAck(0x00)).ToArray();
        var decoder = new FrameDecoder();
        var frames = new List<Frame>();

        foreach (var b in wire) frames.AddRange(decoder.Feed([b]));

        Assert.Equal(2, frames.Count);
        Assert.Equal(0x0E, frames[0].Type);
        Assert.Equal(1, frames[0].Sequence);
        Assert.Equal(payload, frames[0].Payload);
        Assert.Equal(FrameType.Ack, frames[1].Type);
    }

    [Fact]
    public void Decoder_DropsFramesWithBadChecksum()
    {
        var wire = FrameEncoder.Encode(0x0C, 0x00, [0x01, 0x02]);
        wire[^2] ^= 0xFF;
        var decoder = new FrameDecoder();

        Assert.Empty(decoder.Feed(wire));
        Assert.Equal(1, decoder.MalformedFrames);
    }

    [Theory]
    [InlineData(0x0C, true)]
    [InlineData(0x0E, true)]
    [InlineData(0x01, false)]
    [InlineData(0x1C, false)]
    public void NeedsAck_FollowsFrameTypeTable(byte type, bool expected) =>
        Assert.Equal(expected, FrameType.NeedsAck(type));

    [Fact]
    public void PayloadTable_MapsUnacknowledgedVariants()
    {
        Assert.Equal(FrameType.ControlTable1, FrameType.PayloadTable(0x1C));
        Assert.Equal(FrameType.ControlTable2, FrameType.PayloadTable(0x1E));
        Assert.Equal(FrameType.ControlTable1, FrameType.PayloadTable(0x0C));
    }
}
