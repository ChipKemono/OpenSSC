using System.Threading.Channels;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Transport;

namespace OpenSSC.Testing;

/// <summary>
/// The device's end of a control channel, played by the test: it sees every frame the host writes
/// and decides what comes back, when, in what pieces, and when the channel breaks.
/// </summary>
public sealed class ScriptedTransport : IByteTransport
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private readonly Channel<byte[]> _toHost = Channel.CreateUnbounded<byte[]>();
    private readonly Channel<Frame> _fromHost = Channel.CreateUnbounded<Frame>();
    private readonly FrameDecoder _decoder = new();
    private readonly object _gate = new();
    private readonly List<Frame> _frames = [];
    private readonly List<Frame> _acknowledgements = [];
    private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private byte[] _pending = [];
    private byte _sequence;

    /// <summary>Acknowledge data frames as a healthy device does. On by default.</summary>
    public bool Acknowledges { get; set; } = true;

    /// <summary>What the device does with each data frame, after acknowledging it.</summary>
    public Action<ScriptedTransport, Frame>? Script { get; set; }

    /// <summary>When set, every write fails with this.</summary>
    public Exception? WriteFailure { get; set; }

    /// <summary>When set, writes wait for it.</summary>
    public Task? WriteGate { get; set; }

    /// <summary>Every data frame the host has written, resends included.</summary>
    public IReadOnlyList<Frame> Frames { get { lock (_gate) return _frames.ToArray(); } }

    /// <summary>Payloads of <see cref="Frames"/> as hexadecimal text.</summary>
    public IReadOnlyList<string> Payloads => Frames.Select(f => Convert.ToHexString(f.Payload)).ToArray();

    /// <summary>Every acknowledgement the host has written.</summary>
    public IReadOnlyList<Frame> Acknowledgements { get { lock (_gate) return _acknowledgements.ToArray(); } }

    /// <summary>Completes when the host lets go of the channel.</summary>
    public Task Disposed => _disposed.Task;

    /// <summary>The next data frame the host writes, in order.</summary>
    public async Task<Frame> NextFrameAsync() => await _fromHost.Reader.ReadAsync().AsTask().WaitAsync(Patience);

    public void Acknowledge(byte sequence) => Deliver(FrameEncoder.EncodeAck(sequence));

    /// <summary>Sends a frame with the device's own alternating sequence bit.</summary>
    public void Send(byte type, params byte[] payload)
    {
        lock (_gate)
        {
            Deliver(FrameEncoder.Encode(type, _sequence, payload));
            _sequence ^= 1;
        }
    }

    /// <summary>Hands the host these bytes in one read.</summary>
    public void Deliver(byte[] bytes) => _toHost.Writer.TryWrite(bytes);

    /// <summary>The device closes the channel.</summary>
    public void Close() => _toHost.Writer.TryComplete();

    /// <summary>The channel breaks: the next read fails.</summary>
    public void Break(Exception error) => _toHost.Writer.TryComplete(error);

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (_pending.Length == 0)
        {
            try { _pending = await _toHost.Reader.ReadAsync(cancellationToken).ConfigureAwait(false); }
            catch (ChannelClosedException ex) when (ex.InnerException is null) { return 0; }
            catch (ChannelClosedException ex) { throw ex.InnerException!; }
        }
        int n = Math.Min(buffer.Length, _pending.Length);
        _pending.AsSpan(0, n).CopyTo(buffer.Span);
        _pending = _pending[n..];
        return n;
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (WriteGate is { } gate) await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        if (WriteFailure is { } failure) throw failure;
        foreach (var frame in _decoder.Feed(data.Span))
        {
            if (frame.Type == FrameType.Ack)
            {
                lock (_gate) _acknowledgements.Add(frame);
                continue;
            }
            lock (_gate) _frames.Add(frame);
            if (Acknowledges && FrameType.NeedsAck(frame.Type)) Acknowledge((byte)(frame.Sequence ^ 1));
            _fromHost.Writer.TryWrite(frame);
            Script?.Invoke(this, frame);
        }
    }

    /// <summary>Holds up closing the channel until it completes.</summary>
    public Task? CloseGate { get; set; }

    public async ValueTask DisposeAsync()
    {
        _toHost.Writer.TryComplete();
        if (CloseGate is { } gate) await gate.ConfigureAwait(false);
        _disposed.TrySetResult();
    }
}
