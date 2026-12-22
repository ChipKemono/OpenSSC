using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Framing;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;

namespace OpenSSC.Core.Tests;

public class MusicCentreTests
{
    private static readonly SessionOptions Fast = new()
    {
        SettleDelay = TimeSpan.Zero,
        ReplyTimeout = TimeSpan.FromMilliseconds(500),
        AckTimeout = TimeSpan.FromMilliseconds(200),
        IntroductionDelay = TimeSpan.FromMilliseconds(200),
        DescriptionTimeout = TimeSpan.FromSeconds(2),
        SourceCheckDelay = TimeSpan.FromMilliseconds(200),
    };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<T> ReadyAsync<T>(T session) where T : MusicCentreSession
    {
        await session.InitializeAsync(Ct);
        await session.RefreshAsync(Ct);
        await session.RefreshBatteryAsync(Ct);
        await Task.Delay(100, Ct);
        return session;
    }

    private static DeviceControl Control(MusicCentreSession session, string group, string title) =>
        session.Controls.Single(c => c.Group == group && c.Title == title);

    private static ControlState State(MusicCentreSession session, string group, string title) =>
        session.StateOf(Control(session, group, title).Key)!;

    private static string[] Sent(SimulatedDevice device)
    {
        lock (device.ReceivedFrames) return device.ReceivedFrames.Select(f => Convert.ToHexString(f.Payload)).ToArray();
    }

    // ------------------------------------------------------------------ Tandem

    [Fact]
    public async Task Tandem_Handshake_FollowsTheSteppedOrder()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = new TandemSession(device.Connect(), "test", Fast);
        await session.InitializeAsync(Ct);

