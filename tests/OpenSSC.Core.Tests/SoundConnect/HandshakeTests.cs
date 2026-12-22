using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.SoundConnect;

/// <summary>What a Sound Connect session asks when the channel opens, S1 to S7 of PROTOCOLS.md, with the time-outs a real device gets.</summary>
public class HandshakeTests
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300), Reply = TimeSpan.FromMilliseconds(2500);

    // "WH-1000XM5" and "2.3.1" with their length bytes (spec §4.9, device information).
    private static readonly Dictionary<string, string> Gen2Device = new()
    {
        ["0C 0000"] = "0100000021000000",
        ["0C 0600"] = "070002" + "1200" + "2001",
        ["0E 0600"] = "070001" + "3200",
        ["0C 0401"] = "05010A57482D31303030584D35",
        ["0C 0402"] = "050205322E332E31",
        ["0C 0403"] = "05033001",
    };

    /// <summary>
    /// Every request waits equally long, so a test that passes that time could find the timer of an
    /// earlier, answered one. Once this much has passed, only a new timer has the full time left.
    /// </summary>
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(1);

    private readonly ManualClock _clock = new();

    /// <summary>A device that answers each "frame type, payload" with the listed payload, and nothing else.</summary>
    private static ScriptedTransport Device(IReadOnlyDictionary<string, string> replies) => new()
    {
        Script = (device, frame) =>
        {
            if (replies.TryGetValue($"{frame.Type:X2} {Convert.ToHexString(frame.Payload)}", out var reply))
                device.Send(frame.Type, Convert.FromHexString(reply));
        },
    };

    private static string[] Asked(ScriptedTransport device) =>
        device.Frames.Select(f => $"{f.Type:X2} {Convert.ToHexString(f.Payload)}").ToArray();

    private DeviceSession Session(ScriptedTransport device, ProtocolGeneration? hint = null) =>
        new(device, hint, "test", new SessionOptions { Time = _clock });

    private static Dictionary<string, string> Without(params string[] queries) =>
        Gen2Device.Where(r => !queries.Contains(r.Key)).ToDictionary();

    [Fact]
    public async Task Gen2_AsksInOrderAndKeepsTheAnswers()
    {
        var device = Device(Gen2Device);
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await opening;

        Assert.Equal(["0C 0000", "0C 0600", "0E 0600", "0C 0401", "0C 0402", "0C 0403"], Asked(device));
        Assert.Equal((ProtocolGeneration.Gen2, 0x00002100u), (session.Generation, session.ProtocolInfo!.Revision));
        Assert.Equal(["Table1 12 00", "Table1 20 01", "Table2 32 00"], session.Capabilities.All.Select(c => $"{c.Table} {c.Id:X2} {c.Detail:X2}"));
        Assert.Equal(new DeviceIdentity("WH-1000XM5", "2.3.1", 0x30, 0x01), session.Identity);
    }

    [Fact]
    public async Task Gen1_IsRecognisedByAShortReplyAndHasOneList()
    {
        var device = Device(new Dictionary<string, string>
        {
            ["0C 0000"] = "01000200",
            ["0C 0600"] = "070003" + "111362",
            ["0C 0401"] = "05010A57482D31303030584D34",
            ["0C 0402"] = "050205322E392E30",
            ["0C 0403"] = "05033001",
        });
        await using var session = Session(device, ProtocolGeneration.Gen2); // the reply overrules the channel's hint

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await opening;

        Assert.Equal(["0C 0000", "0C 0600", "0C 0401", "0C 0402", "0C 0403"], Asked(device));
        Assert.Equal(ProtocolGeneration.Gen1, session.Generation);
        Assert.Equal([0x11, 0x13, 0x62], session.Capabilities.All.Select(c => c.Id));
        Assert.Equal("WH-1000XM4", session.Identity.ModelName);
    }

    [Fact] // spec §4.9: table-2 availability, 01 = not available
    public async Task Gen2_WithoutTable2DoesNotAskForItsList()
    {
        var device = Device(new Dictionary<string, string>(Gen2Device) { ["0C 0000"] = "0100000021000001" });
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await opening;

        Assert.DoesNotContain("0E 0600", Asked(device));
    }

    [Fact] // S1: "asked twice", S7: "give up after 2.5 s"
    public async Task ProtocolQuery_IsRepeatedOnceAfterTheTimeOut()
    {
        int asked = 0;
        var device = Device(Gen2Device);
        var answer = device.Script!;
        device.Script = (d, f) => { if (f.Payload[0] != 0x00 || ++asked == 2) answer(d, f); };
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await _clock.PassAsync(Reply);
        await opening;

        Assert.Equal(["0C 0000", "0C 0000", "0C 0600"], Asked(device).Take(3));
        Assert.Equal(SessionState.Operational, session.State);
    }

    [Fact]
    public async Task ProtocolQuery_GivesUpAfterTheSecondTimeOut()
    {
        var device = Device(new Dictionary<string, string>());
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await _clock.PassAsync(Reply);
        await _clock.PassAsync(Reply);

        await Assert.ThrowsAsync<SessionException>(() => opening);
        Assert.Equal(["0C 0000", "0C 0000"], Asked(device));
    }

    [Fact] // S6
    public async Task CapabilityList_UnansweredLeavesTheSetUnknown()
    {
        var device = Device(Without("0C 0600"));
        var answer = device.Script!;
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        device.Script = (d, f) =>
        {
            answer(d, f);
            if (f.Type != 0x0C || f.Payload[0] != 0x06) return;
            _clock.Advance(Tick);
            asked.TrySetResult();
        };
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await asked.Task;
        await _clock.PassAsync(Reply);
        await opening;

        Assert.False(session.Capabilities.IsKnown);
        Assert.Equal(SessionState.Operational, session.State);
    }

    /// <summary>Characterisation: records what the code does today. PROTOCOLS.md gives 2.5 s for every request; this one waits 1.5 s.</summary>
    [Fact]
    public async Task SeriesAndColour_GiveUpAfterOneAndAHalfSeconds()
    {
        var device = Device(Without("0C 0403"));
        await using var session = Session(device);

        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await _clock.PassAsync(TimeSpan.FromSeconds(1.5));
        await opening;

        Assert.Equal(new DeviceIdentity("WH-1000XM5", "2.3.1", null, null), session.Identity);
    }

    [Fact] // S7
    public async Task Request_ReturnsNothingAfterTheTimeOut()
    {
        var device = Device(Gen2Device);
        await using var session = Session(device);
        var opening = session.InitializeAsync(TestContext.Current.CancellationToken);
        await _clock.PassAsync(Settle);
        await opening;

        _clock.Advance(Tick);
        var request = session.RequestAsync(ControlTable.Table2, [0x36, 0x02], _ => true, cancellationToken: TestContext.Current.CancellationToken);
        await _clock.PassAsync(Reply);

        Assert.Null(await request);
        Assert.Equal("0E 3602", Asked(device)[^1]);
    }
}
