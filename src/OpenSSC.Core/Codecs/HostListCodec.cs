using System.Text;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.Core.Codecs;

/// <summary>A phone, PC or other host in the device's own pairing list.</summary>
/// <param name="Slot">The device's connection slot for this host; 0 means paired but not connected.</param>
/// <param name="ClassOfDevice">Bluetooth class of device (sub-function 0x02 lists only), else 0.</param>
public sealed record HostEntry(string Address, int Slot, uint ClassOfDevice, string Name);

/// <param name="PlaybackSlot">The slot of the host currently heard, or 0.</param>
public sealed record HostList(IReadOnlyList<HostEntry> Hosts, int PlaybackSlot);

/// <summary>Result of a connect, disconnect, unpair or source-switch request.</summary>
public sealed record HostActionResult(byte SubFunction, HostAction? Action, byte Result, string? Address);

/// <summary>
/// Connected-device management, table 2 group 0x30 (spec §4.9 and §5.8; list and actions confirmed
/// on a ULT FIELD 7). Sub-function 0x00 is the plain pairing list, 0x02 adds class of device, and
/// 0x01 is audio-source switching.
/// </summary>
public static class HostListCodec
{
    public const byte Group = MessageGroups.Gen2Table2.DeviceManagement;
    public const byte PlainList = 0x00;
    public const byte SourceSwitching = 0x01;
    public const byte ListWithClass = 0x02;

    public static SettingAddress Address(byte subFunction) => new(ControlTable.Table2, Group, subFunction);

    /// <summary>
    /// <c>[id, sub, count, entries…, playbackSlot]</c>, each entry being a 17-character address, the
    /// connection slot, the 3-byte class of device (sub-function 0x02 only) and a length-prefixed name.
    /// </summary>
    public static HostList? DecodeList(ProtocolMessage m)
    {
        if (m.SubFunction is not (PlainList or ListWithClass) || !Address(m.SubFunction.Value).IsParameter(m) || !m.HasBytes(3))
            return null;
        var p = m.Payload;
        bool withClass = m.SubFunction == ListWithClass;
        int count = p[2];
        int i = 3;
        var hosts = new List<HostEntry>(count);
        for (int n = 0; n < count; n++)
        {
            if (!PayloadReader.TryReadAddress(p, i, out var address) || i + 17 >= p.Length) return null;
            int slot = p[i + 17];
            i += 18;
            uint cod = 0;
            if (withClass)
            {
                if (i + 3 > p.Length) return null;
                cod = (uint)((p[i] << 16) | (p[i + 1] << 8) | p[i + 2]);
                i += 3;
            }
            if (!PayloadReader.TryReadPrefixedString(p, i, out var name, out i)) return null;
            hosts.Add(new HostEntry(address, slot, cod, name));
        }
        int playbackSlot = i < p.Length ? p[i] : 0;
        return new HostList(hosts, playbackSlot);
    }

    /// <summary>Capability reply: maximum paired hosts, maximum connected hosts.</summary>
    public static (int MaxPaired, int MaxConnected)? DecodeCapability(ProtocolMessage m) =>
        m.Table == ControlTable.Table2 && m.Id == Group + (byte)Operation.CapabilityReply && m.HasBytes(4) ? (m[2], m[3]) : null;

    public static byte[] Act(byte listSubFunction, HostAction action, string address) =>
        Address(listSubFunction).Build(Operation.ExtendedSet, [(byte)action, .. PayloadReader.EncodeAddress(address)]);

    public static byte[] PlayHere(string address) =>
        Address(SourceSwitching).Build(Operation.ExtendedSet, PayloadReader.EncodeAddress(address));

    /// <summary>
    /// Extended notification 0x3D. Source switching: <c>[id, 0x01, result, address]</c>. Pairing
    /// actions: <c>[id, sub, action, result, address]</c>.
    /// </summary>
    public static HostActionResult? DecodeResult(ProtocolMessage m)
    {
        if (m.Table != ControlTable.Table2 || m.Id != Group + (byte)Operation.ExtendedNotify || !m.HasBytes(3)) return null;
        var p = m.Payload;
        if (m.SubFunction == SourceSwitching)
            return new HostActionResult(SourceSwitching, null, p[2], p.Length >= 20 ? Encoding.ASCII.GetString(p, 3, 17) : null);
        if (!m.HasBytes(4)) return null;
        return new HostActionResult(p[1], (HostAction)p[2], p[3], p.Length >= 21 ? Encoding.ASCII.GetString(p, 4, 17) : null);
    }
}
