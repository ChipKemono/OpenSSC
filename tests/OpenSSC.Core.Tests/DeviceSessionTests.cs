using OpenSSC.Core.Framing;
using OpenSSC.Core.Link;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using OpenSSC.Core.Simulation;

namespace OpenSSC.Core.Tests;

/// <summary>The Sound Connect handshake and requests (spec §6.1), byte by byte and on a manual clock.</summary>
public class DeviceSessionTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300), Reply = TimeSpan.FromMilliseconds(2500);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ManualClock _clock = new();
    private readonly ScriptedTransport _device = new();

    private DeviceSession Session(IByteTransport? transport = null, ProtocolGeneration? hint = null) =>
        new(transport ?? _device, hint, "test", new SessionOptions { Time = _clock });

    /// <summary>Answers each payload (hexadecimal, after the table's frame type) with a reply on the same table.</summary>
    private void Answer(params (string Query, string Reply)[] answers) => _device.Script = (device, frame) =>
    {
        string query = $"{frame.Type:X2}:{Convert.ToHexString(frame.Payload)}";
        foreach (var (asked, reply) in answers)
            if (asked == query) device.Send(frame.Type, Convert.FromHexString(reply));
    };

    private static readonly (string, string)[] Gen2 =
    [
        ("0C:0000", "0100000000210000"), ("0C:0600", "0700022010" + "5000"), ("0E:0600", "070001FC00"),
        ("0C:0401", "05010A" + "57482D31303030584D35"), ("0C:0402", "050205" + "322E332E31"), ("0C:0403", "05033001"),
    ];

    private string Asked => string.Join(" ", _device.Frames.Select(f => $"{f.Type:X2}:{Convert.ToHexString(f.Payload)}"));

    [Fact]
    public async Task Generation2_AsksTheseQuestionsInThisOrder()
    {
        Answer(Gen2);
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await ready;

        Assert.Equal("0C:0000 0C:0600 0E:0600 0C:0401 0C:0402 0C:0403", Asked);
        Assert.Equal((SessionState.Operational, ProtocolGeneration.Gen2), (session.State, session.Generation));
        Assert.Equal(new DeviceIdentity("WH-1000XM5", "2.3.1", 0x30, 0x01), session.Identity);
        Assert.Equal(0x00000021u, session.ProtocolInfo!.Revision);
        Assert.True(session.Capabilities.Has(ControlTable.Table1, 0x20));
        Assert.True(session.Capabilities.Has(ControlTable.Table1, 0x50));
        Assert.True(session.Capabilities.Has(ControlTable.Table2, 0xFC));
        Assert.False(session.Capabilities.Has(ControlTable.Table1, 0xFC));
        await _clock.IdleAsync(); // nothing left running
    }

    [Theory]
    [InlineData("01000200", "generation 1: four bytes")]
    [InlineData("0100000000210001", "generation 2 without table 2")]
    public async Task Table2_IsOnlyAskedForWhenTheDeviceHasIt(string protocolReply, string _)
    {
        Answer([("0C:0000", protocolReply), .. Gen2[1..]]);
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await ready;
        Assert.Equal("0C:0000 0C:0600 0C:0401 0C:0402 0C:0403", Asked);
    }

    [Fact]
    public async Task FirstQuestionIgnored_IsAskedAgain()
    {
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await _device.NextFrameAsync();
        Answer(Gen2);
        await _clock.PassAsync(Reply);
        await ready;
        Assert.StartsWith("0C:0000 0C:0000 0C:0600", Asked);
    }

    [Fact]
    public async Task NoAnswerToTheProtocolQuestion_Fails()
    {
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await _clock.PassAsync(Reply);
        await _clock.PassAsync(Reply);
        await Assert.ThrowsAsync<SessionException>(() => ready);
    }

    [Fact]
    public async Task NoCapabilityListOrIdentity_StillBecomesOperational()
    {
        Answer(("0C:0000", "01000200"));
        var answer = _device.Script!;
        var capabilities = new TaskCompletionSource<Task>();
        _device.Script = (device, frame) =>
        {
            // From here on nothing is answered. The answered question before it waited for the same time.
            if (Convert.ToHexString(frame.Payload) == "0600") capabilities.TrySetResult(_clock.NextArmedAsync(Reply));
            answer(device, frame);
        };
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await (await capabilities.Task);
        _clock.Advance(Reply);
        foreach (var wait in new[] { Reply, Reply, TimeSpan.FromSeconds(1.5) }) await _clock.PassAsync(wait);
        await ready;
        Assert.False(session.Capabilities.IsKnown);
        Assert.Equal(new DeviceIdentity(null, null, null, null), session.Identity);
    }

    [Fact]
    public async Task CapabilityListForTable2_IsAskedForAgainWhenItDoesNotCome()
    {
        Answer(Gen2);
        var answer = _device.Script!;
        var ignored = new TaskCompletionSource<Task>();
        _device.Script = (device, frame) =>
        {
            if (frame.Type == FrameType.ControlTable2 && ignored.TrySetResult(_clock.NextArmedAsync(Reply))) return;
            answer(device, frame);
        };
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await (await ignored.Task);
        _clock.Advance(Reply);
        await ready;
        Assert.StartsWith("0C:0000 0C:0600 0E:0600 0E:0600 0C:0401", Asked);
        Assert.True(session.Capabilities.Has(ControlTable.Table2, 0xFC));
    }

    [Fact]
    public async Task ChannelClosesDuringSetUp_FailsAtOnce()
    {
        await using var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await _clock.ArmedAsync(Reply);
        _device.Close();
        // The clock stands still, so this finishes only if closing ends the wait.
        await Assert.ThrowsAsync<SessionException>(() => ready.WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }

    [Fact]
    public async Task CancelledSetUp_StopsAskingAndNeverBecomesOperational()
    {
        await using var session = Session();
        using var cancel = new CancellationTokenSource();
        var ready = session.InitializeAsync(cancel.Token);
        await _clock.PassAsync(Settle);
        await _clock.ArmedAsync(Reply);
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ready.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.Equal("0C:0000", Asked);
        Assert.NotEqual(SessionState.Operational, session.State);
    }

    [Theory]
    [InlineData(1, "")]
    [InlineData(2, "")]
    [InlineData(5, "")]
    [InlineData(7, "003CFF")] // noise, with an end marker, between the reads
    public async Task WholeSession_WorksWhateverTheReadsLookLike(int piece, string noise)
    {
        var device = SimulatedProfiles.SpeakerGen2("ULT FIELD 7");
        await using var session = Session(new ReshapingTransport(device.Connect(), piece, Convert.FromHexString(noise)));
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await ready;
        Assert.Equal("ULT FIELD 7", session.Identity.ModelName);
        Assert.True(session.Capabilities.Has(ControlTable.Table2, 0xFC));
    }

    // ------------------------------------------------------------------ after set-up

    private async Task<DeviceSession> ReadyAsync()
    {
        Answer(Gen2);
        var session = Session();
        var ready = session.InitializeAsync(Ct);
        await _clock.PassAsync(Settle);
        await ready;
        return session;
    }

    [Fact]
    public async Task Request_IsAnsweredByItsOwnReplyOnly()
    {
        await using var session = await ReadyAsync();
        var seen = new List<string>();
        session.MessageReceived += m => { lock (seen) seen.Add(m.ToString()); };
        _device.Script = (device, _) =>
        {
            device.Send(FrameType.ControlTable2, 0x67, 0x17, 0x02); // right bytes, wrong table
            device.Send(FrameType.ControlTable1, 0x69, 0x17, 0x03); // a notification
            device.Send(FrameType.ControlTable1, 0x67, 0x17, 0x04); // the reply
        };
        var reply = await session.RequestAsync(ControlTable.Table1, [0x66, 0x17],
            m => m.Table == ControlTable.Table1 && m.Id == 0x67, cancellationToken: Ct);

        Assert.Equal("T1 671704", reply!.ToString());
        Assert.Equal(["T2 671702", "T1 691703", "T1 671704"], seen); // subscribers still see everything
    }

    [Fact]
    public async Task Request_WithoutAReply_ReturnsNullAfterItsTimeout()
    {
        await using var session = await ReadyAsync();
        var request = session.RequestAsync(ControlTable.Table1, [0x66, 0x17], _ => false, TimeSpan.FromSeconds(4), Ct);
        await _clock.PassAsync(TimeSpan.FromSeconds(4));
        Assert.Null(await request);
        await _clock.IdleAsync();
    }

    [Fact]
    public async Task Request_NeverAcknowledged_ReturnsNull()
    {
        await using var session = await ReadyAsync();
        _device.Acknowledges = false;
        var request = session.RequestAsync(ControlTable.Table1, [0x66, 0x17], _ => true, cancellationToken: Ct);
        for (int i = 0; i < FrameLink.MaxAttempts; i++) await _clock.PassAsync(FrameLink.DefaultAckTimeout);
        Assert.Null(await request);
    }

    [Fact]
    public async Task UnknownMessagesAndFrameTypes_AreHarmless()
    {
        await using var session = await ReadyAsync();
        var seen = new List<string>();
        session.MessageReceived += m => { lock (seen) seen.Add(m.ToString()); };
        _device.Send(FrameType.Common, 1, 2, 3);
        _device.Send(0x55, 1);
        _device.Send(FrameType.ControlTable1);           // empty
        _device.Send(FrameType.ControlTable1, 0xEE);     // one byte, unknown
        _device.Send(FrameType.ControlTable2, 0xF9, 0x7F, 0x01);
        await Eventually.TrueAsync(() => { lock (seen) return seen.Count == 2; });
        Assert.Equal(["T1 EE", "T2 F97F01"], seen);
        Assert.True(session.IsOpen);
    }

    [Fact]
    public async Task ClosedByTheDevice_IsReported()
    {
        await using var session = await ReadyAsync();
        var closed = new TaskCompletionSource();
        session.Closed += closed.SetResult;
        _device.Close();
        await closed.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(SessionState.NoLink, session.State);
        Assert.False(await session.SendAsync(ControlTable.Table1, [0x66, 0x17], Ct));
    }
}
