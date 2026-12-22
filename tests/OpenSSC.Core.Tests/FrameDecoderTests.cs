using OpenSSC.Core.Framing;

namespace OpenSSC.Core.Tests;

/// <summary>What the decoder does with the bytes a radio link can really deliver (spec §4.1).</summary>
public class FrameDecoderTests
{
    private const byte T1 = FrameType.ControlTable1;

    private static byte[] Hex(string text) => Convert.FromHexString(text.Replace(" ", ""));

    private static string Show(IEnumerable<Frame> frames) =>
        string.Join(" ", frames.Select(f => $"{f.Type:X2}/{f.Sequence}/{Convert.ToHexString(f.Payload)}"));

    [Theory]
    [InlineData(T1, 0, "", "3E 0C 00 00000000 0C 3C")]
    [InlineData(T1, 1, "0000", "3E 0C 01 00000002 0000 0F 3C")]
    [InlineData(FrameType.ControlTable2, 0, "0600", "3E 0E 00 00000002 0600 16 3C")]
    [InlineData(T1, 0, "3C3D3E", "3E 0C 00 00000003 3D2C 3D2D 3D2E C6 3C")]  // markers inside the payload
    [InlineData(T1, 0, "2D", "3E 0C 00 00000001 2D 3A 3C")]                  // looks like an escaped byte, isn't one
    [InlineData(T1, 0, "2F", "3E 0C 00 00000001 2F 3D2C 3C")]                // the checksum itself needs escaping
    public void Encode_ProducesTheseBytes(byte type, byte sequence, string payload, string expected)
    {
        Assert.Equal(expected.Replace(" ", ""), Convert.ToHexString(FrameEncoder.Encode(type, sequence, Hex(payload))));
        var decoded = Assert.Single(new FrameDecoder().Feed(Hex(expected)));
        Assert.Equal((type, sequence, payload), (decoded.Type, decoded.Sequence, Convert.ToHexString(decoded.Payload)));
    }

    [Theory]
    [InlineData(0, "3E 01 00 00000000 01 3C")]
    [InlineData(1, "3E 01 01 00000000 02 3C")]
    public void EncodeAck_ProducesTheseBytes(byte sequence, string expected) =>
        Assert.Equal(expected.Replace(" ", ""), Convert.ToHexString(FrameEncoder.EncodeAck(sequence)));

    [Theory]
    [InlineData("3E 0C 01 00000002 0000 0F 3C  3E 0C 00 00000002 0600 14 3C", "0C/1/0000 0C/0/0600")] // two in one read
    [InlineData("FF 3C 00 3E 0C 01 00000002 0000 0F 3C 12 34", "0C/1/0000")]                           // noise around it
    [InlineData("3E 0C 01 0000 3E 0C 01 00000002 0000 0F 3C", "0C/1/0000")]                            // the first one was cut off
    [InlineData("3E 3E 3E 0C 01 00000002 0000 0F 3C", "0C/1/0000")]                                    // repeated start marker
    [InlineData("3E 0C 01 00000002 0000 0F 3C 3C 3C", "0C/1/0000")]                                    // repeated end marker
    [InlineData("3E 3C", "")]                                                                          // nothing between the markers
    [InlineData("3E 0C 01 00000003 0000 10 3C", "")]                                                   // length too long
    [InlineData("3E 0C 01 00000001 0000 0E 3C", "")]                                                   // length too short
    [InlineData("3E 0C 01 FFFFFFFF 0000 09 3C", "")]                                                   // absurd length
    [InlineData("3E 0C 01 00000002 0000 10 3C", "")]                                                   // wrong checksum
    [InlineData("3E 0C 01 00000002 00 3D 3C", "")]                                                     // ends in the middle of an escape
    public void Decoder_FindsTheWholeFramesAndNothingElse(string bytes, string expected) =>
        Assert.Equal(expected, Show(new FrameDecoder().Feed(Hex(bytes))));

    [Fact]
    public void Decoder_AfterADamagedFrame_ReadsTheNextOne()
    {
        var decoder = new FrameDecoder();
        Assert.Empty(decoder.Feed(Hex("3E 0C 01 00000002 0000 FF 3C")));
        Assert.Equal(1, decoder.MalformedFrames);
        Assert.Equal("0C/0/0600", Show(decoder.Feed(Hex("3E 0C 00 00000002 0600 14 3C"))));
    }

    [Fact]
    public void FrameThatNeverEnds_IsDroppedAndTheNextOneRead()
    {
        var decoder = new FrameDecoder();
        Assert.Empty(decoder.Feed([0x3E, .. new byte[FrameDecoder.MaxBodyLength + 10]]));
        Assert.Equal(1, decoder.MalformedFrames);
        Assert.Equal("0C/0/0600", Show(decoder.Feed(Hex("3E 0C 00 00000002 0600 14 3C"))));
    }

    [Fact]
    public void RandomFrames_SurviveRandomSplitting()
    {
        var random = new Random(20261222);
        for (int run = 0; run < 300; run++)
        {
            var frames = Enumerable.Range(0, random.Next(1, 6)).Select(_ =>
            {
                var payload = new byte[random.Next(0, 80)];
                // Mostly markers and escapes, which is where a decoder goes wrong.
                for (int i = 0; i < payload.Length; i++)
                    payload[i] = random.Next(3) == 0 ? (byte)random.Next(256) : (byte)random.Next(0x2B, 0x40);
                return new Frame(T1, (byte)random.Next(2), payload);
            }).ToArray();
            byte[] wire = frames.SelectMany(f => FrameEncoder.Encode(f.Type, f.Sequence, f.Payload)).ToArray();

            var decoder = new FrameDecoder();
            var decoded = new List<Frame>();
            for (int at = 0; at < wire.Length;)
            {
                int n = Math.Min(random.Next(1, 12), wire.Length - at);
                decoded.AddRange(decoder.Feed(wire.AsSpan(at, n)));
                at += n;
            }
            Assert.Equal(Show(frames), Show(decoded));
        }
    }

    [Fact]
    public void OneDamagedByte_NeverChangesWhatAFrameSays()
    {
        byte[] payload = Hex("68170101003D0014");
        byte[] wire = FrameEncoder.Encode(T1, 1, payload);
        for (int at = 0; at < wire.Length; at++)
            for (int value = 0; value < 256; value++)
            {
                if (wire[at] == value) continue;
                var damaged = (byte[])wire.Clone();
                damaged[at] = (byte)value;
                foreach (var frame in new FrameDecoder().Feed(damaged))
                    Assert.Equal($"0C/1/{Convert.ToHexString(payload)}", Show([frame]));
            }
    }

    [Fact]
    public void RandomBytes_NeverThrow()
    {
        var random = new Random(7);
        var decoder = new FrameDecoder();
        var chunk = new byte[64];
        for (int i = 0; i < 20_000; i++)
        {
            random.NextBytes(chunk);
            // Sprinkle in markers so that frames start and end often.
            for (int k = 0; k < 6; k++) chunk[random.Next(chunk.Length)] = (byte)random.Next(0x3C, 0x3F);
            decoder.Feed(chunk);
        }
        Assert.Equal("0C/1/0000", Show(decoder.Feed(Hex("3C 3E 0C 01 00000002 0000 0F 3C"))));
    }
}
