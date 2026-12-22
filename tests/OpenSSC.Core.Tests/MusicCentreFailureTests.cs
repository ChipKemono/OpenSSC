using System.IO.Compression;
using OpenSSC.Core.Framing;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Simulation;

namespace OpenSSC.Core.Tests;

/// <summary>Music Centre set-up when the device answers badly, stops answering, or goes away.</summary>
public class MusicCentreFailureTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ManualClock _clock = new();
    private readonly ScriptedTransport _device = new();
    private SessionOptions Options => new() { Time = _clock };

    // ------------------------------------------------------------------ MC1

    /// <summary>Every question of the MC1 set-up with a complete answer. The tree holds one on/off setting, 0x0012.</summary>
    private static Dictionary<string, byte[]> Mc1Answers()
    {
        using var zip = new MemoryStream();
        using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = archive.CreateEntry("settings_tree.json").Open())
            entry.Write("""{ "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [ { "id": 18, "type": "b", "txt": "r:ClearAudio+" } ] } }"""u8);
        return new Dictionary<string, byte[]>
        {
            ["0000"] = [0x01, 0x00, 0x01, 0x00, 0x00, 0x00],
            ["0200"] = [0x03, 0x00, 0x00, 0x02, (byte)'i', (byte)'d', 0x01, 0x01],
            ["0400"] = [0x05, 0x00, 0x03, .. "MC1"u8],
            ["0401"] = [0x05, 0x01, 0x03, .. "1.0"u8],
            ["0403"] = [0x05, 0x03, 0x01],
            ["0600"] = [0x07, 0x00, 0x02, 0xD0, 0x30],
            ["080101"] = [0x09, 0x01, 0x00],
            ["D0D0"] = [0xD1, 0xD0, 0x00, 0x32],
            ["3030"] = [0x31, 0x30, 0x00, 0x00, .. zip.ToArray()],
            ["32320012"] = [0x33, 0x32, 0x00, 0x12, 0x01, 0x03, .. "CA+"u8, 0x00, 0x00, 0x00],
        };
    }

    private async Task<Mc1Session> ConnectMc1Async(Dictionary<string, byte[]> answers)
    {
        _device.Script = (device, frame) =>
        {
            if (answers.TryGetValue(Convert.ToHexString(frame.Payload), out var reply)) device.Send(FrameType.SpeakerTable1, reply);
        };
        var session = new Mc1Session(_device, "test", Options);
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle); // the only wait: every question gets an answer
        await ready.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        return session;
    }

    public static TheoryData<string> Mc1Questions => new(Mc1Answers().Keys);

    [Theory]
    [MemberData(nameof(Mc1Questions))]
    public async Task Mc1_AReplyCutShort_CostsOnlyWhatItHeld(string question)
    {
        // As short as a reply can be and still be taken for the answer.
        var answers = Mc1Answers();
        answers[question] = answers[question][..(question is "3030" or "32320012" ? 4 : 2)];
        await using var session = await ConnectMc1Async(answers);

        Assert.Equal(SessionState.Operational, session.State);
        Assert.Equal(question is not ("0600" or "D0D0"), session.Controls.Any(c => c.Title == "Volume"));
        Assert.Equal(question is not ("0600" or "3030" or "32320012"), session.Controls.Any(c => c.Title == "CA+"));
        Assert.Equal(question == "0400" ? null : "MC1", session.Identity.ModelName);
    }

    [Theory]
    [InlineData("33", "D9")]                     // only the message ID
    [InlineData("3532", "D9D0", "39", "3932")]   // no setting ID, no value
    [InlineData("353200", "393200", "29", "C5C2")]
    [InlineData("37320012", "35320012", "3532001201")] // the setting, but nothing about it
    public async Task Mc1_ShortMessagesAfterSetUp_AreIgnored(params string[] messages)
    {
        await using var session = await ConnectMc1Async(Mc1Answers());
        foreach (var message in messages) _device.Send(FrameType.SpeakerTable1, Convert.FromHexString(message));
        _device.Send(FrameType.SpeakerTable1, 0xD9, 0xD0, 0x07);
        await Eventually.TrueAsync(() => session.StateOf("volume:D0")?.Value == 7, "the volume after the short messages");
        Assert.True(session.IsOpen);
    }

    [Fact]
    public async Task Mc1_MuteThatOnlySwitches_IsNotSentWhenItIsRightAlready()
    {
        var answers = Mc1Answers();
        answers["0600"] = [0x07, 0x00, 0x01, 0xD7];
        answers["D6D7"] = [0xD7, 0xD7, 0x01];
        await using var session = await ConnectMc1Async(answers);
        var mute = Assert.Single(session.Controls);
        await session.RefreshAsync(Ct);
        await Eventually.TrueAsync(() => session.StateOf(mute.Key)?.Value == 1, "muted");

        Assert.True(await session.WriteAsync(mute, new ControlWrite { Value = 1 }, Ct));
        Assert.DoesNotContain("D8D7", _device.Payloads);
        Assert.True(await session.WriteAsync(mute, new ControlWrite { Value = 0 }, Ct));
        Assert.Contains("D8D7", _device.Payloads);
    }

    // ------------------------------------------------------------------ Tandem

    private static readonly byte[] Introduction = [0x00, 0x50, 0x00, 0x40, 0x01, 0x0B, 0x00];
    private static readonly byte[] VolumeCapability = [0x06, 0x01, 0x01, 51];

    [Theory]
    [InlineData("0F01")]     // before it has been asked anything
    [InlineData("05000001")] // part-way through the questions
    public async Task Tandem_DeviceStartsOverDuringSetUp_IsAskedAgain(string duringMessage)
    {
        bool hasStartedOver = false, isReady = false;
        _device.Script = (device, frame) =>
        {
            string message = Convert.ToHexString(frame.Payload);
            if (message == "0F01") isReady = true;
            if (message == duringMessage && !hasStartedOver)
            {
                (hasStartedOver, isReady) = (true, false);
                device.Send(FrameType.Generic, Introduction);
            }
            if (message != "0F02" || !isReady) return;
            device.Send(FrameType.Generic, VolumeCapability);
            device.Send(FrameType.Generic, 0x03);
        };
        await using var session = new TandemSession(_device, "test", Options);
        var ready = session.InitializeAsync(Ct);
        _device.Send(FrameType.Generic, Introduction);

        // The clock stands still: waiting for a description that isn't coming would never end.
        await ready.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(["Volume", "Input source"], session.Controls.Select(c => c.Title));
        Assert.Equal(2, _device.Payloads.Count(p => p == "0F01"));
    }

    [Fact]
    public async Task Tandem_ManyChangesOfOneSetting_AreReadOnce()
    {
        var soundbar = SimulatedMusicCentre.TandemSoundbar();
        await using var session = new TandemSession(soundbar.Connect(), "test", Options);
        await session.InitializeAsync(Ct);
        await session.RefreshAsync(Ct);
        const string query = "912001FFFF00";
        int Queries() { lock (soundbar.ReceivedFrames) return soundbar.ReceivedFrames.Count(f => Convert.ToHexString(f.Payload) == query); }
        int before = Queries();

        // Night mode changes twenty times before the first query is acknowledged.
        soundbar.Silent = true;
        for (int i = 0; i < 20; i++) soundbar.SendFrame(FrameType.Generic, [0x94, 0x20, 0x01, 0x01, 0xFF, 0xFF, 0x00]);
        await Eventually.TrueAsync(() => _clock.Armed.Any(), "the first query");
        soundbar.Silent = false;
        soundbar.SendFrame(FrameType.Generic, [0x94, 0x01, 30]);
        await _clock.PassAsync(Options.AckTimeout);
        await Eventually.TrueAsync(() => Queries() > before, "the setting to be read");
        await _clock.IdleAsync();
        Assert.InRange(Queries() - before, 1, 3); // one on its way, one for the changes since, and a resend
    }

    [Fact]
    public async Task Tandem_NumbersBeyondTheRange_AreBroughtBackIntoIt()
    {
        var soundbar = SimulatedMusicCentre.TandemSoundbar();
        await using var session = new TandemSession(soundbar.Connect(), "test", Options);
        await session.InitializeAsync(Ct);
        var delay = session.Controls.Single(c => c.Title == "Audio delay");
        Assert.True(await session.WriteAsync(delay, new ControlWrite { Value = 40000 }, Ct));
        lock (soundbar.ReceivedFrames) Assert.Contains(soundbar.ReceivedFrames, f => Convert.ToHexString(f.Payload) == "F410000202" + "02012C");
    }

    // ------------------------------------------------------------------ the channel closes

    [Fact]
    public async Task Mc1_ChannelClosesDuringSetUp_FailsAtOnce()
    {
        await using var session = new Mc1Session(_device, "test", Options);
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await _device.NextFrameAsync();
        await _clock.ArmedAsync(Options.ReplyTimeout);
        _device.Close();
        // The clock stands still, so this finishes only if closing ends the wait.
        await Assert.ThrowsAsync<SessionException>(() => ready.WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }

    [Fact]
    public async Task Tandem_ChannelClosesWhileTheDeviceDescribesItself_FailsAtOnce()
    {
        await using var session = new TandemSession(_device, "test", Options);
        var ready = session.InitializeAsync(Ct);
        _device.Send(FrameType.Generic, 0x00, 0x50, 0x00, 0x40, 0x00);
        await _clock.ArmedAsync(Options.DescriptionTimeout);
        _device.Close();
        await Assert.ThrowsAsync<SessionException>(() => ready.WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }
}
