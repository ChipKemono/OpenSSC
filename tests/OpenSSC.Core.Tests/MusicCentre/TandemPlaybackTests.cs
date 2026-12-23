using OpenSSC.Core.Framing;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Tandem;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Volumes, mute, sources and battery over Tandem: T5, T6 and T11 to T14 of docs/audit/PROTOCOLS.md.
/// Layouts are from "Description messages", "Values" and "Source and battery" in
/// docs/MUSIC-CENTRE-PROTOCOL.md.
/// </summary>
public class TandemPlaybackTests
{
    // ------------------------------------------------------------------ volumes and mute

    /// <summary>The range is 0 to steps - 1. Set is 02 and the level.</summary>
    [Theory]
    [InlineData("Volume", "06 01 01 33", "9101", "92 01 12", "93010219", "93010232", "93010200", "94 01 1E", 50)]
    [InlineData("Subwoofer", "06 02 01 1A", "9102", "92 02 12", "93020219", "93020219", "93020200", "94 02 1E", 25)]
    [InlineData("Rear speakers", "06 04 01 65", "9104", "92 04 12", "93040219", "93040264", "93040200", "94 04 1E", 100)]
    public async Task ADirectLevel_IsAskedSetAndFollowed(string title, string description, string query, string reply,
        string setTo25, string setTooHigh, string setTooLow, string changed, double maximum)
    {
        await using var rig = await Rig.ReadyTandemAsync(description);
        rig.On(query, reply);
        var control = rig.Control(title);
        Assert.Equal((ControlKind.Number, ControlArea.Volume, 0, maximum), (control.Kind, control.Area, control.Minimum, control.Maximum));

        await rig.RefreshAsync();
        Assert.Equal([query], rig.TakeSent());
        Assert.Equal(18, rig.State(title).Value);

        foreach (var (level, set) in new[] { (25, setTo25), (999, setTooHigh), (-1, setTooLow) })
        {
            Assert.True(await rig.WriteAsync(title, level));
            Assert.Equal([set, query], rig.TakeSent());
        }

        await rig.ReceiveAsync(changed);
        Assert.Equal(30, rig.State(title).Value);
        Assert.Empty(rig.TakeSent());
    }

    /// <summary>Not direct: only up (01 00) and down (00 00) work.</summary>
    [Theory]
    [InlineData("Volume", "06 01 00 00", "9101", "93010100", "93010000", "94 01 0B")]
    [InlineData("Volume", "06 01 00 33", "9101", "93010100", "93010000", "94 01 0B")]
    [InlineData("Volume", "06 01 01 01", "9101", "93010100", "93010000", "94 01 0B")] // direct, but with a single step
    [InlineData("Subwoofer", "06 02 00 00", "9102", "93020100", "93020000", "94 02 0B")]
    [InlineData("Rear speakers", "06 04 00 00", "9104", "93040100", "93040000", "94 04 0B")]
    public async Task ALevelInSteps_GoesUpAndDown(string title, string description, string query, string up, string down, string changed)
    {
        await using var rig = await Rig.ReadyTandemAsync(description);
        rig.On(query, changed.Replace("94", "92"));
        Assert.Equal(ControlKind.Stepper, rig.Control(title).Kind);
        // Its buttons can be used before the device has said anything about it.
        Assert.Equal((true, null), (rig.State(title).IsEnabled, rig.State(title).Value));

        Assert.True(await rig.WriteAsync(title, 1));
        Assert.True(await rig.WriteAsync(title, -1));
        Assert.Equal([up, query, down, query], rig.TakeSent());

        await rig.ReceiveAsync(changed);
        Assert.Equal(11, rig.State(title).Value);
    }

    [Theory]
    [InlineData("06 03 01", "93030101", "93030100")]
    [InlineData("06 03 00", "93030001", "93030000")]
    public async Task Mute_RepeatsWhetherItIsDirect(string description, string on, string off)
    {
        await using var rig = await Rig.ReadyTandemAsync(description);
        rig.On("9103", "92 03 01");
        Assert.Equal(ControlKind.Toggle, rig.Control("Mute").Kind);
        await rig.RefreshAsync();
        Assert.Equal(1, rig.State("Mute").Value);

        rig.TakeSent();
        Assert.True(await rig.WriteAsync("Mute", 1));
        Assert.True(await rig.WriteAsync("Mute", 0));
        Assert.Equal([on, "9103", off, "9103"], rig.TakeSent());

        await rig.ReceiveAsync("94 03 00");
        Assert.Equal(0, rig.State("Mute").Value);
    }

