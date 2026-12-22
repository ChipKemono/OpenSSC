using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.AppTests.SoundConnect;

/// <summary>
/// A session with nothing behind it: it keeps every message a card sends, as text such as
/// "T1 F80101", and answers requests only with what the test delivers.
/// </summary>
internal sealed class RecordingChannel(ProtocolGeneration generation, CapabilitySet capabilities, TimeProvider time) : IDeviceChannel
{
    private readonly List<string> _sent = [];
    private readonly List<(Func<ProtocolMessage, bool> IsReply, TaskCompletionSource<ProtocolMessage> Reply)> _waiting = [];

    public ProtocolGeneration Generation => generation;
    public CapabilitySet Capabilities => capabilities;

    /// <summary>False makes every send fail, as when the device never acknowledges.</summary>
    public bool Acknowledges { get; set; } = true;

    public IReadOnlyList<string> Sent => _sent;

    /// <summary>What has been sent since the last call.</summary>
    public string[] TakeSent()
    {
        var sent = _sent.ToArray();
        _sent.Clear();
        return sent;
    }

    /// <summary>Completes the requests that were waiting for this message.</summary>
    public void Deliver(ProtocolMessage message)
    {
        foreach (var request in _waiting.Where(w => w.IsReply(message)).ToArray()) request.Reply.TrySetResult(message);
    }

    public Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default)
    {
        _sent.Add(new ProtocolMessage(table, payload).ToString());
        return Task.FromResult(Acknowledges);
    }

    public async Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        var request = (IsReply: isReply, Reply: new TaskCompletionSource<ProtocolMessage>());
        _waiting.Add(request);
        await SendAsync(table, payload, cancellationToken);
        try { return await request.Reply.Task.WaitAsync(timeout ?? TimeSpan.FromSeconds(2.5), time, cancellationToken); }
        catch (TimeoutException) { return null; }
        finally { _waiting.Remove(request); }
    }
}
