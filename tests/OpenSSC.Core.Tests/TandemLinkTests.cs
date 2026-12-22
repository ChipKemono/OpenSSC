using System.Threading.Channels;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Link;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Tests;

public class TandemLinkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A transport the test answers by hand.</summary>
    private sealed class Wire : IByteTransport
    {
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
        public Channel<byte[]> Written { get; } = Channel.CreateUnbounded<byte[]>();

        public void Acknowledge(byte sequence) => _incoming.Writer.TryWrite(FrameEncoder.EncodeAck(sequence));

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            var bytes = await _incoming.Reader.ReadAsync(cancellationToken);
            bytes.CopyTo(buffer);
            return bytes.Length;
        }

        public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            Written.Writer.TryWrite(data.ToArray());
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [Fact]
    public async Task LateAcknowledgementOfTheLastFrame_DoesNotAnswerTheNextOne()
    {
        var wire = new Wire();
        await using var link = new FrameLink(wire, "test", TimeSpan.FromSeconds(2));
        link.Start();

        var first = link.SendAsync(FrameType.Generic, [1], Ct);
        await wire.Written.Reader.ReadAsync(Ct);
        wire.Acknowledge(1);
        Assert.True(await first);

        var second = link.SendAsync(FrameType.Generic, [2], Ct);
        await wire.Written.Reader.ReadAsync(Ct);
        wire.Acknowledge(1); // the first frame's, again
        await Task.Delay(100, Ct);
        Assert.False(second.IsCompleted);

        wire.Acknowledge(0);
        Assert.True(await second);
    }

    [Theory]
    [InlineData(FrameType.Generic, 10)]
    [InlineData(FrameType.ControlTable1, 3)]
    public async Task UnansweredFrame_IsResent(byte type, int attempts)
    {
        var wire = new Wire();
        await using var link = new FrameLink(wire, "test", TimeSpan.FromMilliseconds(20));
        link.Start();
        Assert.False(await link.SendAsync(type, [1], Ct));
        Assert.Equal(attempts, wire.Written.Reader.Count);
    }
}
