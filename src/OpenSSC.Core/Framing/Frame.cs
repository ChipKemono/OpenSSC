namespace OpenSSC.Core.Framing;

/// <summary>One decoded frame: type, alternating sequence bit and unescaped payload.</summary>
public readonly record struct Frame(byte Type, byte Sequence, byte[] Payload)
{
    public override string ToString() =>
        $"type=0x{Type:X2} seq={Sequence} payload=[{Convert.ToHexString(Payload)}]";
}
