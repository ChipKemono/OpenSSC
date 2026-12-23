using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// A whole session of each protocol over a link that hands over a few bytes at a time and has noise
/// between the messages (F4 of docs/audit/PROTOCOLS.md).
/// </summary>
public class MusicCentreLinkTests
{
    /// <summary>No start marker (3E), which would begin a message; the other two markers mean nothing here.</summary>
    private static readonly byte[] Noise = [0x00, 0xFF, 0x3D, 0x3C, 0x01, 0x3D];

    public static MatrixTheoryData<int, bool> Links => new([1, 2, 3, 7], [false, true]);

    [Theory]
    [MemberData(nameof(Links))]
    public async Task ATandemSession_IsTheSameOverAPoorLink(int pieceSize, bool noisy)
    {
        await using var rig = Rig.QuietTandem(
            ["07 00 'HT-MT300'", "06 01 01 3F", "06 03 01", "06 12 00 'Sound field'", "06 12 02 FFFF 00 00 02 00 3C3D 'Auto' 00 3E3F 'Cinema'", "1E 00 01 03"],
            inner => new ReshapingTransport(inner, pieceSize, noisy ? Noise : null));
        rig.On("9101", "92 01 3E").On("9103", "92 03 00").On("3500", "36 1700 00").On("9112FFFF00", "92 12 3C3D 00 00 00 00 00")
            .On("66", "67 00 00 3C 01 00000000000000").On("30000118000000", "31 1800 00");
        rig.Send("00 5010 40 02 1700 1800");
        await rig.InitializeAsync();
        await rig.RefreshAsync();

        Assert.Equal("HT-MT300", rig.Session.Identity.ModelName);
        Assert.Equal((62, 0, 0x3C3D, 60), (rig.State("Volume").Value, rig.State("Mute").Value, rig.State("Sound field").Value, rig.Session.Battery?.Percent));

        rig.On("9112FFFF00", "92 12 3E3F 00 00 00 00 00");
        Assert.True(await rig.WriteAsync("Sound field", 0x3E3F));
        Assert.Equal(0x3E3F, rig.State("Sound field").Value);
        Assert.True(await rig.WriteAsync("Input source", 1));
        Assert.Equal(1, rig.State("Input source").Value);
        rig.Send("94 12 01 FFFF 00");
        await rig.AskedAsync("9112FFFF00", 3);
        await rig.ReceiveAsync("94 01 3D");
        Assert.Equal(61, rig.State("Volume").Value);

        Assert.Equal(
            ["0F01", "01134507", "05000001", "0F02", "0F00", "9101", "9103", "3500", "9112FFFF00", "66",
             "93123E3F0000", "9112FFFF00", "30000118000000", "9112FFFF00"], rig.Sent);
        rig.Send("1F");
        await rig.ClosedAsync();
    }

    [Theory]
    [MemberData(nameof(Links))]
    public async Task AnMc1Session_IsTheSameOverAPoorLink(int pieceSize, bool noisy)
    {
        await using var rig = Rig.Mc1("D0 20 30 C2 C0", inner => new ReshapingTransport(inner, pieceSize, noisy ? Noise : null))
            .WithTree("""{ "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [ { "id": 15420, "type": "ri", "txt": "r:Bass" } ] } }""")
            .On("32363C3C", "33 36 3C3C 01 '<=>' 00 00 00 FFFFFFC3 0000003E 01")
            .On("36363C3C", "37 36 3C3C 0000003D")
            .On("2820A0", "29 20 A0");
        await rig.InitializeAsync();
        await rig.RefreshAsync();

        Assert.Equal(SessionState.Operational, rig.Session.State);
        Assert.Equal((12, 0x17, 61, 80), (rig.State("Volume").Value, rig.State("Input source").Value, rig.State("<=>").Value, rig.Session.Battery?.Percent));

        rig.On("36363C3C", "37 36 3C3C 0000003C");
        Assert.True(await rig.WriteAsync("<=>", 60));
        Assert.Equal(60, rig.State("<=>").Value);
        Assert.True(await rig.WriteAsync("Input source", 0xA0));
        await rig.ReceiveAsync("D9 D0 05");
        Assert.Equal(5, rig.State("Volume").Value);
        Assert.True(await rig.WriteAsync("Turn off", 0));

        Assert.Equal(
            ["0000", "0200", "0400", "0401", "0403", "0600", "0800134507", "080101", "D0D0", "2020", "3030", "32363C3C",
             "D6D0", "2620", "36363C3C", "C2C2", "38363C3C0000003C", "36363C3C", "2820A0", "C8C0"], rig.Sent);
        rig.Device.Close();
        await rig.ClosedAsync();
    }
}
