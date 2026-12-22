using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Whatever a device sends, no decoder may throw. Seeds are fixed, so a failure repeats.</summary>
public class DecoderFuzzTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(20261222)]
    public void RandomPayloads_NeverThrow(int seed)
    {
        var random = new Random(seed);
        byte[] ids = [0x01, 0x05, 0x07, 0x11, 0x13, 0x23, 0x25, 0x31, 0x37, 0x39, 0x3D, 0x51, 0x57, 0x59, 0x5B, 0x5D, 0x67, 0x69, 0xD1, 0xD7];
        byte[] subs = [0x00, 0x01, 0x02, 0x03, 0x08, 0x09, 0x0A, 0x13, 0x14, 0x16, 0x17, 0x18, 0x19, 0x21, 0x22, 0x30, 0x31, 0xD1];
        for (int i = 0; i < 4_000; i++)
        {
            var payload = new byte[random.Next(0, 80)];
            random.NextBytes(payload);
            // Most messages get a real ID and sub-function, or the decoders would turn nearly all of them away at the door.
            if (payload.Length > 0 && random.Next(8) != 0) payload[0] = ids[random.Next(ids.Length)];
            if (payload.Length > 1 && random.Next(8) != 0) payload[1] = subs[random.Next(subs.Length)];
            // Small counts and lengths are the interesting ones.
            for (int at = 2; at < payload.Length; at++)
                if (random.Next(3) == 0) payload[at] = (byte)random.Next(0, 8);

            var before = (byte[])payload.Clone();
            try { DecodeWithEverything(payload); }
            catch (Exception ex) { Assert.Fail($"{Convert.ToHexString(before)}: {ex}"); }
            Assert.Equal(before, payload);
        }
    }

    private static void DecodeWithEverything(byte[] payload)
    {
        ProtocolInfo.Decode(payload);
        for (int offset = 0; offset <= payload.Length; offset++)
        {
            PayloadReader.ReadPrefixedString(payload, offset);
            PayloadReader.TryReadAddress(payload, offset, out _);
            PayloadReader.ReadUInt16BigEndian(payload, offset);
            PayloadReader.ReadSByte(payload, offset);
        }
        foreach (var table in new[] { ControlTable.Table1, ControlTable.Table2 })
        {
            var m = new ProtocolMessage(table, payload);
            foreach (var generation in new[] { ProtocolGeneration.Gen1, ProtocolGeneration.Gen2 })
            {
                CapabilityParser.Parse(m, generation);
                BatteryCodec.Decode(m, generation);
                EqualizerCodec.Decode(m, generation);
                GeneralSettingCodec.DecodeCapability(m, generation == ProtocolGeneration.Gen1);
                if (NoiseControlCodec.Decode(m, generation) is not null)
                    foreach (var mode in Enum.GetValues<NoiseMode>()) // what was accepted can also be written back
                        NoiseControlCodec.Encode(m, generation, new NoiseControlRequest(mode, true, 5, 1, 0, 1));
            }
            EqualizerCodec.DecodeCapability(m);
            CustomEqCodec.DecodeCapability(m);
            CustomEqCodec.DecodeBandLabels(m);
            CustomEqCodec.DecodeBands(m);
            HostListCodec.DecodeList(m);
            HostListCodec.DecodeCapability(m);
            HostListCodec.DecodeResult(m);
        }
    }
}
