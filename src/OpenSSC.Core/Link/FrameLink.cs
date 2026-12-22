using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Link;

/// <summary>
/// The frame layer over a byte transport (spec §4.1 and §6.3): encodes and decodes frames,
/// acknowledges incoming frames, and runs the alternating sequence-bit scheme for outgoing ones.
/// At most one acknowledged frame is outstanding at a time; a frame without an acknowledgement
/// is resent with the same sequence bit.
/// <para>Events are raised on a background thread. Callers marshal to their own thread.</para>
/// </summary>
public sealed class FrameLink : IAsyncDisposable
{
    public static readonly TimeSpan DefaultAckTimeout = TimeSpan.FromMilliseconds(1200);
    public const int MaxAttempts = 3;

    /// <summary>Music Centre devices can be busy for seconds; their own app tries this often.</summary>
    public const int MaxMusicCentreAttempts = 10;

    private readonly IByteTransport _transport;
    private readonly string _tag;
    private readonly TimeSpan _ackTimeout;
    private readonly TimeProvider _time;
    private readonly SemaphoreSlim _sendGate = new(1, 1);   // one outstanding acknowledged frame
    private readonly SemaphoreSlim _writeGate = new(1, 1);  // serialises raw writes (data and acks)
    private readonly CancellationTokenSource _cts = new();
    private readonly FrameDecoder _decoder = new();
    private TaskCompletionSource<byte>? _pendingAck;
    private byte _txSequence;
    private Frame? _lastReceived;
    private int _started;
    private int _closed;

