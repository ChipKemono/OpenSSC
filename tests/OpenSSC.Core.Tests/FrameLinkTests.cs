using OpenSSC.Core.Framing;
using OpenSSC.Core.Link;

namespace OpenSSC.Core.Tests;

/// <summary>Acknowledgements, sequence bits, resending and closing (spec §4.1 and §6.3), on a manual clock.</summary>
public class FrameLinkTests
{
    private const byte T1 = FrameType.ControlTable1, Unacknowledged = 0x1C;
    private static readonly TimeSpan AckTimeout = FrameLink.DefaultAckTimeout;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ManualClock _clock = new();
    private readonly ScriptedTransport _device = new();

    private FrameLink Start(ScriptedTransport? device = null)
    {
        var link = new FrameLink(device ?? _device, "test", time: _clock);
        link.Start();
        return link;
    }

    private static string Show(IEnumerable<Frame> frames) =>
        string.Join(" ", frames.Select(f => $"{f.Sequence}:{Convert.ToHexString(f.Payload)}"));

    // ------------------------------------------------------------------ sending

    [Fact]
    public async Task SequenceBit_AlternatesWithEachAcknowledgement()
    {
        await using var link = Start();
        foreach (byte n in new byte[] { 1, 2, 3 }) Assert.True(await link.SendAsync(T1, [n], Ct));
        Assert.Equal("0:01 1:02 0:03", Show(_device.Frames));
        Assert.True(link.IsSynchronised);
    }

    [Fact]
    public async Task LostAcknowledgement_SendsTheSameFrameAgain()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        var sending = link.SendAsync(T1, [0xAA], Ct);

        await _device.NextFrameAsync();
        await _clock.PassAsync(AckTimeout);
        await _device.NextFrameAsync();
        _device.Acknowledge(1);

