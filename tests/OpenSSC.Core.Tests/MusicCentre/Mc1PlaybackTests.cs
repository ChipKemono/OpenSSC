using OpenSSC.Core.MusicCentre;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Volumes, sources, power and battery over MC1: M6 to M9, M13 and M14 of docs/audit/PROTOCOLS.md,
/// from the table "MC1, Functions" in docs/MUSIC-CENTRE-PROTOCOL.md.
/// </summary>
public class Mc1PlaybackTests
{
    /// <summary>D0 gives the range as two signed bytes; D6 asks, D7 replies, D8 sets, D9 tells of a change.</summary>
    [Theory]
    [InlineData("D0", "D1 D0 00 32", "Volume", 0, 50, "D6D0", "D7 D0 0C", 12, 20, "D8D014", "D9 D0 05", 5)]
    [InlineData("D1", "D1 D1 F6 0A", "Subwoofer", -10, 10, "D6D1", "D7 D1 FE", -2, -4, "D8D1FC", "D9 D1 0A", 10)]
    [InlineData("D2", "D1 D2 00 64", "Rear speakers", 0, 100, "D6D2", "D7 D2 64", 100, 999, "D8D264", "D9 D2 00", 0)]
    public async Task ALevel_IsAskedSetAndFollowed(string function, string description, string title, double minimum, double maximum,
        string query, string reply, double value, double write, string set, string changed, double changedTo)
    {
        await using var rig = await Rig.Mc1(function).On("D0" + function, description).On(query, reply).ReadyAsync();
        var control = rig.Control(title);
        Assert.Equal((ControlKind.Number, ControlArea.Volume, minimum, maximum), (control.Kind, control.Area, control.Minimum, control.Maximum));

        await rig.RefreshAsync();
        Assert.Equal([query], rig.TakeSent());
        Assert.Equal(value, rig.State(title).Value);

        Assert.True(await rig.WriteAsync(title, write));
        Assert.Equal([set, query], rig.TakeSent());
        await rig.ReceiveAsync(changed);
        Assert.Equal(changedTo, rig.State(title).Value);
    }

    /// <summary>D8 fn 00 is up and D8 fn 01 down, the other way round from Tandem.</summary>
    [Theory]
    [InlineData("D3", "Volume", "D8D300", "D8D301")]
    [InlineData("D4", "Subwoofer", "D8D400", "D8D401")]
    [InlineData("D5", "Rear speakers", "D8D500", "D8D501")]
    public async Task ALevelInSteps_GoesUpAndDown(string function, string title, string up, string down)
    {
        await using var rig = await Rig.Mc1(function).ReadyAsync();
        Assert.Equal(ControlKind.Stepper, rig.Control(title).Kind);
        Assert.Equal((true, null), (rig.State(title).IsEnabled, rig.State(title).Value));
        await rig.RefreshAsync();
        Assert.True(await rig.WriteAsync(title, 1));
        Assert.True(await rig.WriteAsync(title, -1));
        Assert.Equal([up, down], rig.TakeSent());
    }

    [Theory]
    [InlineData("D6", "D6D6", "D7 D6 01", "D8D601 D6D6", "D8D600 D6D6")]
    [InlineData("D7", "D6D7", "D7 D7 01", "", "D8D7 D6D7")] // only switches over, so it isn't sent when it is muted already
    public async Task Mute_IsAskedAndSet(string function, string query, string reply, string on, string off)
    {
        await using var rig = await Rig.Mc1(function).On(query, reply).ReadyAsync();
        Assert.Equal(ControlKind.Toggle, rig.Control("Mute").Kind);
        await rig.RefreshAsync();
        Assert.Equal(1, rig.State("Mute").Value);
        rig.TakeSent();
        Assert.True(await rig.WriteAsync("Mute", 1));
        Assert.Equal(on, string.Join(" ", rig.TakeSent()));
        Assert.True(await rig.WriteAsync("Mute", 0));
        Assert.Equal(off, string.Join(" ", rig.TakeSent()));
    }

    [Theory]
    [InlineData("D1 D0 32 32")]
    [InlineData("D1 D0 0A F6")]
    [InlineData("D1 D0 00")]
    public async Task ALevelWithoutARange_IsLeftOut(string description)
    {
        await using var rig = await Rig.Mc1("D0 D6").On("D0D0", description).ReadyAsync();
        Assert.Equal(["Volume / Mute"], rig.Listing);
    }

