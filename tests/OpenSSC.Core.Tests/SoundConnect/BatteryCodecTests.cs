using OpenSSC.Core.Codecs;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>Battery messages, A1 to A3 (spec §4.9 "Battery" and §5.2 "Charging state").</summary>
public class BatteryCodecTests
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1, G2 = ProtocolGeneration.Gen2;

    [Theory]
    [InlineData(G2, BatteryKind.Single, false, "2200")]
    [InlineData(G2, BatteryKind.LeftRight, false, "2201")]
    [InlineData(G2, BatteryKind.Case, false, "2202")]
    [InlineData(G2, BatteryKind.Single, true, "2208")]
    [InlineData(G2, BatteryKind.LeftRight, true, "2209")]
    [InlineData(G2, BatteryKind.Case, true, "220A")]
    [InlineData(G1, BatteryKind.Single, false, "1000")]
    [InlineData(G1, BatteryKind.LeftRight, false, "1001")]
    [InlineData(G1, BatteryKind.Case, false, "1002")]
    [InlineData(G1, BatteryKind.Case, true, "1002")] // generation 1 has no threshold variant
    public void Query(ProtocolGeneration generation, BatteryKind kind, bool withThreshold, string expected) =>
        Assert.Equal(expected, Hex(BatteryCodec.Query(generation, kind, withThreshold)));

    [Theory]
    [InlineData(G2, "2300 50 00", BatteryKind.Single, "80 NotCharging", null, null)]
    [InlineData(G2, "2500 50 01", BatteryKind.Single, "80 Charging", null, null)]
    [InlineData(G2, "2301 46 00 41 01", BatteryKind.LeftRight, "70 NotCharging", "65 Charging", null)]
    [InlineData(G2, "2302 28 02", BatteryKind.Case, "40 Unknown", null, null)]
    [InlineData(G2, "2308 64 03 14", BatteryKind.Single, "100 Full", null, 20)]
    [InlineData(G2, "2309 46 00 41 01 14 15", BatteryKind.LeftRight, "70 NotCharging", "65 Charging", 20)]
    [InlineData(G2, "250A 28 00 0A", BatteryKind.Case, "40 NotCharging", null, 10)]
    [InlineData(G1, "1100 46 01", BatteryKind.Single, "70 Charging", null, null)]
    [InlineData(G1, "1300 46 00", BatteryKind.Single, "70 NotCharging", null, null)]
    [InlineData(G1, "1102 28 00", BatteryKind.Case, "40 NotCharging", null, null)]
    public void Decode(ProtocolGeneration generation, string hex, BatteryKind kind, string primary, string? right, int? threshold)
    {
        var reading = BatteryCodec.Decode(T1(hex), generation)!;
        Assert.Equal(kind, reading.Kind);
        Assert.Equal(primary, Text(reading.Primary));
        Assert.Equal(right, Text(reading.Right));
        Assert.Equal(threshold, reading.LowThreshold);
    }

    private static string? Text(BatteryLevel? level) => level is { } l ? $"{l.Percent} {l.State}" : null;

    [Theory] // the other generation's IDs, the other table, other sub-functions and our own messages
    [InlineData(G1, 1, "2300 5000")]
    [InlineData(G2, 1, "1100 5000")]
    [InlineData(G2, 2, "2300 5000")]
    [InlineData(G2, 1, "2303 5000")]
    [InlineData(G2, 1, "2200 5000")]
    [InlineData(G2, 1, "2700 5000")]
    public void Decode_IgnoresOtherMessages(ProtocolGeneration generation, int table, string hex) =>
        Assert.Null(BatteryCodec.Decode(table == 1 ? T1(hex) : T2(hex), generation));

    [Theory]
    [InlineData("2300 5000")]
    [InlineData("2302 5000")]
    [InlineData("2301 46004101")]
    public void Decode_CutShortIsRefusedAtEveryLength(string hex) =>
        Assert.All(Truncations(T1(hex)), m => Assert.Null(BatteryCodec.Decode(m, G2)));

    /// <summary>Characterisation: records what the code does today, not confirmed by a source.</summary>
    public class Characterisation
    {
        [Theory]
        [InlineData("2300 FF 00", 100, ChargingState.NotCharging)] // above 100 %
        [InlineData("2300 65 00", 100, ChargingState.NotCharging)]
        [InlineData("2300 50 04", 80, ChargingState.Full)]         // no such state
        [InlineData("2300 50 FF", 80, ChargingState.Full)]
        public void OutOfRangeValuesAreClamped(string hex, int percent, ChargingState state) =>
            Assert.Equal(new BatteryLevel(percent, state), BatteryCodec.Decode(T1(hex), G2)!.Primary);

        [Fact]
        public void MissingThresholdIsLeftOut()
        {
            Assert.Null(BatteryCodec.Decode(T1("2308 5000"), G2)!.LowThreshold);
            Assert.Null(BatteryCodec.Decode(T1("2309 46004101"), G2)!.LowThreshold);
        }

        /// <summary>Spec §4.9: "The field order for 0x01 is not confirmed". The code reads it as generation 2 does.</summary>
        [Fact]
        public void Generation1_LeftAndRightUseTheGeneration2Order()
        {
            var reading = BatteryCodec.Decode(T1("1101 46 00 41 01"), G1)!;
            Assert.Equal(new BatteryLevel(70, ChargingState.NotCharging), reading.Primary);
            Assert.Equal(new BatteryLevel(65, ChargingState.Charging), reading.Right);
        }
    }
}