    public FrameLink(IByteTransport transport, string tag, TimeSpan? ackTimeout = null, TimeProvider? time = null)
    {
        _transport = transport;
        _tag = tag;
        _ackTimeout = ackTimeout ?? DefaultAckTimeout;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>A data frame arrived (acknowledgements and resent duplicates are filtered out).</summary>
    public event Action<Frame>? FrameReceived;

    /// <summary>The transport closed or failed. Raised once.</summary>
    public event Action? Closed;

    /// <summary>
    /// Picks out frames to deliver even when they repeat the previous one exactly. Some devices start
    /// over by sending their opening message again, which would otherwise look like a resend.
    /// </summary>
    public Func<Frame, bool>? NeverDuplicate { get; init; }

    public bool IsOpen => Volatile.Read(ref _closed) == 0;

    /// <summary>True once at least one of our frames has been acknowledged (session state C).</summary>
    public bool IsSynchronised { get; private set; }

    /// <summary>Starts reading. Call after subscribing to the events.</summary>
    public void Start()
    {
        if (Interlocked.Exchange(ref _started, 1) == 0)
            _ = Task.Run(ReadLoopAsync);
    }

    /// <summary>
    /// Sends one frame. For frame types that need it, waits for the acknowledgement and resends up
    /// to <see cref="MaxAttempts"/> (or <see cref="MaxMusicCentreAttempts"/>) times. Returns false if the frame was never acknowledged.
    /// </summary>
    public async Task<bool> SendAsync(byte frameType, byte[] payload, CancellationToken cancellationToken = default)
    {
        if (!IsOpen) return false;
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, cancellationToken);
        var ct = linked.Token;

        if (!FrameType.NeedsAck(frameType))
        {
            try
            {
                await WriteRawAsync(FrameEncoder.Encode(frameType, _txSequence, payload), ct).ConfigureAwait(false);
                return true;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                Log.Warn($"[{_tag}] write failed: {ex.Message}");
                _ = CloseAsync();
                return false;
            }
            catch (OperationCanceledException) { return false; }
        }

        try
        {
            await _sendGate.WaitAsync(ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { return false; }

        try
        {
            int attempts = FrameType.PayloadTable(frameType) is FrameType.Generic or FrameType.SpeakerTable1
                ? MaxMusicCentreAttempts : MaxAttempts;
            for (int attempt = 1; attempt <= attempts && IsOpen; attempt++)
            {
                var ack = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
                _pendingAck = ack;
                Log.Trace($"[{_tag}] TX {FrameTypeName(frameType)} seq={_txSequence} {Convert.ToHexString(payload)}");
                await WriteRawAsync(FrameEncoder.Encode(frameType, _txSequence, payload), ct).ConfigureAwait(false);

                try
                {
                    // The next new frame carries the sequence bit taken from this acknowledgement.
                    _txSequence = await ack.Task.WaitAsync(_ackTimeout, _time, ct).ConfigureAwait(false);
                    IsSynchronised = true;
                    return true;
                }
                catch (TimeoutException)
                {
                    Log.Warn($"[{_tag}] no acknowledgement for {Convert.ToHexString(payload)} (attempt {attempt})");
                }
            }
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Log.Error($"[{_tag}] send failed", ex);
            _ = CloseAsync();
            return false;
        }
        finally
        {
            _pendingAck = null;
            _sendGate.Release();
        }
    }

    private async Task WriteRawAsync(byte[] bytes, CancellationToken ct)
    {
        await _writeGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _transport.WriteAsync(bytes, ct).ConfigureAwait(false);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[2048];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int read = await _transport.ReadAsync(buffer, _cts.Token).ConfigureAwait(false);
                if (read <= 0) break; // the device closed the channel
                // Until a first frame decodes, keep the raw bytes: a device that talks some other way
                // would otherwise leave no trace.
                if (_lastReceived is null && !IsSynchronised)
                    Log.Trace($"[{_tag}] RX bytes {Convert.ToHexString(buffer, 0, read)}");
                int malformed = _decoder.MalformedFrames;
                foreach (var frame in _decoder.Feed(buffer.AsSpan(0, read)))
                    await HandleFrameAsync(frame).ConfigureAwait(false);
                if (_decoder.MalformedFrames != malformed)
                    Log.Warn($"[{_tag}] dropped {_decoder.MalformedFrames - malformed} damaged frame(s), {_decoder.MalformedFrames} on this connection");
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            if (IsOpen) Log.Warn($"[{_tag}] read loop ended: {ex.Message}");
        }
        await CloseAsync().ConfigureAwait(false);
    }

    private async Task HandleFrameAsync(Frame frame)
    {
        if (frame.Type == FrameType.Ack)
        {
            // An acknowledgement carrying our own sequence bit belongs to the frame before (a resend
            // was answered twice). Taking it would put every later frame one acknowledgement behind.
            Log.Trace($"[{_tag}] RX ack seq={frame.Sequence}");
            if (frame.Sequence != _txSequence) _pendingAck?.TrySetResult(frame.Sequence);
            return;
        }

        if (FrameType.NeedsAck(frame.Type))
        {
            // The acknowledgement carries the opposite sequence bit.
            try { await WriteRawAsync(FrameEncoder.EncodeAck((byte)(frame.Sequence ^ 1)), _cts.Token).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException) { Log.Warn($"[{_tag}] ack write failed: {ex.Message}"); }
            catch (OperationCanceledException) { return; }

            // Same sequence bit and bytes again means our acknowledgement was lost: don't dispatch twice.
            if (_lastReceived is { } last && last.Sequence == frame.Sequence && last.Type == frame.Type &&
                last.Payload.AsSpan().SequenceEqual(frame.Payload) && NeverDuplicate?.Invoke(frame) != true)
                return;
            _lastReceived = frame;
        }

        Log.Trace($"[{_tag}] RX {FrameTypeName(frame.Type)} seq={frame.Sequence} {Convert.ToHexString(frame.Payload)}");
        if (frame.Payload.Length == 0) return;
        try { FrameReceived?.Invoke(frame); }
        catch (Exception ex) { Log.Error($"[{_tag}] handler failed for {frame}", ex); }
    }

    public async Task CloseAsync()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0) return;
        Log.Info($"[{_tag}] control channel closed");
        try { _cts.Cancel(); } catch { /* already disposed */ }
        _pendingAck?.TrySetCanceled();
        try { await _transport.DisposeAsync().ConfigureAwait(false); } catch { /* best effort */ }
        Closed?.Invoke();
    }

    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    private static string FrameTypeName(byte type) => FrameType.PayloadTable(type) switch
    {
        FrameType.ControlTable1 => "T1",
        FrameType.ControlTable2 => "T2",
        FrameType.Generic => "Tandem",
        FrameType.SpeakerTable1 => "MC1",
        _ => $"0x{type:X2}",
    };
}