    // ------------------------------------------------------------------ sources

    [Fact]
    public async Task Sources_AreAskedPickedAndFollowed()
    {
        await using var rig = await Rig.Mc1("20").On("2020", "21 20 03 17 A0 A3").ReadyAsync();
        Assert.Equal([(0x17, "Bluetooth"), (0xA0, "HDMI 1"), (0xA3, "HDMI 4")], rig.Control("Input source").Options.Select(o => (o.Id, o.Label)));

        await rig.RefreshAsync();
        Assert.Equal(["2620"], rig.TakeSent());
        Assert.Equal(0x17, rig.State("Input source").Value);

        rig.On("2820A0", "29 20 A0");
        Assert.True(await rig.WriteAsync("Input source", 0xA0));
        Assert.Equal(["2820A0"], rig.TakeSent());
        Assert.Equal(0xA0, rig.State("Input source").Value);

        await rig.ReceiveAsync("29 20 A3");
        Assert.Equal(0xA3, rig.State("Input source").Value);
    }

    [Fact]
    public async Task ASourceTheDeviceDoesNotSwitchTo_IsReportedAfterFiveSeconds()
    {
        await using var rig = await Rig.Mc1("20").ReadyAsync();
        var write = rig.WriteAsync("Input source", 0xA0);
        await rig.LapseAsync("2820A0", 5);
        Assert.False(await write);
    }

    [Theory]
    [InlineData("21 20 00", "")]
    [InlineData("21 20 03 17 17 A0", "Bluetooth,HDMI 1")]
    [InlineData("21 20 09 17 A0", "Bluetooth,HDMI 1")] // counts more than it holds
    public async Task AListOfSources_IsReadAsFarAsItGoes(string reply, string expected)
    {
        await using var rig = await Rig.Mc1("20").On("2020", reply).ReadyAsync();
        Assert.Equal(expected, string.Join(",", rig.Session.Controls.SelectMany(c => c.Options).Select(o => o.Label)));
        Assert.Equal(expected.Length > 0, rig.Session.Controls.Count == 1);
    }

    // ------------------------------------------------------------------ power and battery

    [Fact]
    public async Task TurningOffAndRestarting_IsConfirmedAndSentOnce()
    {
        await using var rig = await Rig.Mc1("C0 C1").ReadyAsync();
        Assert.Equal(["Power / Restart", "Power / Turn off"], rig.Listing);
        Assert.All(rig.Session.Controls, c => Assert.Equal((ControlKind.Action, ControlArea.Power, true), (c.Kind, c.Area, c.NeedsConfirmation)));
        await rig.RefreshAsync();
        Assert.True(await rig.WriteAsync("Turn off", 0));
        Assert.True(await rig.WriteAsync("Restart", 0));
        Assert.Equal(["C8C0", "C8C1"], rig.TakeSent());
    }

    [Theory]
    [InlineData("C2", "C2C2")]
    [InlineData("D3", "")]
    public async Task TheBattery_IsAskedForIfThereIsOne(string functions, string asked)
    {
        await using var rig = await Rig.Mc1(functions).ReadyAsync();
        await rig.RefreshAsync();
        Assert.Equal(asked, string.Join(" ", rig.TakeSent()));
        Assert.Equal(asked.Length > 0 ? new MusicCentreBattery(80, false) : null, rig.Session.Battery);
    }

    [Theory]
    [InlineData("C3 C2 50 00 00", 80, false)]
    [InlineData("C5 C2 64 01 01", 100, true)]
    [InlineData("C5 C2 00 00", 0, false)]
    public async Task ABatteryLevel_IsRead(string message, int percent, bool charging)
    {
        await using var rig = await Rig.Mc1("C2").ReadyAsync();
        await rig.ReceiveAsync(message);
        Assert.Equal(new MusicCentreBattery(percent, charging), rig.Session.Battery);
    }

    [Theory]
    [InlineData("C3 C2 65 00 00")]
    [InlineData("C3 C1 50 00 00")] // another function
    [InlineData("C3 C2 50")]
    public async Task AnImpossibleBatteryLevel_IsIgnored(string message)
    {
        await using var rig = await Rig.Mc1("C2").ReadyAsync();
        await rig.ReceiveAsync(message);
        Assert.Null(rig.Session.Battery);
    }
}
