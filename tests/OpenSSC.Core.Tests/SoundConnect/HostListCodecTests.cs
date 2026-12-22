using OpenSSC.Core.Codecs;
using OpenSSC.Core.Values;
using static OpenSSC.Core.Tests.SoundConnect.Wire;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>The device's own pairing list, A23 and A24 (spec §4.9 "Connected-device management" and §5.8).</summary>
public class HostListCodecTests
{
    private const string Phone = "41343A43333A46303A38353A31443A3031"; // A4:C3:F0:85:1D:01
    private const string Tablet = "46303A39393A42363A31323A37413A3345"; // F0:99:B6:12:7A:3E
    private const string WithClass = "3702 02 " + Phone + "01 5A020C 05 506978656C " + Tablet + "00 7A010C 04 69506164 01";
    private const string Plain = "3700 02 " + Phone + "02 05 506978656C " + Tablet + "00 00 02";

    [Theory]
    [InlineData(WithClass, "A4:C3:F0:85:1D:01 1 5A020C Pixel, F0:99:B6:12:7A:3E 0 7A010C iPad", 1)]
    [InlineData(Plain, "A4:C3:F0:85:1D:01 2 000000 Pixel, F0:99:B6:12:7A:3E 0 000000 ", 2)]
    [InlineData("3902 00 00", "", 0)] // a notification, nothing paired
    [InlineData("3902 00", "", 0)]
    public void List(string hex, string hosts, int playing)
    {
        var list = HostListCodec.DecodeList(T2(hex))!;
        Assert.Equal(hosts, string.Join(", ", list.Hosts.Select(h => $"{h.Address} {h.Slot} {h.ClassOfDevice:X6} {h.Name}")));
        Assert.Equal(playing, list.PlaybackSlot);
    }

    [Theory]
    [InlineData(WithClass)]
    [InlineData(Plain)]
    public void List_CutShortIsRefusedAtEveryLength(string hex)
    {
        var cut = Truncations(T2(hex)).ToList();
        Assert.All(cut.SkipLast(1), m => Assert.Null(HostListCodec.DecodeList(m)));
        // Only the last byte, the playing slot, may be missing.
        Assert.Equal((2, 0), (HostListCodec.DecodeList(cut[^1])!.Hosts.Count, HostListCodec.DecodeList(cut[^1])!.PlaybackSlot));
    }

    [Theory]
    [InlineData("3701 00 00")] // source switching has no list
    [InlineData("3802 00 00")]
    [InlineData("3602 00 00")]
    public void List_IgnoresOtherMessages(string hex)
    {
        Assert.Null(HostListCodec.DecodeList(T2(hex)));
        Assert.Null(HostListCodec.DecodeList(T1("3702 00 00")));
    }

    [Theory] // 00 disconnect, 01 connect, 02 unpair
    [InlineData(0x02, HostAction.Disconnect, "3C0200" + Phone)]
    [InlineData(0x02, HostAction.Connect, "3C0201" + Phone)]
    [InlineData(0x02, HostAction.Unpair, "3C0202" + Phone)]
    [InlineData(0x00, HostAction.Connect, "3C0001" + Phone)]
    public void Act(byte listSub, HostAction action, string expected) =>
        Assert.Equal(expected, Hex(HostListCodec.Act(listSub, action, "A4:C3:F0:85:1D:01")));

    [Fact]
    public void PlayHere() => Assert.Equal("3C01" + Phone, Hex(HostListCodec.PlayHere("a4:c3:f0:85:1d:01")));

    [Theory]
    [InlineData("3102 08 02 00", 8, 2)]
    [InlineData("3100 0A 01", 10, 1)]
    public void Capability(string hex, int paired, int connected) =>
        Assert.Equal((paired, connected), HostListCodec.DecodeCapability(T2(hex)));

    [Fact]
    public void Capability_CutShortIsRefusedAtEveryLength()
    {
        Assert.All(Truncations(T2("31020802")), m => Assert.Null(HostListCodec.DecodeCapability(m)));
        Assert.Null(HostListCodec.DecodeCapability(T1("31020802")));
    }

    [Theory]
    [InlineData("3D02 01 10 " + Phone, 0x02, HostAction.Connect, 0x10, "A4:C3:F0:85:1D:01")]
    [InlineData("3D00 02 21 " + Phone, 0x00, HostAction.Unpair, 0x21, "A4:C3:F0:85:1D:01")]
    [InlineData("3D02 00 03", 0x02, HostAction.Disconnect, 0x03, null)] // without the address
    [InlineData("3D01 02 " + Phone, 0x01, null, 0x02, "A4:C3:F0:85:1D:01")] // source switching has no action byte
    [InlineData("3D01 00", 0x01, null, 0x00, null)]
    public void Result(string hex, byte sub, HostAction? action, byte result, string? address) =>
        Assert.Equal(new HostActionResult(sub, action, result, address), HostListCodec.DecodeResult(T2(hex)));

    [Fact]
    public void Result_CutShortIsRefused()
    {
        Assert.All(Truncations(T2("3D020110")), m => Assert.Null(HostListCodec.DecodeResult(m)));
        Assert.All(Truncations(T2("3D0100")), m => Assert.Null(HostListCodec.DecodeResult(m)));
        Assert.Null(HostListCodec.DecodeResult(T1("3D020110")));
    }

    [Theory] // §5.8: the low nibble is the outcome: 0 success, 1 error, 2 in progress, 3 busy
    [InlineData(0x10, true, false)]
    [InlineData(0x11, false, false)]
    [InlineData(0x12, false, true)]
    [InlineData(0x23, false, false)]
    [InlineData(0x00, true, false)]
    public void Outcome(byte result, bool success, bool inProgress) =>
        Assert.Equal((success, inProgress), (ConnectionValues.IsSuccess(result), ConnectionValues.IsInProgress(result)));
}
