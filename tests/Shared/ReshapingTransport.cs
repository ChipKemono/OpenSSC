using OpenSSC.Core.Transport;

namespace OpenSSC.Testing;

/// <summary>
/// Puts a real transport's incoming bytes through what a radio link can do to them: hands them over
/// in small pieces, and puts noise between the reads.
/// </summary>
/// <param name="pieceSize">The most bytes one read returns.</param>
/// <param name="noise">Bytes to insert before each block the inner transport delivers. Must not hold a start marker.</param>
public sealed class ReshapingTransport(IByteTransport inner, int pieceSize, byte[]? noise = null) : IByteTransport
{
    private byte[] _pending = [];

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        if (_pending.Length == 0)
        {
            var block = new byte[4096];
            int read = await inner.ReadAsync(block, cancellationToken).ConfigureAwait(false);
            if (read == 0) return 0;
            _pending = [.. noise ?? [], .. block.AsSpan(0, read)];
        }
        int n = Math.Min(Math.Min(buffer.Length, pieceSize), _pending.Length);
        _pending.AsSpan(0, n).CopyTo(buffer.Span);
        _pending = _pending[n..];
        return n;
    }

    public ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => inner.WriteAsync(data, cancellationToken);

    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