        Assert.True(await sending);
        Assert.Equal("0:AA 0:AA", Show(_device.Frames));
    }

    [Theory]
    [InlineData(T1, 3)]
    [InlineData(FrameType.ControlTable2, 3)]
    [InlineData(FrameType.Generic, 10)]
    [InlineData(FrameType.SpeakerTable1, 10)]
    public async Task NoAcknowledgement_GivesUpAfterTheLastAttempt(byte type, int attempts)
    {
        _device.Acknowledges = false;
        await using var link = Start();
        var sending = link.SendAsync(type, [0xAA], Ct);
        for (int i = 0; i < attempts; i++) await _clock.PassAsync(AckTimeout);

        Assert.False(await sending);
        Assert.Equal(attempts, _device.Frames.Count);
        Assert.True(link.IsOpen);
        Assert.False(link.IsSynchronised);
    }

    [Fact]
    public async Task AcknowledgementOfAnEarlierFrame_IsIgnored()
    {
        await using var link = Start();
        Assert.True(await link.SendAsync(T1, [1], Ct)); // answered with bit 1

        _device.Acknowledges = false;
        var second = link.SendAsync(T1, [2], Ct);
        await _device.NextFrameAsync();
        await _device.NextFrameAsync();
        _device.Acknowledge(1);          // the first frame's, again
        _device.Send(T1, 0x99);          // arrives after it, so the link has seen both
        await Eventually.TrueAsync(() => _device.Acknowledgements.Count == 1);
        Assert.False(second.IsCompleted);

        _device.Acknowledge(0);
        Assert.True(await second);
    }

    [Fact]
    public async Task ConcurrentSends_WaitForEachOther()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        var sends = Enumerable.Range(1, 5).Select(n => link.SendAsync(T1, [(byte)n], Ct)).ToArray();
        for (int n = 0; n < sends.Length; n++)
        {
            var frame = await _device.NextFrameAsync();
            Assert.Equal(n + 1, _device.Frames.Count); // never two unanswered frames on the wire
            _device.Acknowledge((byte)(frame.Sequence ^ 1));
        }
        Assert.All(await Task.WhenAll(sends), Assert.True);
        Assert.Equal([0, 1, 0, 1, 0], _device.Frames.Select(f => (int)f.Sequence));
    }

    [Fact]
    public async Task UnacknowledgedType_ReturnsAtOnce()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        Assert.True(await link.SendAsync(Unacknowledged, [1], Ct));
        await _clock.IdleAsync();
    }

    [Fact]
    public async Task Cancelling_StopsTheWaitButKeepsTheOrder()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        using var cancel = new CancellationTokenSource();
        var first = link.SendAsync(T1, [1], cancel.Token);
        await _device.NextFrameAsync();
        cancel.Cancel();
        Assert.False(await first);

        // The device may have accepted the first frame, so the second waits for its acknowledgement
        // and then carries the other sequence bit. Otherwise the device could take it for a resend.
        var second = link.SendAsync(T1, [2], Ct);
        _device.Acknowledge(1);
        await _device.NextFrameAsync();
        _device.Acknowledge(0);
        Assert.True(await second);
        Assert.Equal("0:01 1:02", Show(_device.Frames));
    }

    [Fact]
    public async Task CancelledWhileWaitingItsTurn_IsNeverSent()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        var first = link.SendAsync(T1, [1], Ct);
        await _device.NextFrameAsync();
        using var cancel = new CancellationTokenSource();
        var second = link.SendAsync(T1, [2], cancel.Token);
        cancel.Cancel();
        Assert.False(await second);
        _device.Acknowledge(1);
        Assert.True(await first);
        Assert.Equal("0:01", Show(_device.Frames));
    }

    [Fact]
    public async Task DeviceThatStopsAnswering_IsLetGoAfterTwoFrames()
    {
        await using var link = Start();
        Assert.True(await link.SendAsync(T1, [1], Ct));
        _device.Acknowledges = false;
        for (int frame = 0; frame < FrameLink.UnansweredLimit; frame++)
        {
            Assert.True(link.IsOpen);
            var sending = link.SendAsync(T1, [2], Ct);
            for (int i = 0; i < FrameLink.MaxAttempts; i++) await _clock.PassAsync(AckTimeout);
            Assert.False(await sending);
        }
        await _device.Disposed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.True(link.HasStoppedAnswering);
    }

    [Fact]
    public async Task DeviceThatOnlyIgnoresSomeFrames_StaysConnected()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        for (int frame = 0; frame < 4; frame++)
        {
            var sending = link.SendAsync(T1, [1], Ct);
            await _clock.PassAsync(AckTimeout);
            _device.Send(T1, 0x69, (byte)frame); // it still talks to us
            await Eventually.TrueAsync(() => _device.Acknowledgements.Count == frame + 1);
            for (int i = 1; i < FrameLink.MaxAttempts; i++) await _clock.PassAsync(AckTimeout);
            Assert.False(await sending);
        }
        Assert.True(link.IsOpen);
    }

    [Fact]
    public async Task WriteThatHangs_ClosesTheLink()
    {
        _device.WriteGate = new TaskCompletionSource().Task;
        await using var link = Start();
        var sending = link.SendAsync(T1, [1], Ct);
        await _clock.PassAsync(TimeSpan.FromSeconds(10));
        Assert.False(await sending);
        await _device.Disposed.WaitAsync(TimeSpan.FromSeconds(5), Ct);
    }

    [Fact]
    public async Task FailedWrite_ClosesTheLink()
    {
        _device.WriteFailure = new IOException("gone");
        await using var link = Start();
        int closed = 0;
        link.Closed += () => closed++;

        Assert.False(await link.SendAsync(T1, [1], Ct));
        await _device.Disposed;
        Assert.False(link.IsOpen);
        Assert.False(await link.SendAsync(T1, [2], Ct));
        await Eventually.TrueAsync(() => closed == 1);
    }

    // ------------------------------------------------------------------ receiving

    [Fact]
    public async Task ReceivedFrame_IsAcknowledgedWithTheOppositeBit()
    {
        var received = new List<Frame>();
        await using var link = new FrameLink(_device, "test", time: _clock);
        link.FrameReceived += received.Add;
        link.Start();

        _device.Send(T1, 0x10);
        _device.Send(T1, 0x20);
        await Eventually.TrueAsync(() => received.Count == 2);

        Assert.Equal([1, 0], _device.Acknowledgements.Select(a => (int)a.Sequence));
    }

    [Fact]
    public async Task RepeatedFrame_IsAcknowledgedButDeliveredOnce()
    {
        var received = new List<Frame>();
        await using var link = new FrameLink(_device, "test", time: _clock);
        link.FrameReceived += received.Add;
        link.Start();

        byte[] frame = FrameEncoder.Encode(T1, 0, [0x10]);
        _device.Deliver([.. frame, .. frame]);                     // our acknowledgement got lost
        _device.Deliver(FrameEncoder.Encode(T1, 1, [0x10]));       // the same content as a new message
        await Eventually.TrueAsync(() => _device.Acknowledgements.Count == 3);
        await Eventually.TrueAsync(() => received.Count == 2);

        Assert.Equal("0:10 1:10", Show(received));
    }

    [Fact]
    public async Task RepeatedFrame_ThatStartsOver_IsDeliveredAgain()
    {
        var received = new List<Frame>();
        await using var link = new FrameLink(_device, "test", time: _clock) { NeverDuplicate = f => f.Payload[0] == 0x00 };
        link.FrameReceived += received.Add;
        link.Start();
        byte[] frame = FrameEncoder.Encode(FrameType.Generic, 0, [0x00, 0x50]);
        _device.Deliver([.. frame, .. frame]);
        await Eventually.TrueAsync(() => received.Count == 2);
    }

    [Fact]
    public async Task FailingHandler_DoesNotStopTheLink()
    {
        var received = new List<byte>();
        await using var link = new FrameLink(_device, "test", time: _clock);
        link.FrameReceived += f =>
        {
            if (f.Payload[0] == 1) throw new InvalidOperationException("handler bug");
            received.Add(f.Payload[0]);
        };
        link.Start();
        _device.Send(T1, 1);
        _device.Send(T1, 2);
        await Eventually.TrueAsync(() => received.Count == 1);
        Assert.True(link.IsOpen);
    }

    // ------------------------------------------------------------------ closing

    [Fact]
    public async Task ChannelClosedByTheDevice_FailsTheWaitingSendAndIsReportedOnce()
    {
        _device.Acknowledges = false;
        await using var link = Start();
        int closed = 0;
        link.Closed += () => Interlocked.Increment(ref closed);
        var sending = link.SendAsync(T1, [1], Ct);
        await _device.NextFrameAsync();

        _device.Close();

        Assert.False(await sending);
        await _device.Disposed;
        await link.CloseAsync();
        await Eventually.TrueAsync(() => closed == 1);
        await _clock.IdleAsync();
    }

    [Fact]
    public async Task BrokenChannel_ClosesTheLink()
    {
        await using var link = Start();
        _device.Break(new IOException("The device is out of range."));
        await _device.Disposed;
        Assert.False(link.IsOpen);
    }

    [Fact]
    public async Task ClosingDuringAHeldWrite_LetsGo()
    {
        _device.WriteGate = new TaskCompletionSource().Task; // Windows never completes the write
        await using var link = Start();
        var sending = link.SendAsync(T1, [1], Ct);
        await link.CloseAsync();
        Assert.False(await sending.WaitAsync(TimeSpan.FromSeconds(5), Ct));
    }
}
