namespace OpenSSC.Core.Sessions;

/// <summary>The settings protocol a device speaks on its control channel.</summary>
public enum ControlProtocol
{
    /// <summary>The Sound Connect protocol (frame types 0x0C and 0x0E), handled by <see cref="DeviceSession"/>.</summary>
    SoundConnect,
    /// <summary>The original Music Centre protocol (frame type 0x00).</summary>
    MusicCentreTandem,
    /// <summary>The later Music Centre protocol (frame type 0x02).</summary>
    MusicCentreMc1,
}

/// <summary>
/// One session on an open control channel, whatever the protocol. <see cref="Devices.DeviceConnection"/>
/// opens, watches and closes sessions through this interface.
/// </summary>
public interface IDeviceSession : IAsyncDisposable
{
    string Tag { get; }
    SessionState State { get; }
    DeviceIdentity Identity { get; }
    bool IsOpen { get; }

    /// <summary>The control channel closed. Raised once, on a background thread.</summary>
    event Action? Closed;

    /// <summary>Runs the handshake. Throws <see cref="SessionException"/> if the device never answers.</summary>
    Task InitializeAsync(CancellationToken cancellationToken);

    Task CloseAsync();

    /// <summary>Why the session closed, for the user, when it knows. Otherwise null.</summary>
    string? CloseReason => null;
}
