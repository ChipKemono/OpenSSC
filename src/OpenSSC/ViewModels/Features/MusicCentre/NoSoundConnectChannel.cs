using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.ViewModels.Features.MusicCentre;

/// <summary>
/// The Sound Connect channel of a device that doesn't speak Sound Connect. It declares no
/// capabilities and sends nothing; Music Centre cards write through their own session.
/// </summary>
internal sealed class NoSoundConnectChannel : IDeviceChannel
{
    public static readonly NoSoundConnectChannel Instance = new();

    public ProtocolGeneration Generation => ProtocolGeneration.Gen1;
    public CapabilitySet Capabilities { get; } = new([], true);

    public Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default) => Task.FromResult(false);

    public Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default) => Task.FromResult<ProtocolMessage?>(null);
}
