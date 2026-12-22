namespace OpenSSC.Core.Framing;

/// <summary>
/// Incremental frame decoder: feed it bytes as they arrive (frames may be split across, or
/// combined within, RFCOMM packets and GATT notifications) and it returns complete frames.
/// </summary>
public sealed class FrameDecoder
{
    /// <summary>
    /// Far more than any real message; the largest is an MC1 device's whole settings tree. Without a
    /// limit, a stream that lost its end marker would be collected for as long as it lasts.
    /// </summary>
    public const int MaxBodyLength = 1024 * 1024;

    private readonly List<byte> _body = new(256);
    private bool _inFrame;
    private bool _escaped;

    /// <summary>Frames dropped because their length or checksum did not add up, or because they never ended.</summary>
    public int MalformedFrames { get; private set; }

    public IReadOnlyList<Frame> Feed(ReadOnlySpan<byte> data)
    {
        List<Frame>? frames = null;
        foreach (var b in data)
        {
            if (b == FrameEncoder.StartMarker)
            {
                _inFrame = true;
                _escaped = false;
                _body.Clear();
                continue;
            }
            if (!_inFrame) continue;

            if (b == FrameEncoder.EndMarker)
            {
                _inFrame = false;
                if (TryDecodeBody(_body.ToArray()) is { } frame) (frames ??= []).Add(frame);
                else MalformedFrames++;
                _body.Clear();
                continue;
            }
            if (b == FrameEncoder.EscapeMarker)
            {
                _escaped = true;
                continue;
            }
            if (_body.Count == MaxBodyLength)
            {
                _inFrame = false;
                MalformedFrames++;
                _body.Clear();
                continue;
            }
            _body.Add(_escaped ? (byte)(b | FrameEncoder.EscapeMask) : b);
            _escaped = false;
        }
        return frames ?? (IReadOnlyList<Frame>)Array.Empty<Frame>();
    }

    /// <summary>Decodes an unescaped frame body (the bytes between the markers).</summary>
    public static Frame? TryDecodeBody(ReadOnlySpan<byte> body)
    {
        if (body.Length < 7) return null;
        long length = ((long)body[2] << 24) | ((long)body[3] << 16) | ((long)body[4] << 8) | body[5];
        // Some Tandem devices (seen on an HT-MT300) declare one byte more than they send. The
        // checksum still has to hold.
        bool overstated = body[0] == FrameType.Generic && body.Length == 6 + length;
        if (body.Length != 6 + length + 1 && !overstated) return null;
        if (FrameEncoder.Checksum(body[..^1]) != body[^1]) return null;
        return new Frame(body[0], body[1], body[6..^1].ToArray());
    }
}
