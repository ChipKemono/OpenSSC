using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Damaged messages from a Tandem device: none may close the channel or stop later ones from
/// working, and set-up must end in a working session or a <see cref="SessionException"/>.
/// </summary>
public class TandemRobustnessTests
{
    private const string FiveBands = "06 10 02 FFFF 10 02 05 0B 02 00 0201 'Flat' 00 0202 'Rock'";

    /// <summary>One of each kind of description message.</summary>
    private static readonly string[] Description =
    [
        "07 00 'HT-MT300'", "07 01 '1.23'", "07 03 02",
        "06 01 01 33", "06 02 01 0D", "06 04 00 00", "06 03 01", "06 00 01 1100",
        "06 10 00 'Equaliser'", FiveBands,
        "06 20 05 20 01 'NIGHT_MODE' 00", "06 20 05 22 FFFF 01 00 00",
        "0C 10 00 'Speakers'", "0C 10 01 FFFF 02 0001 'Phase' 0002 'Delay'", "0C 10 02 0001 01 00 00",
        "0C 10 21 FFFF 01 0002 00 'Delay' 00", "0C 10 22 0002 02 08 0000 012C 0019 00 00 00",
        "0C 31 02 FFFF 21 00 00",
        "0E 00 01 1801 'Console'", "1E 00 01 03", "1E 03 01",
    ];

    /// <summary>One of each kind of message a device sends after set-up.</summary>
    private static readonly string[] Messages =
    [
        "92 01 12", "92 02 05", "92 04 05", "92 03 00", "94 01 13", "94 02 06", "94 04 06", "94 03 01",
        "92 10 0202 01 02 01 0064 02 014A 00 00 10 0A 0104 0206 0308 0406 0504",
        "92 20 05 FFFF 00 00 00 01 01 01", "94 10 02 0201 00 FFFF 00", "94 20 05 01 FFFF 00",
        "F3 10 0001 00 00 01 01 01", "F3 10 0002 00 00 02 02 0032", "F3 31 FFFF 00 00 21 'text'", "F5 10 02 0001 00 0002 01",
        "31 1801 00", "36 1700 00", "67 00 00 41 01 00000000000000", "68 01 00 50 00 00000000000000 00 28 01 00000000000000",
        .. Description, "00 5010 40 04 1700 0B00 1800 1801",
    ];

    public static TheoryData<string> DescriptionMessages => new(Description);
    public static TheoryData<string> AllMessages => new(Messages);

    /// <summary>Every beginning of a message, without the empty and the whole one.</summary>
    private static IEnumerable<byte[]> Cuts(string message)
    {
        var whole = Wire.Bytes(message);
        return Enumerable.Range(1, whole.Length - 1).Select(length => whole[..length]);
    }

    /// <summary>The session still reads, asks and writes.</summary>
    private static async Task StillWorksAsync(Rig<TandemSession> rig, string after)
    {
        rig.On("9101", "92 01 05");
        await rig.ReceiveAsync("94 01 1E");
        Assert.True(rig.Session.IsOpen, after);
        Assert.True(rig.State("Volume").Value == 30, after);
        Assert.True(await rig.WriteAsync("Volume", 5), after);
        Assert.True(rig.State("Volume").Value == 5, after);
    }

    [Theory]
    [MemberData(nameof(AllMessages))]
    public async Task AMessageCutShort_IsSkipped(string message)
    {
        await using var rig = await Rig.Tandem(Rig.Introduction, Description).ReadyAsync();
        foreach (byte[] cut in Cuts(message)) rig.Send(cut);
        await StillWorksAsync(rig, message);
    }

    [Theory]
    [MemberData(nameof(DescriptionMessages))]
    public async Task ADescriptionMessageCutShort_LeavesAWorkingSession(string message)
    {
        foreach (byte[] cut in Cuts(message))
        {
            await using var rig = Rig.Tandem(Rig.Introduction, Description.Where(m => m != message).ToArray());
            rig.On("0F01", () => rig.Send(cut));
            await rig.InitializeAsync();
            Assert.Equal(SessionState.Operational, rig.Session.State);
            if (message != "06 01 01 33") await StillWorksAsync(rig, Convert.ToHexString(cut));
        }
    }