        Assert.Equal(SessionState.Operational, session.State);
        Assert.Equal("HT-MT300", session.Identity.ModelName);
        Assert.Equal("1.23", session.Identity.FirmwareVersion);
        var sent = Sent(device);
        Assert.Equal(5, sent.Length);
        Assert.Equal("0F01", sent[0]);
        Assert.StartsWith("01", sent[1]);
        Assert.Equal(8, sent[1].Length);
        Assert.Equal("05000001", sent[2]);
        Assert.Equal("0F02", sent[3]);
        Assert.Equal("0F00", sent[4]);
        lock (device.ReceivedFrames) Assert.All(device.ReceivedFrames, f => Assert.Equal(FrameType.Generic, f.Type));
    }

    [Fact]
    public async Task Tandem_AsksAQuietDeviceToIntroduceItself()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        device.Opened = null;
        await using var session = new TandemSession(device.Connect(), "test", Fast);
        await session.InitializeAsync(Ct);
        Assert.Equal("04", Sent(device)[0]);
        Assert.NotEmpty(session.Controls);
    }

    [Fact]
    public async Task Tandem_SilentDeviceFails()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        device.Silent = true;
        await using var session = new TandemSession(device.Connect(), "test", Fast);
        await Assert.ThrowsAsync<SessionException>(() => session.InitializeAsync(Ct));
    }

    [Fact]
    public async Task Tandem_BuildsControlsAndReadsTheirState()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));

        var volume = Control(session, "Volume", "Volume");
        Assert.Equal((ControlKind.Number, 0, 50), (volume.Kind, volume.Minimum, volume.Maximum));
        Assert.Equal(18, session.StateOf(volume.Key)!.Value);
        Assert.Equal(6, State(session, "Volume", "Subwoofer").Value);
        Assert.Equal(0, State(session, "Volume", "Mute").Value);

        Assert.Equal(["TV", "Bluetooth", "Analogue", "USB"], Control(session, "Input source", "Input source").Options.Select(o => o.Label));
        Assert.Equal(0, State(session, "Input source", "Input source").Value);

        Assert.Equal(7, Control(session, "Sound field", "Sound field").Options.Count);
        Assert.Equal(0x0101, State(session, "Sound field", "Sound field").Value);
        Assert.Equal(0, State(session, "Night mode", "Night mode").Value);
        Assert.Equal(1, State(session, "Voice", "Voice").Value);

        var delay = Control(session, "Speaker set-up", "Audio delay");
        Assert.Equal((ControlArea.Sound, 0, 300, 25), (delay.Area, delay.Minimum, delay.Maximum, delay.Step));
        Assert.Equal(50, session.StateOf(delay.Key)!.Value);
        Assert.Equal(0x0011, State(session, "Speaker set-up", "Subwoofer placement").Value);
        Assert.Equal(1, State(session, "Bluetooth", "Bluetooth standby").Value);
        Assert.Equal(ControlArea.Power, Control(session, "Power", "Power").Area);
        Assert.Null(session.Battery);
    }

    [Theory]
    [InlineData("Volume", "Volume", 25, "93010219")]
    [InlineData("Volume", "Mute", 1, "93030101")]
    [InlineData("Sound field", "Sound field", 0x0103, "931201030000")]
    [InlineData("Night mode", "Night mode", 1, "932001FFFF010101")]
    [InlineData("Speaker set-up", "Audio delay", 75, "F410000202" + "02004B")]
    [InlineData("Bluetooth", "AAC", 0, "F420010002010100")]
    [InlineData("Input source", "Input source", 1, "3000010B000000")]
    public async Task Tandem_WritesAndReadsBack(string group, string title, int value, string expected)
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));

        Assert.True(await session.WriteAsync(Control(session, group, title), new ControlWrite { Value = value }, Ct));

        Assert.Contains(expected, Sent(device));
        Assert.Equal(value, State(session, group, title).Value);
    }

    [Fact]
    public async Task Tandem_ChangeOnTheDevice_IsReadAgain()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));
        var changed = new List<string>();
        session.ControlChanged += (c, s) => { lock (changed) changed.Add($"{c.Title}={s.Value}"); };

        device.SendFrame(FrameType.Generic, [0x94, 0x01, 30]);                                  // volume knob
        device.SendFrame(FrameType.Generic, [0x31, 0x02, 0x00, 0x00]);                          // switched to USB
        device.SendFrame(FrameType.Generic, [0x94, 0x12, 0x02, 0x01, 0x04, 0x01, 0xFF, 0xFF, 0x01]); // Music unavailable, then the whole list
        await Task.Delay(300, Ct);

        Assert.Equal(30, State(session, "Volume", "Volume").Value);
        Assert.Equal(3, State(session, "Input source", "Input source").Value);
        Assert.Contains(0x0104, State(session, "Sound field", "Sound field").DisabledOptions);
        lock (changed) Assert.Contains("Volume=30", changed);
    }

    [Fact]
    public async Task Tandem_PlayingAnUnannouncedSource_AddsIt()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));
        device.SendFrame(FrameType.Generic, [0x31, 0x10, 0x01, 0x00]); // FM radio
        await Task.Delay(150, Ct);

        var source = Control(session, "Input source", "Input source");
        Assert.Equal("FM radio", source.Options[(int)State(session, "Input source", "Input source").Value!.Value].Label);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Tandem_LeavingBluetooth_ClosesOnlyIfTheDeviceHasGone(bool goesAway)
    {
        var clock = new ManualClock();
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = new TandemSession(device.Connect(), "test", new SessionOptions { Time = clock });
        await session.InitializeAsync(Ct);
        await session.RefreshAsync(Ct);
        DeviceControl Source() => Control(session, "Input source", "Input source");
        await session.WriteAsync(Source(), new ControlWrite { Value = 1 }, Ct); // Bluetooth
        Assert.True(Source().MayDisconnect(1, 0));
        Assert.False(Source().MayDisconnect(0, 1));

        Assert.True(await session.WriteAsync(Source(), new ControlWrite { Value = 0 }, Ct)); // TV
        device.Silent = goesAway;
        await clock.PassAsync(TimeSpan.FromSeconds(6));
        if (goesAway)
        {
            await clock.PassAsync(TimeSpan.FromSeconds(4));
            await Eventually.TrueAsync(() => !session.IsOpen, "closed");
            Assert.Contains("Bluetooth input", session.CloseReason);
        }
        else
        {
            await Eventually.TrueAsync(() => !Source().MayDisconnect(1, 0), "no more warnings: it stays connected");
            Assert.True(session.IsOpen);
        }
    }

    [Fact]
    public async Task Tandem_DeviceStartingOver_IsDescribedAgain()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));
        int controls = session.Controls.Count;
        var restarted = new TaskCompletionSource();
        session.Restarted += () => restarted.TrySetResult();

        device.Opened!();
        await restarted.Task.WaitAsync(TimeSpan.FromSeconds(3), Ct);

        Assert.True(session.IsOpen);
        Assert.Equal(controls, session.Controls.Count);
        Assert.Equal(2, Sent(device).Count(p => p == "0F02"));
    }

    [Fact]
    public async Task Tandem_OldVersion_HasStepsEqualiserAndBattery()
    {
        var device = SimulatedMusicCentre.TandemAudioSystem();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));

        Assert.Equal("100201", Sent(device)[0]);
        Assert.DoesNotContain(Sent(device), p => p[..2] is "0F" or "35");
        Assert.Equal(new MusicCentreBattery(65, true), session.Battery);

        var volume = Control(session, "Volume", "Volume");
        Assert.Equal(ControlKind.Stepper, volume.Kind);
        await session.WriteAsync(volume, new ControlWrite { Value = 1 }, Ct);
        Assert.Contains("93010100", Sent(device));
        Assert.Equal(11, session.StateOf(volume.Key)!.Value);

        var eq = Control(session, "Equaliser", "Equaliser");
        Assert.Equal((-5, 5), (eq.Minimum, eq.Maximum));
        Assert.Equal(["100", "330", "1k", $"{3.33:0.##}k", "10k"], eq.Bands.Select(b => b.Label));
        var state = session.StateOf(eq.Key)!;
        Assert.Equal(0x0202, state.Value);
        Assert.Equal([-2, 0, 2, 0, -2], state.Bands.OrderBy(b => b.Key).Select(b => b.Value));

        await session.WriteAsync(eq, new ControlWrite { Value = 0x0203 }, Ct);
        Assert.Contains("931002030000", Sent(device));
        await session.WriteAsync(eq, new ControlWrite { Bands = new Dictionary<int, int> { [1] = 5, [2] = 0, [3] = -5, [4] = 0, [5] = 1 } }, Ct);
        Assert.Contains("93100203100A" + "010B" + "0206" + "0301" + "0406" + "0507", Sent(device));
        Assert.Equal([5, 0, -5, 0, 1], session.StateOf(eq.Key)!.Bands.OrderBy(b => b.Key).Select(b => b.Value));
    }

    [Fact]
    public async Task Tandem_IgnoresDamagedMessages()
    {
        var device = SimulatedMusicCentre.TandemSoundbar();
        await using var session = await ReadyAsync(new TandemSession(device.Connect(), "test", Fast));
        foreach (byte[] payload in new byte[][] { [0x92], [0x92, 0x12, 0x01], [0xF3, 0x20, 0x01, 0x00], [0x94, 0x12, 0x05, 0x01], [0x31], [0x67, 0x00], [0xFE, 0x01] })
            device.SendFrame(FrameType.Generic, payload);
        device.SendFrame(FrameType.Generic, [0x94, 0x01, 31]);
        await Task.Delay(200, Ct);
        Assert.True(session.IsOpen);
        Assert.Equal(31, State(session, "Volume", "Volume").Value);
    }

    // ------------------------------------------------------------------ MC1

    [Fact]
    public async Task Mc1_BuildsControlsAndReadsTheirState()
    {
        var device = SimulatedMusicCentre.Mc1Speaker();
        await using var session = await ReadyAsync(new Mc1Session(device.Connect(), "test", Fast));

        Assert.Equal("SRS-MC1", session.Identity.ModelName);
        Assert.Equal("2.0.0", session.Identity.FirmwareVersion);
        Assert.Equal(new MusicCentreBattery(80, false), session.Battery);
        Assert.Contains("080101", Sent(device));

        Assert.Equal(12, State(session, "Volume", "Volume").Value);
        Assert.Equal(["Bluetooth", "HDMI 1"], Control(session, "Input source", "Input source").Options.Select(o => o.Label));
        Assert.Equal(["Standard", "Live", "Party"], Control(session, "Sound", "Sound mode").Options.Select(o => o.Label));
        Assert.Equal([2], State(session, "Sound", "Sound mode").DisabledOptions);
        Assert.Equal(1, State(session, "Sound", "ClearAudio+").Value);
        Assert.Equal(["Bass", "Treble"], session.Controls.Where(c => c.Group == "Equaliser").Select(c => c.Title));
        Assert.Equal(3, State(session, "Equaliser", "Bass").Value);
        Assert.Equal(-2, State(session, "Equaliser", "Treble").Value);
        Assert.Equal("Kitchen", State(session, "System", "Device name").Text);
        Assert.Equal((ControlKind.Label, "1234567"),
            (Control(session, "System", "Serial number").Kind, State(session, "System", "Serial number").Text));
        Assert.True(Control(session, "System", "Forget paired devices").NeedsConfirmation);
        Assert.True(Control(session, "Power", "Turn off").NeedsConfirmation);
        Assert.DoesNotContain(session.Controls, c => c.Title == "Unknown");
    }

    [Theory]
    [InlineData("Volume", "Volume", 20, "D8D014")]
    [InlineData("Volume", "Mute", 1, "D8D601")]
    [InlineData("Sound", "Sound mode", 1, "3833001101")]
    [InlineData("Sound", "ClearAudio+", 0, "3832001201")]   // 1 means off
    [InlineData("Equaliser", "Bass", -4, "38360014FFFFFFFC")]
    [InlineData("System", "Sleep timer (minutes)", 2, "3834002202")]
    [InlineData("Input source", "Input source", 0xA0, "2820A0")]
    public async Task Mc1_WritesAndReadsBack(string group, string title, int value, string expected)
    {
        var device = SimulatedMusicCentre.Mc1Speaker();
        await using var session = await ReadyAsync(new Mc1Session(device.Connect(), "test", Fast));
        Assert.True(await session.WriteAsync(Control(session, group, title), new ControlWrite { Value = value }, Ct));
        Assert.Contains(expected, Sent(device));
        Assert.Equal(value, State(session, group, title).Value);
    }

    [Fact]
    public async Task Mc1_NewStatus_ChangesRangeAndAvailability()
    {
        var device = SimulatedMusicCentre.Mc1Speaker();
        await using var session = await ReadyAsync(new Mc1Session(device.Connect(), "test", Fast));

        // Bass: range now 0 to 5, and not available.
        device.SendFrame(FrameType.SpeakerTable1, [0x35, 0x36, 0, 20, 1, 4, .. "Bass"u8, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 1, 0]);
        await Task.Delay(150, Ct);

        Assert.Equal((0, 5), (Control(session, "Equaliser", "Bass").Minimum, Control(session, "Equaliser", "Bass").Maximum));
        Assert.False(State(session, "Equaliser", "Bass").IsEnabled);
        Assert.Equal(3, State(session, "Equaliser", "Bass").Value);
    }

    // ------------------------------------------------------------------ choosing the protocol

    [Theory]
    [InlineData(false, typeof(TandemSession))]
    [InlineData(true, typeof(Mc1Session))]
    public async Task Connection_PicksTheSessionForTheProtocol(bool mc1, Type expected)
    {
        var device = mc1 ? SimulatedMusicCentre.Mc1Speaker() : SimulatedMusicCentre.TandemSoundbar();
        await using var connection = new DeviceConnection(new SimulatedEndpoint("HT-MT300", device),
            new DeviceConnectionOptions { OpenAttemptDelays = [TimeSpan.Zero], Session = Fast });
        var ready = new TaskCompletionSource<IDeviceSession>();
        connection.SessionReady += s => ready.TrySetResult(s);
        connection.Start();
        Assert.IsType(expected, await ready.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }

    [Theory]
    [InlineData("HT-MT300", DeviceCategory.Soundbar)]
    [InlineData("SRS-XB41", DeviceCategory.Speaker)]
    [InlineData("HT-AN7", DeviceCategory.WearableSpeaker)]
    public void Catalog_KnowsMusicCentreModels(string name, DeviceCategory category) =>
        Assert.Equal(category, ModelCatalog.Match(name)!.Category);

    [Theory]
    [InlineData("HT-X9999", DeviceCategory.Soundbar)]
    [InlineData("GTK-X1BT", DeviceCategory.PartySpeaker)]
    [InlineData("MHC-M20", DeviceCategory.AudioSystem)]
    public void Catalog_GuessesUnlistedMusicCentreModels(string name, DeviceCategory category) =>
        Assert.Equal(category, ModelCatalog.GuessFamily(name));
}
