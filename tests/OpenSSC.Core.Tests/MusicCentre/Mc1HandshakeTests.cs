using System.Globalization;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Mc1;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Opening an MC1 session: M1 to M5 of docs/audit/PROTOCOLS.md. The bytes come from "MC1, Opening a
/// session" in docs/MUSIC-CENTRE-PROTOCOL.md; the clock says 13:45:07.
/// </summary>
public class Mc1HandshakeTests
{
    private const string Tree = """{ "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [ { "id": 18, "type": "b", "txt": "r:Bass boost" } ] } }""";

    /// <summary>A volume, sources, a battery and one setting.</summary>
    private static Rig<Mc1Session> Speaker() => Rig.Mc1("D0 20 30 C2").WithTree(Tree).On("32320012", "33 32 0012 01 'Bass boost' 00 00");

    private static readonly string[] SetUp =
        ["0000", "0200", "0400", "0401", "0403", "0600", "0800134507", "080101", "D0D0", "2020", "3030", "32320012"];

    /// <summary>Everything set-up is meant to find out.</summary>
    private static string[] Found(Rig<Mc1Session> rig)
    {
        var identity = rig.Session.Identity;
        string?[] facts = [identity.ModelName, identity.FirmwareVersion, identity.Colour?.ToString("X2", CultureInfo.InvariantCulture), .. rig.Listing];
        return facts.OfType<string>().ToArray();
    }

    private static readonly string[] Everything = ["SRS-MC1", "2.0.0", "04", "Volume / Volume", "Input source / Input source", "Sound / Bass boost"];

    [Fact]
    public async Task TheHost_AsksForEverythingInThisOrder()
    {
        await using var rig = Speaker();
        await rig.InitializeAsync();
        Assert.Equal(SetUp, rig.Sent);
        Assert.All(rig.Device.Frames, f => Assert.Equal(0x02, f.Type));
        Assert.Equal(SetUp.Select((_, i) => i % 2), rig.Device.Frames.Select(f => (int)f.Sequence));
        Assert.Equal(SessionState.Operational, rig.Session.State);
        Assert.Equal(Everything, Found(rig));
    }

    /// <summary>A device can miss a frame sent the moment the channel opens.</summary>
    [Fact]
    public async Task TheFirstQuestion_WaitsForTheChannelToSettle()
    {
        var (device, clock) = (new ScriptedTransport(), new ManualClock());
        await using var session = new Mc1Session(device, "test", new SessionOptions { Time = clock });
        _ = session.InitializeAsync(TestContext.Current.CancellationToken);
        await clock.ArmedAsync(TimeSpan.FromMilliseconds(300));
        clock.Advance(TimeSpan.FromMilliseconds(299));
        Assert.Empty(device.Frames);
        clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal([0x00, 0x00], (await device.NextFrameAsync()).Payload);
    }

    // ------------------------------------------------------------------ what the device wants to know

    /// <summary>The reply holds a text, then a count and the kinds: 00 the time, 01 the language.</summary>
    [Theory]
    [InlineData("03 00 01 'AABBCC' 02 00 01", "0800134507 080101")]
    [InlineData("03 00 01 'AABBCC' 02 01 00", "080101 0800134507")]
    [InlineData("03 00 01 'AABBCC' 01 00", "0800134507")]
    [InlineData("03 00 01 'AABBCC' 01 01", "080101")]
    [InlineData("03 00 01 'AABBCC' 03 07 01 02", "080101")] // kinds that aren't known
    [InlineData("03 00 01 'AABBCC' 00", "")]
    [InlineData("03 00 01 'AABBCC'", "")]
    [InlineData("03 00 01 '' 01 00", "0800134507")]
    [InlineData("03 00", "")]
    public async Task HostInformation_IsSentIfWanted(string wanted, string sent)
    {
        await using var rig = Rig.Mc1("").On("0200", wanted);
        await rig.InitializeAsync();
        Assert.Equal(sent.Split(' ', StringSplitOptions.RemoveEmptyEntries), rig.Sent.SkipWhile(p => p != "0600").Skip(1));
    }

    [Theory]
    [InlineData(36_891, "0800235958")]
    [InlineData(69_602, "0800090509")]
    public async Task TheTime_IsTheClocksInBcd(int secondsLater, string expected)
    {
        await using var rig = Rig.Mc1("").On(expected, "09 00 00");
        rig.Clock.Advance(TimeSpan.FromSeconds(secondsLater));
        await rig.InitializeAsync();
        Assert.Contains(expected, rig.Sent);
    }

