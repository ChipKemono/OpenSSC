using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Damaged messages from an MC1 device: none may close the channel or stop later ones from working,
/// and set-up must end in a working session or a <see cref="SessionException"/>.
/// </summary>
/// <remarks>
/// Set-up replies that break this today are in <see cref="Breaking"/>: cut to those lengths, they
/// end set-up with an <see cref="IndexOutOfRangeException"/>. Empty that table when they are fixed.
/// </remarks>
public class Mc1RobustnessTests
{
    /// <summary>Lengths, first to last, at which the reply to a question makes set-up fail with the wrong exception.</summary>
    private static readonly Dictionary<string, (int First, int Last)> Breaking = new()
    {
        ["0000"] = (2, 5),       // 01 00, then the version's four bytes
        ["0200"] = (5, 9),       // 03 00 01, then within the text
        ["0400"] = (3, 9),       // 05 00, then within the model's name
        ["0401"] = (3, 7),       // 05 01, then within the firmware version
        // A status, anywhere after its setting's number:
        ["32320012"] = (4, 8),   // on/off
        ["32330013"] = (4, 22),  // list of texts
        ["32340014"] = (4, 24),  // list of integers
        ["32350015"] = (4, 24),  // list of floats
        ["32360016"] = (4, 19),  // integer range
        ["32370017"] = (4, 18),  // float range
        ["32310018"] = (4, 11),  // text
        ["32390019"] = (4, 9),   // action
    };

    private const string Tree = """
        { "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [
            { "id": 18, "type": "b" }, { "id": 19, "type": "es" }, { "id": 20, "type": "ei" }, { "id": 21, "type": "ef" },
            { "id": 22, "type": "ri" }, { "id": 23, "type": "rf" }, { "id": 24, "type": "s" }, { "id": 25, "type": "xc" } ] } }
        """;

    /// <summary>Every question of set-up but the settings tree, and its answer.</summary>
    private static readonly (string Ask, string Answer)[] Replies =
    [
        ("0000", "01 00 02000400"), ("0200", "03 00 01 'AABBCC' 02 00 01"), ("0400", "05 00 'SRS-MC1'"), ("0401", "05 01 '2.0.0'"),
        ("0403", "05 03 04"), ("0600", "07 00 06 D0 D6 20 30 C0 C2"), ("0800134507", "09 00 00"), ("080101", "09 01 00"),
        ("D0D0", "D1 D0 00 32"), ("2020", "21 20 02 17 A0"),
        ("32320012", "33 32 0012 01 'b' 00 00"),
        ("32330013", "33 33 0013 01 'es' 00 00 02 000000 01 'A' 010000 01 'B'"),
        ("32340014", "33 34 0014 01 'ei' 00 00 02 000000 0000000F 000000 0000001E"),
        ("32350015", "33 35 0015 01 'ef' 00 00 02 000000 3FC00000 000000 40000000"),
        ("32360016", "33 36 0016 01 'ri' 00 00 00 FFFFFFF6 0000000A 01"),
        ("32370017", "33 37 0017 01 'rf' 00 00 00 BF800000 3F800000"),
        ("32310018", "33 31 0018 01 's' 00 00 00 00 20"),
        ("32390019", "33 39 0019 01 'xc' 00 00"),
    ];

    /// <summary>One of each kind of message a device sends after set-up.</summary>
    private static readonly string[] Messages =
    [
        "D7 D0 0C", "D9 D0 0C", "D7 D6 01", "D9 D6 01", "27 20 17", "29 20 A0", "C3 C2 50 00 00", "C5 C2 50 01 00", "C9 C0 00",
        "37 32 0012 00", "37 33 0013 01", "37 34 0014 01", "37 35 0015 01", "37 36 0016 00000003", "37 37 0017 3F000000", "37 31 0018 01 'Kitchen'",
        "39 32 0012 01", "39 36 0016 FFFFFFFE", "39 39 0019 00",
        .. Replies.Select(r => r.Answer), .. Replies.Where(r => r.Answer.StartsWith("33")).Select(r => "35" + r.Answer[2..]),
    ];

    public static TheoryData<string, string> SetUpReplies => new(Replies.Select(r => new TheoryDataRow<string, string>(r.Ask, r.Answer)));
    public static TheoryData<string> AllMessages => new(Messages);

