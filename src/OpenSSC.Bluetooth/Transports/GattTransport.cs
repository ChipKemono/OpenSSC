using System.Threading.Channels;
using OpenSSC.Core.Transport;

namespace OpenSSC.Bluetooth.Transports;

/// <summary>
/// The control channel over Bluetooth LE, through a Sony GATT control service (spec §2.1 and §6.2).
/// Frames are written to the host-to-device characteristic in chunks no larger than the writable
/// value length, and arrive as notifications on the device-to-host characteristic.
/// <para>
/// Follows the session set-up states G1 to G6 recorded from the official app. This path is a
/// fallback for devices without an RFCOMM control service and has not been verified on hardware.
/// </para>
/// </summary>
public sealed partial class GattTransport : IByteTransport
{
    private const int DefaultChunk = 20;
    private const string IncompleteService = "The device's settings service over Bluetooth LE isn't one OpenSSC knows.";

    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private byte[] _pending = [];
    private int _disposed;

    /// <summary>The width and byte order of the writable length are not documented; accept whichever reading is plausible.</summary>
    private static int? PlausibleLength(byte[] value)
    {
        int[] candidates = value.Length switch
        {
            1 => [value[0]],
            >= 2 => [value[0] | (value[1] << 8), (value[0] << 8) | value[1]],
            _ => [],
        };
        return candidates.Where(v => v is >= DefaultChunk and <= 512).Cast<int?>().FirstOrDefault();
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (_pending.Length == 0)
        {
            try { _pending = await _incoming.Reader.ReadAsync(cancellationToken).ConfigureAwait(false); }
            catch (ChannelClosedException) { return 0; }
        }
        int n = Math.Min(buffer.Length, _pending.Length);
        _pending.AsSpan(0, n).CopyTo(buffer.Span);
        _pending = _pending[n..];
        return n;
    }
}
