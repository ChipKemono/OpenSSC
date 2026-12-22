using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;
using static OpenSSC.Core.Messages.MessageGroups;

namespace OpenSSC.Core.Codecs;

/// <summary>A question or notice from the device.</summary>
/// <param name="Kind">The sub-function, which the answer repeats.</param>
/// <param name="MessageType">What it is about, see <see cref="AlertValues.Describe"/>.</param>
/// <param name="AsksForSide">The answer is left or right instead of yes or no.</param>
/// <param name="IsNotice">The device only wants to know that the user has seen it.</param>
public readonly record struct DeviceAlert(byte Kind, byte MessageType, bool AsksForSide, bool IsNotice);

/// <summary>
/// The device asks the host to confirm something (spec §4.9 "alerts", §6.4). Layouts, both
/// generations: <c>[0x99, kind, message type, action type]</c>, answered with
/// <c>[0x98, kind, message type, answer]</c>. Generation 2 kind 0x02 asks for a side.
/// </summary>
public static class AlertCodec
{
    private const byte NotifyId = Gen2Table1.Alerts + (byte)Operation.ParameterNotify;
    private const byte AnswerId = Gen2Table1.Alerts + (byte)Operation.ParameterSet;
    private const byte SideChoice = 0x02;

    public static bool IsAlert(ProtocolMessage m) => m.Table == ControlTable.Table1 && m.Id == NotifyId;

    /// <summary>The alert, or null for any other message and one that is too short. Without an action type it is a question.</summary>
    public static DeviceAlert? Decode(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (!IsAlert(m) || !m.HasBytes(3)) return null;
        bool asksForSide = generation == ProtocolGeneration.Gen2 && m.SubFunction == SideChoice;
        return new DeviceAlert(m[1], m[2], asksForSide, !asksForSide && m.ByteAt(3) == AlertValues.ConfirmationOnly);
    }

    public static byte[] Answer(DeviceAlert alert, byte answer) => [AnswerId, alert.Kind, alert.MessageType, answer];
}