    // ------------------------------------------------------------------ missing replies

    [Fact]
    public async Task TheProtocolVersion_IsAskedForTwice()
    {
        await using var rig = Speaker();
        rig.On("0000");
        var ready = rig.InitializeAsync();
        await rig.WaitingAsync("0000", 2.5);
        rig.On("0000", "01 00 02000400");
        await rig.LapseAsync("0000", 2.5);
        await ready;
        Assert.Equal(["0000", .. SetUp.Select(p => p == "0800134507" ? "0800134509" : p)], rig.Sent);
    }

    [Fact]
    public async Task ADeviceThatNeverAnswers_IsGivenUp()
    {
        await using var rig = Speaker();
        rig.On("0000");
        var ready = rig.InitializeAsync();
        await rig.LapseAsync("0000", 2.5);
        await rig.AskedAsync("0000", 2);
        await rig.LapseAsync("0000", 2.5);
        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.Equal(["0000", "0000"], rig.Sent);
    }

    /// <summary>Any other question can go without an answer; only what it was about is missing then.</summary>
    [Theory]
    [InlineData("0200", 2.5, null)]
    [InlineData("0400", 2.5, "SRS-MC1")]
    [InlineData("0401", 2.5, "2.0.0")]
    [InlineData("0403", 2.5, "04")]
    [InlineData("0800134507", 2.5, null)]
    [InlineData("080101", 2.5, null)]
    [InlineData("D0D0", 2.5, "Volume / Volume")]
    [InlineData("2020", 2.5, "Input source / Input source")]
    [InlineData("3030", 30, "Sound / Bass boost")]
    [InlineData("32320012", 2.5, "Sound / Bass boost")]
    public async Task AMissingReply_CostsOnlyWhatItWasAbout(string ask, double seconds, string? lost)
    {
        await using var rig = Speaker();
        rig.On(ask);
        var ready = rig.InitializeAsync();
        await rig.LapseAsync(ask, seconds);
        await ready;
        Assert.Equal(SessionState.Operational, rig.Session.State);
        Assert.Equal(Everything.Where(f => f != lost), Found(rig));
        Assert.Equal(ask == "0200", !rig.Sent.Contains("080101"));
    }

    [Fact]
    public async Task WithoutAListOfFunctions_NothingIsAskedAbout()
    {
        await using var rig = Speaker();
        rig.On("0600");
        var ready = rig.InitializeAsync();
        await rig.LapseAsync("0600", 2.5);
        await ready;
        Assert.Empty(rig.Session.Controls);
        Assert.Equal(["0600", "0800134509", "080101"], rig.Sent.TakeLast(3));
    }

    /// <summary>A reply about something else doesn't answer the question.</summary>
    [Fact]
    public async Task AReplyToAnotherQuestion_IsNotTaken()
    {
        await using var rig = Speaker();
        rig.On("0400", "05 01 'wrong'", "07 00 00", "05 00 'right'");
        await rig.InitializeAsync();
        Assert.Equal("right", rig.Session.Identity.ModelName);
        Assert.Equal("2.0.0", rig.Session.Identity.FirmwareVersion);
    }

    // ------------------------------------------------------------------ the channel closes

    public static TheoryData<string> Steps => new(SetUp);

    /// <summary>The set-up fails in the expected way, whether the session notices at once or only when its wait is over.</summary>
    [Theory]
    [MemberData(nameof(Steps))]
    public async Task LosingTheChannelDuringSetUp_IsASessionException(string step)
    {
        await using var rig = Speaker();
        rig.On(step, () => rig.Device.Close());
        var ready = rig.InitializeAsync();
        await rig.ClosedAsync();
        await rig.LapseUnlessDoneAsync(ready, step == "3030" ? 30 : 2.5);
        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.False(rig.Session.IsOpen);
        Assert.NotEqual(SessionState.Operational, rig.Session.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ABrokenChannel_IsASessionException(bool reading)
    {
        await using var rig = Speaker();
        var lost = new IOException("The link was lost.");
        rig.On("0400", () =>
        {
            if (reading) rig.Device.Break(lost);
            else
            {
                rig.Device.WriteFailure = lost;
                rig.Send("05 00 'SRS-MC1'");
            }
        });
        var ready = rig.InitializeAsync();
        await rig.ClosedAsync();
        await rig.LapseUnlessDoneAsync(ready, 2.5);
        await Assert.ThrowsAsync<SessionException>(() => ready);
    }
}
