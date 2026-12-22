using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;

namespace OpenSSC.Core.Sessions;

/// <summary>
/// What a feature needs from an operational session: the device's generation and capabilities,
/// and a way to send messages. <see cref="DeviceSession"/> implements it; tests can fake it.
/// </summary>
public interface IDeviceChannel
{
    ProtocolGeneration Generation { get; }

    CapabilitySet Capabilities { get; }

    /// <summary>Sends a message and waits for the frame-layer acknowledgement.</summary>
    Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a message and waits for the first incoming message that <paramref name="isReply"/>
    /// accepts. Returns null on time-out. The reply is still delivered to normal subscribers.
    /// </summary>
    Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default);
}
