using OpenSSC.Core.Framing;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.MusicCentre.Tandem;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Tests.MusicCentre;

/// <summary>
/// Opening a Tandem session: T1 to T4, T15 and T16 of docs/audit/PROTOCOLS.md. The bytes come from
/// "Opening a session" in docs/MUSIC-CENTRE-PROTOCOL.md; the clock says 13:45:07.
/// </summary>
public class TandemHandshakeTests
{
    private static readonly string[] Stepped = ["0F01", "01134507", "05000001", "0F02", "0F00"];
    private static readonly string[] Older = ["100201", "01134507", "05000001"];

    // ------------------------------------------------------------------ the usual course

    [Fact]
    public async Task FromVersion5000_EveryStepIsAnnounced()
    {
        await using var rig = Rig.Tandem(Rig.Introduction, "07 00 'HT-MT300'", "07 01 '1.23'", "07 03 02", "06 01 01 33");
        await rig.InitializeAsync();

        Assert.Equal(Stepped, rig.Sent);
        Assert.All(rig.Device.Frames, f => Assert.Equal(0x00, f.Type));
        Assert.Equal([0, 1, 0, 1, 0], rig.Device.Frames.Select(f => (int)f.Sequence));
        Assert.Equal(SessionState.Operational, rig.Session.State);
        Assert.Equal(new DeviceIdentity("HT-MT300", "1.23", null, 0x02), rig.Session.Identity);
        Assert.Equal(["Volume / Volume", "Input source / Input source"], rig.Listing);
    }

    [Theory]
    [InlineData("00 1000 10 01 0B")]
    [InlineData("00 4000 10 01 0B")]
    [InlineData("00 4FFF 10 01 0B")]
    public async Task BeforeVersion5000_TheHostSaysItIsInFront(string introduction)
    {
        await using var rig = Rig.Tandem(introduction, "07 00 'GTK-XB90'", "06 01 00 00");
        await rig.InitializeAsync();

        Assert.Equal(Older, rig.Sent);
        Assert.Equal("GTK-XB90", rig.Session.Identity.ModelName);
        Assert.Equal(["Bluetooth"], rig.Control("Input source").Options.Select(o => o.Label));
    }

    [Theory]
    [InlineData("00 5000 40 01 0B00")]
    [InlineData("00 6123 40 01 0B00")]
    public async Task FromVersion5000_SourcesAreNumbered(string introduction)
    {
        await using var rig = Rig.Tandem(introduction, "06 01 01 33");
        await rig.InitializeAsync();
        Assert.Equal(Stepped, rig.Sent);
        Assert.Equal(["Bluetooth"], rig.Control("Input source").Options.Select(o => o.Label));
    }

