using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Capabilities;

/// <summary>
/// One entry of a capability-list reply. <see cref="Detail"/> is the second byte of each entry on
/// generation-2 devices (its meaning is not documented); generation-1 entries have none.
/// </summary>
public readonly record struct Capability(ControlTable Table, byte Id, byte? Detail);

/// <summary>
/// The features a device declared at connection time (spec §4.3 and §5.1). A setting applies to a
/// device when the device reports the matching capability ID.
/// </summary>
public sealed class CapabilitySet
{
    private readonly HashSet<(ControlTable, byte)> _ids;
    private readonly bool _isTable2Known;

    /// <param name="isTable2Known">False when the device has a second list but didn't send it.</param>
    public CapabilitySet(IEnumerable<Capability> capabilities, bool isKnown, bool isTable2Known = true)
    {
        All = capabilities.ToArray();
        _ids = All.Select(c => (c.Table, c.Id)).ToHashSet();
        IsKnown = isKnown;
        _isTable2Known = isTable2Known;
    }

    /// <summary>Used before a session has reported anything, or when the device never answered.</summary>
    public static CapabilitySet Unknown { get; } = new([], isKnown: false);

    /// <summary>
    /// False when the device did not return a usable list. Features then fall back to probing:
    /// they query, and appear only if the device answers.
    /// </summary>
    public bool IsKnown { get; }

    /// <summary><see cref="IsKnown"/>, for the features of one table. The lists of the two tables are sent separately.</summary>
    public bool IsKnownFor(ControlTable table) => IsKnown && (table != ControlTable.Table2 || _isTable2Known);

    public IReadOnlyList<Capability> All { get; }

    public bool Has(ControlTable table, byte id) => _ids.Contains((table, id));

    public bool HasAny(ControlTable table, params ReadOnlySpan<byte> ids)
    {
        foreach (var id in ids)
            if (_ids.Contains((table, id))) return true;
        return false;
    }
}

public static class CapabilityParser
{
    /// <summary>
    /// Parses a capability-list reply: <c>[0x07, 0x00, count, entries…]</c>. The width of each entry is
    /// not documented (spec §9). Generation-2 devices send (id, detail) pairs (confirmed on a
    /// ULT FIELD 7); generation-1 lists use single IDs. The width is taken from the payload length
    /// when that is unambiguous, otherwise from the generation.
    /// </summary>
    public static IReadOnlyList<Capability> Parse(ProtocolMessage reply, ProtocolGeneration generation)
    {
        var p = reply.Payload;
        if (p.Length < 3) return [];
        int count = p[2];
        int available = p.Length - 3;

        bool pairs = available == count * 2 || (available != count && generation == ProtocolGeneration.Gen2);
        int width = pairs ? 2 : 1;

        var list = new List<Capability>(count);
        for (int i = 0; i < count && 3 + i * width + (width - 1) < p.Length; i++)
        {
            int at = 3 + i * width;
            list.Add(new Capability(reply.Table, p[at], pairs ? p[at + 1] : null));
        }
        return list;
    }
}
