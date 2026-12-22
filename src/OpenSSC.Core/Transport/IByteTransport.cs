namespace OpenSSC.Core.Transport;

/// <summary>
/// An open, ordered byte stream to a device's control service: an RFCOMM socket, a pair of
/// GATT characteristics, or the in-process simulator. Frames are layered on top by
/// <see cref="Link.FrameLink"/>, so a transport never needs to know about frame boundaries.
/// </summary>
public interface IByteTransport : IAsyncDisposable
{
    /// <summary>Reads at least one byte. Returns 0 once the device has closed the channel.</summary>
    ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken);

    ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken);
}

/// <summary>How the control channel reaches the device.</summary>
public enum TransportKind
{
    /// <summary>Bluetooth Classic RFCOMM (spec §2.1, generation 1 or 2 service UUID).</summary>
    Rfcomm,
    /// <summary>Bluetooth LE, Sony GATT control service (spec §2.1 and §6.2).</summary>
    Gatt,
    /// <summary>The in-process protocol simulator used by tests and demo mode.</summary>
    Simulated,
}
