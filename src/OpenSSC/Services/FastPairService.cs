using OpenSSC.Bluetooth.FastPair;
using OpenSSC.Core.Diagnostics;
using OpenSSC.ViewModels;

namespace OpenSSC.Services;

/// <summary>
/// Google Fast Pair for every supported Sony model: when a device in pairing mode advertises
/// nearby, find it, and offer to pair it in a pop-up, as an Android phone would. Pairing goes
/// through Windows. The model ID → model mapping is learned from successful pairings, so the next
/// pop-up for the same model can pick the right device even if several are nearby.
/// </summary>
public sealed class FastPairService : IDisposable
{
    private static readonly TimeSpan SearchCooldown = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan OfferCooldown = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(20);

    private readonly SynchronizationContext _ui = SynchronizationContext.Current ?? new SynchronizationContext();
    private readonly AppSettings _settings;
    private readonly FastPairScanner _scanner = new();
    private readonly Dictionary<string, DateTime> _offered = new();
    private DateTime _lastSearch = DateTime.MinValue;
    private bool _searching;
    private bool _paused;

    public FastPairService(AppSettings settings)
    {
        _settings = settings;
        _scanner.DiscoverableDeviceSeen += advert => _ui.Post(_ => _ = OnAdvertAsync(advert), null);
        settings.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(AppSettings.FastPairPopups)) Apply();
        };
    }

    /// <summary>Raised on the UI thread with a device ready to be offered.</summary>
    public event Action<NearbyDeviceViewModel>? DeviceOffered;

    /// <summary>Stops scanning for now without changing the user's setting.</summary>
    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        if (_settings.FastPairPopups) Log.Info(paused ? "Fast Pair paused while a Music Centre device is connected" : "Fast Pair resumed");
        Apply();
    }

    public void Apply()
    {
        if (_settings.FastPairPopups && !_paused) _scanner.Start();
        else _scanner.Stop();
    }

    private async Task OnAdvertAsync(FastPairAdvertisement advert)
    {
        if (_searching || DateTime.UtcNow - _lastSearch < SearchCooldown || !_settings.FastPairPopups || _paused) return;
        _searching = true;
        _lastSearch = DateTime.UtcNow;
        string? known = advert.ModelId is { } id && _settings.FastPairModels.TryGetValue(id, out var model) ? model : null;
        Log.Info($"Fast Pair: device in pairing mode, model 0x{advert.ModelId} \"{advert.LocalName}\" ({advert.Rssi} dBm){(known is null ? "" : $", previously {known}")}");
        try
        {
            var found = await NearbyDeviceFinder.FindAsync(advert, known, SearchTime);
            if (found is null)
            {
                Log.Info("Fast Pair: no unpaired Sony device found nearby");
                return;
            }
            if (_offered.TryGetValue(found.Id, out var when) && DateTime.UtcNow - when < OfferCooldown) return;
            _offered[found.Id] = DateTime.UtcNow;
            DeviceOffered?.Invoke(new NearbyDeviceViewModel(found, OnPaired));
        }
        catch (Exception ex)
        {
            Log.Error("Fast Pair search failed", ex);
        }
        finally
        {
            _searching = false;
        }
    }

    private void OnPaired(NearbyDevice device)
    {
        if (device.FastPairModelId is { } id && device.Model is { } model)
            _settings.RememberFastPairModel(id, model.Model);
    }

    public void Dispose() => _scanner.Dispose();
}
