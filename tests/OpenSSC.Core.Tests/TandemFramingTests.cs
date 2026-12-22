using OpenSSC.Core.Framing;

namespace OpenSSC.Core.Tests;

public class TandemFramingTests
{
    /// <summary>A body as an HT-MT300 sends it: the length field counts one byte more than follows.</summary>
    private static byte[] Body(byte type, int declared, byte[] payload)
    {
        byte[] body = [type, 0, 0, 0, 0, (byte)declared, .. payload, 0];
        body[^1] = FrameEncoder.Checksum(body.AsSpan(0, body.Length - 1));
        return body;
    }

    private static readonly byte[] Introduction = [0x00, 0x50, 0x00, 0x40, 0x01, 0x17, 0x01, 0x00, 0x00, 0x01, 0x00];

    [Fact]
    public void Tandem_LengthOneTooLong_IsAcceptedWhenTheChecksumHolds() =>
        Assert.Equal(Introduction, FrameDecoder.TryDecodeBody(Body(FrameType.Generic, Introduction.Length + 1, Introduction))!.Value.Payload);

    [Fact]
    public void Tandem_DamagedOrShorterFrames_AreStillRejected()
    {
        Assert.Null(FrameDecoder.TryDecodeBody(Body(FrameType.Generic, Introduction.Length + 2, Introduction)));
        var damaged = Body(FrameType.Generic, Introduction.Length + 1, Introduction);
        damaged[^1]++;
        Assert.Null(FrameDecoder.TryDecodeBody(damaged));
        Assert.Null(FrameDecoder.TryDecodeBody(Body(FrameType.ControlTable1, Introduction.Length + 1, Introduction)));
    }
}