    [Fact]
    public async Task LevelsTheDeviceDidNotDescribe_AreIgnored()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 01 01 33");
        foreach (string message in new[] { "92 02 05", "94 03 01", "92 04 05" }) await rig.ReceiveAsync(message);
        Assert.Equal(["Volume / Volume"], rig.Listing);
        Assert.Null(rig.Session.StateOf("mute"));
    }

    /// <summary>Frame types 10 higher need no acknowledgement ("Framing").</summary>
    [Fact]
    public async Task MessagesThatNeedNoAcknowledgement_AreReadToo()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 01 01 33");
        int acknowledged = rig.Device.Acknowledgements.Count;
        rig.Device.Send(0x10, 0x94, 0x01, 0x1E);
        rig.Device.Send(FrameType.SpeakerTable1, 0x94, 0x01, 0x05); // the other protocol's frame type
        await Eventually.TrueAsync(() => rig.Device.Acknowledgements.Count == acknowledged + 1);
        Assert.Equal(30, rig.State("Volume").Value);
    }

    // ------------------------------------------------------------------ sources

    private static DeviceControl Source(Rig<TandemSession> rig) => rig.Control("Input source");
    private static string[] Labels(Rig<TandemSession> rig) => Source(rig).Options.Select(o => o.Label).ToArray();
    private static string? Playing(Rig<TandemSession> rig) =>
        rig.State("Input source").Value is { } index ? Labels(rig)[(int)index] : null;

    [Fact]
    public async Task NumberedSources_AreAskedPickedAndFollowed()
    {
        await using var rig = await Rig.Tandem(Rig.Introduction).ReadyAsync();
        Assert.Equal(["TV", "Bluetooth", "HDMI 1", "HDMI 2"], Labels(rig));

        rig.On("3500", "36 1800 00");
        await rig.RefreshAsync();
        Assert.Equal(["3500"], rig.TakeSent());
        Assert.Equal("HDMI 1", Playing(rig));

        rig.On("30000118000100", "31 1801 00");
        Assert.True(await rig.WriteAsync("Input source", 3));
        Assert.Equal(["30000118000100"], rig.TakeSent());
        Assert.Equal("HDMI 2", Playing(rig));

        await rig.ReceiveAsync("31 1700 00");
        Assert.Equal("TV", Playing(rig));
    }

    /// <summary>Before version 5000 a source is only a code, and there is no query for it.</summary>
    [Fact]
    public async Task UnnumberedSources_ArePickedAndFollowed()
    {
        await using var rig = await Rig.Tandem(Rig.OlderIntroduction).ReadyAsync();
        Assert.Equal(["Bluetooth", "USB", "Audio in"], Labels(rig));
        await rig.RefreshAsync();
        Assert.Empty(rig.TakeSent());

        rig.On("3000010200", "31 02");
        Assert.True(await rig.WriteAsync("Input source", 1));
        Assert.Equal(["3000010200"], rig.TakeSent());
        Assert.Equal("USB", Playing(rig));

        await rig.ReceiveAsync("31 05");
        Assert.Equal("Audio in", Playing(rig));
    }

    [Fact]
    public async Task ASourceTheDeviceDoesNotSwitchTo_IsReportedAfterFiveSeconds()
    {
        await using var rig = await Rig.Tandem(Rig.Introduction).ReadyAsync();
        var write = rig.WriteAsync("Input source", 0);
        await rig.LapseAsync("30000117000000", 5);
        Assert.False(await write);
        Assert.True(rig.Session.IsOpen);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(4)]
    public async Task ASourceThatIsNotThere_IsNotAskedFor(int index)
    {
        await using var rig = await Rig.Tandem(Rig.Introduction).ReadyAsync();
        Assert.False(await rig.WriteAsync("Input source", index));
        Assert.Empty(rig.TakeSent());
    }

    /// <summary>Message 0E 00: count, then code, number and text for each.</summary>
    [Theory]
    [InlineData("0E 00 01 1801 'Console'", "TV,Bluetooth,HDMI 1,Console")]
    [InlineData("0E 00 02 1700 'Telly' 1800 'Box'", "Telly,Bluetooth,Box,HDMI 2")]
    [InlineData("0E 00 01 1801 ''", "TV,Bluetooth,HDMI 1,HDMI 2")]
    [InlineData("0E 00 01 0200 'Stick'", "TV,Bluetooth,HDMI 1,HDMI 2")]
    [InlineData("0E 01 01 1801 'Console'", "TV,Bluetooth,HDMI 1,HDMI 2")] // another type of name
    public async Task NamesGivenByTheOwner_ReplaceTheUsualOnes(string names, string expected)
    {
        await using var rig = await Rig.Tandem(Rig.Introduction, names).ReadyAsync();
        Assert.Equal(expected.Split(','), Labels(rig));
    }

    [Fact]
    public async Task CodesThatAreNotSources_AreLeftOut_AndTheOthersKeepTheirCode()
    {
        await using var rig = await Rig.Tandem("00 5010 40 03 0600 0B00 7F00").ReadyAsync();
        Assert.Equal(["Bluetooth"], Labels(rig));
        rig.On("3000010B000000", "31 0B00 00");
        Assert.True(await rig.WriteAsync("Input source", 0));
        Assert.Equal(["3000010B000000"], rig.TakeSent());
    }

    /// <summary>An HT-MT300 announces its TV input only, and plays from Bluetooth.</summary>
    [Fact]
    public async Task ASourceTheDeviceDidNotAnnounce_IsAddedOnce()
    {
        await using var rig = await Rig.Tandem("00 5000 40 01 1701 00000100").ReadyAsync();
        Assert.Equal(["TV"], Labels(rig));
        foreach (string message in new[] { "31 0B00 00", "31 1701 00", "36 0B00 00" }) await rig.ReceiveAsync(message);

        Assert.Equal(["TV", "Bluetooth"], Labels(rig));
        Assert.Equal("Bluetooth", Playing(rig));
        Assert.Equal([true, false], Source(rig).Options.Select(o => o.LeavesBluetooth));

        rig.On("3000010B000000", "31 0B00 00");
        Assert.True(await rig.WriteAsync("Input source", 1));
    }

    [Theory]
    [InlineData("31 1705 00", "TV")]  // the number differs: the code decides
    [InlineData("31 17", "TV")]       // no number
    [InlineData("31 7F00 00", null)]  // not a source to show
    [InlineData("31 0600 00", null)]
    public async Task TheSourceInUse_IsFoundByItsCode(string message, string? expected)
    {
        await using var rig = await Rig.Tandem(Rig.Introduction).ReadyAsync();
        await rig.ReceiveAsync("31 0B00 00");
        await rig.ReceiveAsync(message);
        Assert.Equal(expected, Playing(rig));
        Assert.Equal(4, Labels(rig).Length);
    }

    [Fact]
    public async Task ADeviceWithoutSources_IgnoresThem()
    {
        await using var rig = await Rig.ReadyTandemAsync("06 01 01 33");
        await rig.ReceiveAsync("31 1700 00");
        Assert.Equal(["Volume / Volume"], rig.Listing);
    }

    // ------------------------------------------------------------------ leaving Bluetooth (T13)

    /// <summary>Playing from Bluetooth, then switched to the TV. The check comes six seconds later.</summary>
    private static async Task<Rig<TandemSession>> LeaveBluetoothAsync(string introduction, string select, string notify)
    {
        var rig = await Rig.Tandem(introduction).ReadyAsync();
        await rig.ReceiveAsync("31 0B00 00");
        rig.On(select, notify);
        Assert.True(Source(rig).MayDisconnect(from: 1, to: 0));
        Assert.True(await rig.WriteAsync("Input source", 0));
        rig.TakeSent();
        return rig;
    }

    [Fact]
    public async Task ADeviceThatStaysAfterLeavingBluetooth_NeedsNoMoreWarnings()
    {
        await using var rig = await LeaveBluetoothAsync(Rig.Introduction, "30000117000000", "31 1700 00");
        rig.On("3500", "36 1700 00");
        await rig.Clock.PassAsync(TimeSpan.FromSeconds(6));
        await rig.AskedAsync("3500");
        await Eventually.TrueAsync(() => Source(rig).Options.All(o => !o.LeavesBluetooth), "the warnings go");

        Assert.Equal(["3500"], rig.TakeSent());
        Assert.False(Source(rig).MayDisconnect(from: 1, to: 0));
        Assert.True(rig.Session.IsOpen);
        Assert.Null(rig.Session.CloseReason);
        Assert.Equal("TV", Playing(rig));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // the radio link is gone, and Windows hasn't noticed
    public async Task ADeviceThatIsGoneAfterLeavingBluetooth_LosesItsChannel(bool acknowledges)
    {
        await using var rig = await LeaveBluetoothAsync(Rig.Introduction, "30000117000000", "31 1700 00");
        rig.Device.Acknowledges = acknowledges;
        await rig.Clock.PassAsync(TimeSpan.FromSeconds(6));
        await rig.AskedAsync("3500");
        Assert.True(rig.Session.IsOpen);

        await rig.LapseAsync("3500", acknowledges ? 4 : 1.2);
        for (int attempt = 2; !acknowledges && attempt <= 3; attempt++) await rig.LapseAsync("3500", 1.2);
        if (!acknowledges) rig.Clock.Advance(TimeSpan.FromSeconds(0.4));

        await rig.ClosedAsync();
        Assert.NotNull(rig.Session.CloseReason);
        Assert.All(rig.TakeSent(), p => Assert.Equal("3500", p));
    }

    [Fact]
    public async Task BeforeVersion5000_LeavingBluetoothIsNotChecked()
    {
        await using var rig = await Rig.Tandem("00 4000 10 02 02 0B").ReadyAsync();
        await rig.ReceiveAsync("31 0B");
        rig.On("3000010200", "31 02");
        Assert.True(await rig.WriteAsync("Input source", 0));
        rig.TakeSent();
        await rig.Clock.PassAsync(TimeSpan.FromSeconds(6));
        await rig.SettleAsync();
        Assert.Empty(rig.Clock.Armed);
        Assert.Empty(rig.TakeSent());
        Assert.True(rig.Session.IsOpen);
    }

    [Theory]
    [InlineData("31 1800 00", 0, "30000117000000", "31 1700 00")] // from HDMI to the TV
    [InlineData("31 1700 00", 1, "3000010B000000", "31 0B00 00")] // from the TV to Bluetooth
    [InlineData("31 7F00 00", 0, "30000117000000", "31 1700 00")] // from a source that isn't known
    public async Task AnyOtherSwitch_IsNotChecked(string playing, int index, string select, string notify)
    {
        await using var rig = await Rig.Tandem(Rig.Introduction).ReadyAsync();
        await rig.ReceiveAsync(playing);
        rig.On(select, notify);
        Assert.True(await rig.WriteAsync("Input source", index));
        Assert.DoesNotContain(TimeSpan.FromSeconds(6), rig.Clock.Armed);
    }

    // ------------------------------------------------------------------ battery

    /// <summary>1E 00 lists what the device has, 03 being a battery; 1E 03 gives a number of them.</summary>
    [Theory]
    [InlineData("1E 00 01 03", true)]
    [InlineData("1E 00 03 010203", true)]
    [InlineData("1E 03 01", true)]
    [InlineData("1E 00 02 0102", false)]
    [InlineData("1E 03 00", false)]
    [InlineData("1E 01 03", false)]
    public async Task TheBattery_IsAskedForIfThereIsOne(string description, bool present)
    {
        await using var rig = await Rig.ReadyTandemAsync(description);
        rig.On("66", "67 00 00 41 01 00000000000000");
        await rig.RefreshAsync();
        Assert.Equal(present ? ["66"] : [], rig.TakeSent());
        Assert.Equal(present ? new MusicCentreBattery(65, true) : null, rig.Session.Battery);
    }

    /// <summary>Kind, then blocks of ten bytes with the level and charging at offsets 1 and 2. Kind 01 has two.</summary>
    [Theory]
    [InlineData("67 00 00 41 01 00000000000000", 65, true)]
    [InlineData("68 00 00 64 00 00000000000000", 100, false)]
    [InlineData("68 00 00 00 00", 0, false)]
    [InlineData("67 01 00 50 00 00000000000000 00 28 01 00000000000000", 40, true)]  // the lower of the pair is shown
    [InlineData("68 01 00 28 01 00000000000000 00 50 00 00000000000000", 40, true)]
    [InlineData("67 01 00 FF 00 00000000000000 00 28 00 00000000000000", 40, false)] // one speaker isn't there
    [InlineData("67 00 00 50 00 00000000000000 00 28 01 00000000000000", 80, false)] // kind 00 has one block
    public async Task ABatteryLevel_IsRead(string message, int percent, bool charging)
    {
        await using var rig = await Rig.ReadyTandemAsync("1E 00 01 03");
        var seen = new List<MusicCentreBattery>();
        rig.Session.BatteryChanged += seen.Add;
        await rig.ReceiveAsync(message);
        Assert.Equal([new MusicCentreBattery(percent, charging)], seen);
        Assert.Equal(seen[0], rig.Session.Battery);
    }

    [Theory]
    [InlineData("67 00 00 65 00 00000000000000")]
    [InlineData("67 00")]
    [InlineData("67 01 00 FF 00 00000000000000 00 FF 00 00000000000000")]
    public async Task AnImpossibleBatteryLevel_IsIgnored(string message)
    {
        await using var rig = await Rig.ReadyTandemAsync("1E 00 01 03");
        await rig.ReceiveAsync(message);
        Assert.Null(rig.Session.Battery);
    }
}