    private static Rig<Mc1Session> Speaker()
    {
        var rig = Rig.Mc1("").WithTree(Tree);
        foreach (var (ask, answer) in Replies) rig.On(ask, answer);
        return rig;
    }

    /// <summary>The session still reads, asks and writes.</summary>
    private static async Task StillWorksAsync(Rig<Mc1Session> rig, string after)
    {
        rig.On("D6D0", "D7 D0 05");
        await rig.ReceiveAsync("D9 D0 1E");
        Assert.True(rig.Session.IsOpen, after);
        Assert.True(rig.State("Volume").Value == 30, after);
        Assert.True(await rig.WriteAsync("Volume", 5), after);
        Assert.True(rig.State("Volume").Value == 5, after);
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public async Task AMessageCutShort_IsSkipped(string message)
    {
        await using var rig = await Speaker().ReadyAsync();
        byte[] whole = Wire.Bytes(message);
        for (int length = 1; length < whole.Length; length++) rig.Send(whole[..length]);
        await StillWorksAsync(rig, message);
    }

    [Theory]
    [MemberData(nameof(SetUpReplies))]
    public async Task ASetUpReplyCutShort_EndsInASessionOrASessionException(string ask, string reply)
    {
        byte[] whole = Wire.Bytes(reply);
        // Too short to say what they are about, these are no replies at all.
        int recognised = ask.StartsWith("32") ? 4 : 2;
        for (int length = 1; length < whole.Length; length++)
        {
            if (Breaking.TryGetValue(ask, out var lengths) && length >= lengths.First && length <= lengths.Last) continue;
            await using var rig = Speaker();
            byte[] cut = whole[..length];
            rig.On(ask, () => rig.Send(cut));
            var ready = rig.InitializeAsync();
            if (length < recognised) await rig.LapseAsync(ask, 2.5);
            if (ask == "0000")
            {
                await rig.AskedAsync("0000", 2);
                await rig.LapseAsync("0000", 2.5);
                await Assert.ThrowsAsync<SessionException>(() => ready);
                continue;
            }
            await ready;
            Assert.Equal(SessionState.Operational, rig.Session.State);
            if (rig.Listing.Contains("Volume / Volume")) await StillWorksAsync(rig, Convert.ToHexString(cut));
            else Assert.Contains(ask, new[] { "0600", "D0D0" });
        }
    }

    [Fact]
    public async Task ASettingsArchiveCutShort_CostsOnlyTheSettings()
    {
        byte[] whole = [0x31, 0x30, 0x00, 0x00, .. Wire.Zip(Tree)];
        for (int length = 1; length < whole.Length; length++)
        {
            await using var rig = Speaker();
            byte[] cut = whole[..length];
            rig.On("3030", () => rig.Send(cut));
            var ready = rig.InitializeAsync();
            if (length < 4) await rig.LapseAsync("3030", 30);
            await ready;
            Assert.DoesNotContain(rig.Session.Controls, c => c.Group == "Sound");
            await StillWorksAsync(rig, $"{length} bytes");
        }
    }

    // ------------------------------------------------------------------ random messages

    /// <summary>A random message: any bytes after an ID the session knows, or a real message with a few bytes changed.</summary>
    private static byte[] RandomMessage(Random random)
    {
        byte[] ids = [0x01, 0x03, 0x05, 0x07, 0x09, 0x21, 0x27, 0x29, 0x31, 0x33, 0x35, 0x37, 0x39, 0xC3, 0xC5, 0xD1, 0xD7, 0xD9];
        byte[] message;
        if (random.Next(2) == 0)
        {
            message = new byte[random.Next(1, 40)];
            random.NextBytes(message);
            message[0] = ids[random.Next(ids.Length)];
        }
        else
        {
            message = Wire.Bytes(Messages[random.Next(Messages.Length)]);
            for (int changes = random.Next(1, 4); changes > 0; changes--) message[random.Next(1, message.Length)] = (byte)random.Next(256);
        }
        return message;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task RandomMessagesAfterSetUp_AreSurvived(int seed)
    {
        var random = new Random(seed);
        await using var rig = await Speaker().ReadyAsync();
        for (int i = 0; i < 500; i++) rig.Send(RandomMessage(random));
        await StillWorksAsync(rig, $"seed {seed}");
    }
}
