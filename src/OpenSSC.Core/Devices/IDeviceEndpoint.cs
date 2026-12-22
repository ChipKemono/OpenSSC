using OpenSSC.Core.Catalog;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Devices;

/// <summary>
/// A paired device that OpenSSC can talk to. The Windows implementation wraps a Bluetooth device;
/// the simulator implements it for tests and demo mode.
/// </summary>
public interface IDeviceEndpoint
{
    /// <summary>Stable identifier (the Windows device ID for real devices).</summary>
    string Id { get; }

    /// <summary>The Bluetooth name, for example "WH-1000XM5".</summary>
    string Name { get; }

    /// <summary>The catalogue entry the name matched, if any.</summary>
    ModelInfo? Model { get; }

    /// <summary>The device's Bluetooth address as "XX:XX:XX:XX:XX:XX", when known.</summary>
    string? Address { get; }

    /// <summary>True while the device's Bluetooth link to this PC is up (it may still be streaming without a control channel).</summary>
    bool IsConnected { get; }

    /// <summary>Raised on any thread when <see cref="IsConnected"/> changes.</summary>
    event EventHandler? ConnectionChanged;

    /// <summary>
    /// Raised on any thread when the device has opened a control channel itself.
    /// <see cref="OpenControlTransportAsync"/> then returns that one.
    /// </summary>
    event EventHandler? ChannelOffered;

    /// <summary>Raised on any thread when <see cref="Name"/> changes.</summary>
    event EventHandler? NameChanged;

    /// <summary>
    /// Opens the control channel (RFCOMM or GATT). Throws if the device refuses, and
    /// <see cref="ControlServiceNotFoundException"/> if it has none.
    /// </summary>
    Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken);
}

/// <summary>An open control channel and what was learned while opening it.</summary>
/// <param name="Generation">The generation implied by the service that was found, if any.</param>
/// <param name="Description">Short text for the device information panel, e.g. "RFCOMM channel 9".</param>
public sealed record OpenedTransport(IByteTransport Transport, TransportKind Kind, ProtocolGeneration? Generation, string Description)
{
    /// <summary>The protocol behind the service that was opened.</summary>
    public ControlProtocol Protocol { get; init; } = ControlProtocol.SoundConnect;
}
