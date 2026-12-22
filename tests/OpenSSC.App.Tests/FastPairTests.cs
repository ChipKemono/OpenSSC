using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Catalog;
using OpenSSC.Services;
using OpenSSC.Testing;
using OpenSSC.ViewModels;

namespace OpenSSC.AppTests;

/// <summary>From an advert to an offer to a paired device, with a stand-in for Windows and a manual clock.</summary>
public class FastPairTests
{
    private const string Model = "0A1B2C";
    private readonly ManualClock _clock = new();
    private readonly FakeNearby _nearby = new();
    private readonly AppSettings _settings = new();
    private readonly List<NearbyDeviceViewModel> _offers = [];

    private sealed class FakeNearby : INearbyDevices
    {
        public Func<CancellationToken, Task<NearbyDevice?>> Find { get; set; } = _ => Task.FromResult<NearbyDevice?>(Headphones);
        public Func<Func<string, Task<bool>>, Task<PairingResult>> Pair { get; set; } = _ => Task.FromResult(new PairingResult(true));
        public List<string?> Searches { get; } = [];
        public bool IsScanning { get; private set; }
        public bool IsDisposed { get; private set; }

        public event Action<FastPairAdvertisement>? DiscoverableDeviceSeen;
        public void Advertise(string model = Model) => DiscoverableDeviceSeen?.Invoke(new FastPairAdvertisement(model, true, 1, null, -50));

        public void StartScanning() => IsScanning = true;
        public void StopScanning() => IsScanning = false;
        public void Dispose() => IsDisposed = true;

        public Task<NearbyDevice?> FindAsync(FastPairAdvertisement advert, string? knownModelName, TimeSpan timeout, CancellationToken cancellationToken)
        {
            Searches.Add(knownModelName);
            return Find(cancellationToken);
        }

        public Task<PairingResult> PairAsync(string deviceId, Func<string, Task<bool>> confirmPin) => Pair(confirmPin);
    }

    private static NearbyDevice Headphones { get; } = new("id1", "WH-1000XM5", ModelCatalog.Match("WH-1000XM5"), Model);

    private Task OnUiThread(Func<FastPairService, Task> body) => SingleThreadContext.RunAsync(async () =>
    {
        using var service = new FastPairService(_settings, _nearby, _clock);
        service.DeviceOffered += _offers.Add;
        service.Apply();
        await body(service);
    });

    private async Task<NearbyDeviceViewModel> OfferAsync()
    {
        int before = _offers.Count;
        _nearby.Advertise();
        await Eventually.TrueAsync(() => _offers.Count > before, "an offer");
        return _offers[^1];
    }

    [Fact]
    public Task Scanning_FollowsTheSettingAndPauses() => OnUiThread(service =>
    {
        Assert.True(_nearby.IsScanning);
        service.SetPaused(true);
        Assert.False(_nearby.IsScanning);
        _settings.FastPairPopups = false;
        service.SetPaused(false);
        Assert.False(_nearby.IsScanning);
        _settings.FastPairPopups = true;
        Assert.True(_nearby.IsScanning);
        return Task.CompletedTask;
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task SearchThatIsStillRunning_EndsWhenPausedOrTurnedOff(bool pause) => OnUiThread(async service =>
    {
        var found = new TaskCompletionSource<NearbyDevice?>();
        var token = CancellationToken.None;
        _nearby.Find = ct => { token = ct; return found.Task; };
        _nearby.Advertise();
        await Eventually.TrueAsync(() => _nearby.Searches.Count == 1, "a search");

        if (pause) service.SetPaused(true);
        else _settings.FastPairPopups = false;
        Assert.True(token.IsCancellationRequested);
        found.SetResult(Headphones); // found it anyway, just too late
        await Task.Yield();
        await Task.Yield();
        Assert.Empty(_offers);
    });

    [Fact]
    public Task SameDevice_IsOfferedAgainOnlyAfterAWhile() => OnUiThread(async _ =>
    {
        await OfferAsync();
        _nearby.Advertise(); // adverts come many times a second
        await Task.Yield();
        Assert.Single(_nearby.Searches);

        _clock.Advance(TimeSpan.FromSeconds(26));
        _nearby.Advertise();
        await Eventually.TrueAsync(() => _nearby.Searches.Count == 2, "a second search");
        Assert.Single(_offers);

        _clock.Advance(TimeSpan.FromMinutes(3));
        await OfferAsync();
        Assert.Equal(2, _offers.Count);
    });

    [Fact]
    public Task Pairing_TeachesTheModelForNextTime() => OnUiThread(async _ =>
    {
        var offer = await OfferAsync();
        Assert.Equal("New WH-1000XM5 found", offer.Title);
        var closing = new List<TimeSpan>();
        offer.DismissRequested += closing.Add;
        await offer.ConnectCommand.ExecuteAsync(null);
        Assert.True(offer.IsDone);
        Assert.Equal([TimeSpan.FromSeconds(6)], closing);
        Assert.Equal("WH-1000XM5", _settings.FastPairModels[Model]);

        _clock.Advance(TimeSpan.FromMinutes(4));
        await OfferAsync();
        Assert.Equal([null, "WH-1000XM5"], _nearby.Searches);
    });

    [Fact]
    public Task FailedPairing_SaysWhyAndStaysLongEnoughToRead() => OnUiThread(async _ =>
    {
        _nearby.Pair = _ => Task.FromResult(new PairingResult(false, "The device took too long to answer."));
        var offer = await OfferAsync();
        var closing = new List<TimeSpan>();
        offer.DismissRequested += closing.Add;
        await offer.ConnectCommand.ExecuteAsync(null);
        Assert.Equal(("The device took too long to answer.", "Try again", true), (offer.Subtitle, offer.ConnectText, offer.IsIdle));
        Assert.Equal([TimeSpan.FromSeconds(20)], closing);
        Assert.Empty(_settings.FastPairModels);

        _nearby.Pair = _ => throw new InvalidOperationException("0x80070005");
        await offer.ConnectCommand.ExecuteAsync(null);
        Assert.DoesNotContain("0x80070005", offer.Subtitle);
        Assert.True(offer.IsIdle);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PairingNumber_IsShownAndTheAnswerPassedOn(bool same) => OnUiThread(async _ =>
    {
        _nearby.Pair = async confirm => await Task.Run(() => confirm("123456")) ? new PairingResult(true) : new PairingResult(false, "Not the same.");
        var offer = await OfferAsync();
        var pairing = offer.ConnectCommand.ExecuteAsync(null);
        await Eventually.TrueAsync(() => offer.IsAskingAboutPin, "the question");
        Assert.Contains("123456", offer.Subtitle);
        Assert.False(offer.IsWorking);

        offer.AnswerPinCommand.Execute(same);
        await pairing;
        Assert.Equal(same, offer.IsDone);
    });

    [Fact]
    public Task DismissingThePairingNumber_MeansNo() => OnUiThread(async _ =>
    {
        bool? answer = null;
        _nearby.Pair = async confirm => { answer = await confirm("123456"); return new PairingResult(false, "No."); };
        var offer = await OfferAsync();
        var pairing = offer.ConnectCommand.ExecuteAsync(null);
        await Eventually.TrueAsync(() => offer.IsAskingAboutPin, "the question");
        offer.DismissCommand.Execute(null);
        await pairing;
        Assert.False(answer);
    });

    [Fact]
    public async Task Disposing_StopsEverything()
    {
        await OnUiThread(_ => Task.CompletedTask);
        Assert.True(_nearby.IsDisposed);
    }
}