    [Theory]
    [InlineData(36_891, "01235958")]
    [InlineData(36_893, "01000000")]
    [InlineData(69_602, "01090509")]
    public async Task TheTime_IsTheClocksInBcd(int secondsLater, string expected)
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.Clock.Advance(TimeSpan.FromSeconds(secondsLater));
        await rig.InitializeAsync();
        Assert.Equal(expected, rig.Sent[1]);
    }

    /// <summary>The opening message of an HT-MT300, whose length counts one byte too many.</summary>
    private const string HtMt300Frame = "3E 00 00 0000000C 0050004001170100000100 B6 3C";

    /// <summary>
    /// It repeats that message to start over, sequence bit included, which is also what a resend
    /// looks like (L6).
    /// </summary>
    [Fact]
    public async Task ARepeatedOpeningMessage_IsNotTakenForAResend()
    {
        await using var rig = Rig.QuietTandem([]);
        rig.On("0F02");
        rig.Device.Deliver(Wire.Bytes(HtMt300Frame));
        var ready = rig.InitializeAsync();
        await StartOverAsync(rig, 1, () =>
        {
            rig.On("0F02", "06 01 01 33", "03");
            rig.Device.Deliver(Wire.Bytes(HtMt300Frame));
        });
        await ready;

        Assert.Equal(2, rig.Sent.Count(p => p == "0F02"));
        Assert.Equal(["Volume / Volume", "Input source / Input source"], rig.Listing);
    }

    // ------------------------------------------------------------------ a device that stays quiet

    [Theory]
    [InlineData("04", "01134509")]
    [InlineData("0400", "01134514")]
    public async Task AQuietDevice_IsAskedToIntroduceItself(string understood, string clock)
    {
        await using var rig = Rig.QuietTandem(["06 01 01 33"]);
        rig.On(understood, Rig.Introduction);
        var ready = rig.InitializeAsync();

        await rig.LapseAsync("", 2);
        if (understood == "0400") await rig.LapseAsync("04", 5);
        await ready;

        string[] asked = understood == "04" ? ["04"] : ["04", "0400"];
        Assert.Equal([.. asked, "0F01", clock, "05000001", "0F02", "0F00"], rig.Sent);
    }

    [Fact]
    public async Task ADeviceThatNeverSpeaks_IsGivenUpAfterTwelveSeconds()
    {
        await using var rig = Rig.QuietTandem([]);
        var ready = rig.InitializeAsync();
        await rig.Clock.ArmedAsync(TimeSpan.FromSeconds(2));
        rig.Clock.Advance(TimeSpan.FromSeconds(1.999));
        Assert.Empty(rig.Sent);

        rig.Clock.Advance(TimeSpan.FromSeconds(0.001));
        await rig.LapseAsync("04", 5);
        await rig.LapseAsync("0400", 5);

        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.Equal(["04", "0400"], rig.Sent);
    }

    [Fact]
    public async Task ADeviceThatDoesNotEvenAcknowledge_GetsTwoRequestsTenTimesAndIsLetGo()
    {
        await using var rig = Rig.QuietTandem([]);
        rig.Device.Acknowledges = false;
        var ready = rig.InitializeAsync();
        await rig.LapseAsync("", 2);
        foreach (string request in new[] { "04", "0400" })
        {
            for (int attempt = 1; attempt <= 10; attempt++) await rig.LapseAsync(request, 1.2);
            // After the second one there is nobody left to wait for.
            if (request == "04") await rig.LapseAsync(request, 5);
        }

        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.False(rig.Session.IsOpen);
        Assert.Equal(SessionException.StoppedAnswering, rig.Session.CloseReason);
        Assert.Equal([.. Enumerable.Repeat("04", 10), .. Enumerable.Repeat("0400", 10)], rig.Sent);
    }

    [Fact]
    public async Task Cancelling_StopsTheWait()
    {
        await using var rig = Rig.QuietTandem([]);
        using var cancel = new CancellationTokenSource();
        var ready = rig.Session.InitializeAsync(cancel.Token);
        await rig.Clock.ArmedAsync(TimeSpan.FromSeconds(2));
        await cancel.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ready);
    }

    // ------------------------------------------------------------------ an incomplete description

    [Theory]
    [InlineData(Rig.Introduction, "0F02")]
    [InlineData(Rig.OlderIntroduction, "05000001")]
    public async Task ADescriptionWithoutAnEnd_IsUsedAfterThirtySeconds(string introduction, string lastAsk)
    {
        await using var rig = Rig.QuietTandem([]);
        rig.On(lastAsk, "06 01 01 33");
        rig.Send(introduction);
        var ready = rig.InitializeAsync();
        await rig.LapseAsync(lastAsk, 30);
        await ready;

        Assert.Equal(SessionState.Operational, rig.Session.State);
        Assert.Equal(["Volume / Volume", "Input source / Input source"], rig.Listing);
        Assert.Equal(lastAsk == "0F02" ? Stepped : Older, rig.Sent);
    }

    [Fact]
    public async Task ADeviceThatDescribesNothing_IsGivenUp()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02");
        var ready = rig.InitializeAsync();
        await rig.LapseAsync("0F02", 30);
        await Assert.ThrowsAsync<SessionException>(() => ready);
    }

    // ------------------------------------------------------------------ starting over

    /// <summary>
    /// Has the device start over while the host waits for the rest of its description. For sooner,
    /// see <see cref="ADeviceThatStartsOverAtAnyStep_IsSetUpAgain"/>.
    /// </summary>
    private static async Task StartOverAsync(Rig<TandemSession> rig, int attempt, Action startOver)
    {
        await rig.AskedAsync("0F02", attempt);
        await rig.WaitingAsync("0F02", 30);
        startOver();
    }

    [Fact]
    public async Task ADeviceThatStartsOverHalfway_IsDescribedByItsSecondAttemptOnly()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02", "07 00 'OLD'", "06 02 01 0D");
        var ready = rig.InitializeAsync();
        await StartOverAsync(rig, 1, () =>
        {
            rig.On("0F02", "06 01 01 33", "03");
            rig.Send("00 5010 40 01 0200");
        });
        await ready;

        Assert.Equal(["Volume / Volume", "Input source / Input source"], rig.Listing);
        Assert.Equal(["USB"], rig.Control("Input source").Options.Select(o => o.Label));
        Assert.Null(rig.Session.Identity.ModelName);
        Assert.Equal(2, rig.Sent.Count(p => p == "0F01"));
        Assert.Equal("0F00", rig.Sent[^1]);
    }

    /// <summary>The opening message arrives while the host is still sending, and the device then waits for a whole new set-up.</summary>
    [Theory]
    [InlineData("0F01")]
    [InlineData("01134507")]
    [InlineData("05000001")]
    [InlineData("0F02")]
    public async Task ADeviceThatStartsOverAtAnyStep_IsSetUpAgain(string step)
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        bool hasStartedOver = false, isListening = true;
        rig.On("0F01", () => { isListening = true; StartOverAt("0F01"); });
        foreach (string message in new[] { "01134507", "05000001" }) rig.On(message, () => StartOverAt(message));
        rig.On("0F02", () =>
        {
            StartOverAt("0F02");
            if (!isListening) return;
            rig.Send("06 01 01 33");
            rig.Send("03");
        });
        await rig.InitializeAsync();
        Assert.Equal(["Volume / Volume", "Input source / Input source"], rig.Listing);
        Assert.Equal(2, rig.Sent.Count(p => p == "0F01"));

        void StartOverAt(string message)
        {
            if (message != step || hasStartedOver) return;
            (hasStartedOver, isListening) = (true, false);
            rig.Send(Rig.Introduction);
        }
    }

    [Fact]
    public async Task ADeviceThatAlwaysStartsOver_IsGivenUpAfterThreeTries()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02");
        var ready = rig.InitializeAsync();
        for (int attempt = 1; attempt <= 3; attempt++) await StartOverAsync(rig, attempt, () => rig.Send(Rig.Introduction));
        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.Equal(3, rig.Sent.Count(p => p == "0F02"));
    }

    [Fact]
    public async Task ADeviceThatStartsOverLater_IsSetUpAgain()
    {
        await using var rig = Rig.Tandem(Rig.Introduction, "07 00 'HT-MT300'", "06 01 01 33", "1E 00 01 03");
        rig.On("9101", "92 01 12");
        await rig.ReadyAsync();
        await rig.RefreshAsync();
        Assert.Equal(18, rig.State("Volume").Value);
        rig.TakeSent();

        var restarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        rig.Session.Restarted += () => restarted.TrySetResult();
        rig.On("0F02", "07 00 'HT-MT300'", "06 02 01 0D", "03");
        rig.Clock.Advance(TimeSpan.FromSeconds(60));
        rig.Send("00 5010 40 01 0200");
        await restarted.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        Assert.Equal(["0F01", "01134607", "05000001", "0F02", "0F00"], rig.TakeSent());
        Assert.Equal(["Volume / Subwoofer", "Input source / Input source"], rig.Listing);
        Assert.Equal(["USB"], rig.Control("Input source").Options.Select(o => o.Label));
        Assert.Null(rig.Session.StateOf("volume"));

        // The new description has no battery, and the session works on the same channel.
        await rig.Session.RefreshBatteryAsync(TestContext.Current.CancellationToken);
        await rig.ReceiveAsync("94 02 07");
        Assert.Empty(rig.TakeSent());
        Assert.Equal(7, rig.State("Subwoofer").Value);
    }

    [Fact]
    public async Task ADeviceThatStartsOverAndGoesQuiet_LosesItsChannel()
    {
        await using var rig = await Rig.Tandem(Rig.Introduction, "06 01 01 33").ReadyAsync();
        bool restarted = false;
        rig.Session.Restarted += () => restarted = true;
        rig.On("0F02");
        rig.Send(Rig.Introduction);
        await rig.LapseAsync("0F02", 30);

        await rig.ClosedAsync();
        Assert.False(rig.Session.IsOpen);
        Assert.False(restarted);
    }

    // ------------------------------------------------------------------ the channel closes

    /// <summary>How the device's end can go: an orderly end, a broken link, and writes that fail.</summary>
    public enum Loss { Closed, Broken, Unwritable }

    public static MatrixTheoryData<string, Loss> SteppedLosses => new(["0F01", "01134507", "05000001", "0F02"], Enum.GetValues<Loss>());

    // Nothing is written after the older versions' last message, so there only the reading side can fail.
    public static TheoryData<string, Loss> OlderLosses => new(
        ("100201", Loss.Closed), ("100201", Loss.Broken), ("100201", Loss.Unwritable),
        ("01134507", Loss.Closed), ("01134507", Loss.Broken), ("01134507", Loss.Unwritable),
        ("05000001", Loss.Closed), ("05000001", Loss.Broken));

    [Theory]
    [MemberData(nameof(SteppedLosses))]
    public Task LosingTheChannelDuringTheSteppedSetUp_IsASessionException(string step, Loss loss) => LoseAsync(Rig.Introduction, step, loss);

    [Theory]
    [MemberData(nameof(OlderLosses))]
    public Task LosingTheChannelDuringTheOlderSetUp_IsASessionException(string step, Loss loss) => LoseAsync(Rig.OlderIntroduction, step, loss);

    private static async Task LoseAsync(string introduction, string step, Loss loss)
    {
        await using var rig = Rig.Tandem(introduction);
        rig.On(step, () =>
        {
            if (loss == Loss.Closed) rig.Device.Close();
            else if (loss == Loss.Broken) rig.Device.Break(new IOException("The link was lost."));
            else
            {
                rig.Device.WriteFailure = new IOException("The link was lost.");
                rig.Send("03"); // makes the host write its last message
            }
        });
        await FailsAsync(rig, 30);
    }

    /// <summary>The last message: the device goes without acknowledging it.</summary>
    [Fact]
    public async Task LosingTheChannelAtTheLastStep_IsASessionException()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02", () =>
        {
            rig.Send("06 01 01 33");
            rig.Send("03");
            rig.Device.Acknowledges = false;
        });
        rig.On("0F00", () => rig.Device.Close());
        await FailsAsync(rig, 30);
    }

    [Fact]
    public async Task LosingTheChannelBeforeTheOpeningMessage_IsASessionException()
    {
        await using var rig = Rig.QuietTandem([]);
        rig.Device.Close();
        await FailsAsync(rig, 2);
        Assert.Empty(rig.Sent);
    }

    /// <summary>T16: message 1F ends the session.</summary>
    [Fact]
    public async Task AGoodbyeDuringSetUp_IsASessionException()
    {
        await using var rig = Rig.Tandem(Rig.Introduction);
        rig.On("0F02", "06 01 01 33", "1F");
        await FailsAsync(rig, 30);
    }

    [Theory]
    [InlineData("1F")]
    [InlineData("1F 00")]
    public async Task AGoodbyeAfterSetUp_ClosesTheChannel(string goodbye)
    {
        await using var rig = await Rig.ReadyTandemAsync("06 01 01 33");
        rig.Send(goodbye);
        await rig.ClosedAsync();
        await rig.Device.Disposed;
        Assert.False(rig.Session.IsOpen);
        Assert.Equal(SessionState.NoLink, rig.Session.State);
        Assert.Null(rig.Session.CloseReason);
        Assert.False(await rig.WriteAsync("Volume", 3));
        Assert.Empty(rig.TakeSent());
    }

    /// <summary>The set-up fails in the expected way, whether the session notices the loss at once or only when its wait is over.</summary>
    private static async Task FailsAsync(Rig<TandemSession> rig, double seconds)
    {
        var ready = rig.InitializeAsync();
        await rig.ClosedAsync();
        await rig.LapseUnlessDoneAsync(ready, seconds);
        await Assert.ThrowsAsync<SessionException>(() => ready);
        Assert.False(rig.Session.IsOpen);
        Assert.NotEqual(SessionState.Operational, rig.Session.State);
    }
}