    [Fact]
    public async Task AnOpeningMessageCutShort_IsAskedForAgain()
    {
        foreach (byte[] cut in Cuts(Rig.Introduction))
        {
            await using var rig = Rig.QuietTandem(Description);
            rig.On("04", Rig.Introduction);
            rig.Send(cut);
            var ready = rig.InitializeAsync();
            await rig.LapseAsync("", 2);
            await ready;
            Assert.Equal("04", rig.Sent[0]);
            await StillWorksAsync(rig, Convert.ToHexString(cut));
        }
    }

    [Fact]
    public async Task AnOpeningMessageThatIsAlwaysCutShort_IsASessionException()
    {
        await using var rig = Rig.QuietTandem(Description);
        rig.On("04", "00 5010 40 04 1700").On("0400", "00 5010 40 04 1700");
        rig.Send("00 5010 40 04 1700");
        var ready = rig.InitializeAsync();
        await rig.LapseAsync("", 2);
        await rig.LapseAsync("04", 5);
        await rig.LapseAsync("0400", 5);
        await Assert.ThrowsAsync<SessionException>(() => ready);
    }

    /// <summary>Nothing in it counts, not even the version at its start, which decides how a source is picked.</summary>
    [Fact]
    public async Task AnOpeningMessageCutShortAfterSetUp_ChangesNothing()
    {
        await using var rig = await Rig.Tandem(Rig.Introduction, Description).ReadyAsync();
        rig.On("300001170000 00", "31 1700 00");
        await rig.ReceiveAsync("00 4000 40");
        Assert.True(await rig.WriteAsync("Input source", 0));
        Assert.Equal(["30000117000000"], rig.TakeSent());
        Assert.Equal("Music Centre (Tandem), version 5.010", rig.Session.ProtocolDescription);
    }

    /// <summary>Every path through items that list each other would be a setting: 986,409 of them for nine items.</summary>
    [Fact]
    public async Task ItemsThatListEachOther_AreShownOnce()
    {
        const int count = 9;
        string all = string.Concat(Enumerable.Range(1, count).Select(id => $" {id:X4} '{id}'"));
        string[] menus = [.. Enumerable.Range(1, count).Select(id => $"0C 10 01 {id:X4} {count:X2}{all}"), $"0C 10 01 FFFF {count:X2}{all}"];
        string[] switches = [.. Enumerable.Range(1, count).Select(id => $"0C 10 02 {id:X4} 01 00 00")];
        await using var rig = await Rig.ReadyTandemAsync([.. menus, .. switches]);
        Assert.Equal(count, rig.Session.Controls.Count);
        Assert.Equal(count, rig.Session.Controls.Select(c => c.Key).Distinct().Count());
    }

    // ------------------------------------------------------------------ random messages

    /// <summary>
    /// A random message: either any bytes after an ID the session knows, or a real message with a few
    /// bytes changed. Never 00 or 1F, with which a device rightly starts over or leaves.
    /// </summary>
    private static byte[] RandomMessage(Random random)
    {
        byte[] ids = [0x03, 0x06, 0x07, 0x0C, 0x0E, 0x1E, 0x31, 0x36, 0x67, 0x68, 0x92, 0x94, 0xF3, 0xF5];
        byte[] message;
        if (random.Next(2) == 0)
        {
            message = new byte[random.Next(1, 40)];
            random.NextBytes(message);
            message[0] = ids[random.Next(ids.Length)];
        }
        else
        {
            message = Wire.Bytes(Messages[random.Next(Messages.Length - 1)]);
            for (int changes = random.Next(1, 4); changes > 0 && message.Length > 1; changes--)
                message[random.Next(1, message.Length)] = (byte)random.Next(256);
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
        await using var rig = await Rig.Tandem(Rig.Introduction, Description).ReadyAsync();
        for (int i = 0; i < 500; i++) rig.Send(RandomMessage(random));
        await StillWorksAsync(rig, $"seed {seed}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public async Task RandomMessagesInTheDescription_AreSurvived(int seed)
    {
        var random = new Random(seed);
        for (int round = 0; round < 10; round++)
        {
            await using var rig = Rig.Tandem(Rig.Introduction);
            rig.On("0F02", () =>
            {
                for (int i = 0; i < 50; i++)
                {
                    byte[] message = RandomMessage(random);
                    if (message[0] != 0x03) rig.Send(message);
                }
                rig.Send("06 01 01 33");
                rig.Send("03");
            });
            await rig.InitializeAsync();
            await StillWorksAsync(rig, $"seed {seed}, round {round}");
        }
    }
}
