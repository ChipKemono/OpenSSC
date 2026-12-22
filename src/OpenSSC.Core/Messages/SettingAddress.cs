namespace OpenSSC.Core.Messages;

/// <summary>
/// Where a setting lives: control table, function-group base ID and sub-function selector.
/// Every message about the setting is <c>[group + operation, subFunction, fields…]</c>, so this one
/// value is enough to build queries and sets and to recognise replies and notifications.
/// </summary>
public readonly record struct SettingAddress(ControlTable Table, byte Group, byte SubFunction)
{
    public byte IdOf(Operation operation) => (byte)(Group + (byte)operation);

    /// <summary>Builds <c>[group + operation, subFunction, fields…]</c>.</summary>
    public byte[] Build(Operation operation, params ReadOnlySpan<byte> fields)
    {
        var payload = new byte[2 + fields.Length];
        payload[0] = IdOf(operation);
        payload[1] = SubFunction;
        fields.CopyTo(payload.AsSpan(2));
        return payload;
    }

    /// <summary>True when the message is for this setting and is one of the given operations.</summary>
    public bool Matches(ProtocolMessage message, params ReadOnlySpan<Operation> operations)
    {
        if (message.Table != Table || message.SubFunction != SubFunction) return false;
        foreach (var operation in operations)
            if (message.Id == IdOf(operation)) return true;
        return false;
    }

    public bool IsCapability(ProtocolMessage m) => Matches(m, Operation.CapabilityReply);
    public bool IsStatus(ProtocolMessage m) => Matches(m, Operation.StatusReply, Operation.StatusNotify);
    public bool IsParameter(ProtocolMessage m) => Matches(m, Operation.ParameterReply, Operation.ParameterNotify);
    public bool IsExtended(ProtocolMessage m) => Matches(m, Operation.ExtendedReply, Operation.ExtendedNotify);

    /// <summary>True for an unsolicited change (the device's own buttons, or the result of our set).</summary>
    public bool IsNotification(ProtocolMessage m) =>
        Matches(m, Operation.StatusNotify, Operation.ParameterNotify, Operation.ExtendedNotify);

    /// <summary>
    /// Turns a received reply or notification into the matching set message, keeping every field.
    /// Writing back exactly what the device reported, with only the changed bytes edited, preserves
    /// fields whose meaning is not documented.
    /// </summary>
    public byte[] ToSet(ProtocolMessage received)
    {
        var payload = (byte[])received.Payload.Clone();
        int op = received.Id - Group;
        payload[0] = op switch
        {
            >= (int)Operation.ExtendedQuery => IdOf(Operation.ExtendedSet),
            >= (int)Operation.ParameterQuery => IdOf(Operation.ParameterSet),
            _ => IdOf(Operation.StatusSet),
        };
        return payload;
    }

    public override string ToString() =>
        $"{(Table == ControlTable.Table1 ? "T1" : "T2")} group 0x{Group:X2} sub 0x{SubFunction:X2}";
}
