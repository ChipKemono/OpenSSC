namespace OpenSSC.Core.Messages;

/// <summary>
/// Operations within a function group, as offsets from the group's base ID (spec §4.3).
/// "Status" carries availability or progress; "parameter" carries the setting itself.
/// Queries and sets go host → device; replies and notifications come back.
/// </summary>
public enum Operation : byte
{
    CapabilityQuery = 0x0,
    CapabilityReply = 0x1,
    StatusQuery = 0x2,
    StatusReply = 0x3,
    StatusSet = 0x4,
    StatusNotify = 0x5,
    ParameterQuery = 0x6,
    ParameterReply = 0x7,
    ParameterSet = 0x8,
    ParameterNotify = 0x9,
    ExtendedQuery = 0xA,
    ExtendedReply = 0xB,
    ExtendedSet = 0xC,
    ExtendedNotify = 0xD,
}
