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
    private readonly INearbyDevices _nearby;
    private readonly TimeProvider _time;
    private readonly Dictionary<string, DateTimeOffset> _offered = new();
    private DateTimeOffset _lastSearch = DateTimeOffset.MinValue;
    private CancellationTokenSource? _search;
    private bool _paused;

    public FastPairService(AppSettings settings, INearbyDevices nearby, TimeProvider? time = null)
    {
        _settings = settings;
        _nearby = nearby;
        _time = time ?? TimeProvider.System;
        nearby.DiscoverableDeviceSeen += advert => _ui.Post(_ => OnAdvertAsync(advert).LogFailure("Fast Pair search"), null);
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

    private bool IsWanted => _settings.FastPairPopups && !_paused;

    public void Apply()
    {
        if (IsWanted)
        {
            _nearby.StartScanning();
            return;
        }
        _nearby.StopScanning();
        _search?.Cancel();
    }

    private async Task OnAdvertAsync(FastPairAdvertisement advert)
    {
        var now = _time.GetUtcNow();
        if (_search is not null || now - _lastSearch < SearchCooldown || !IsWanted) return;
        using var search = _search = new CancellationTokenSource();
        _lastSearch = now;
        string? known = advert.ModelId is { } id && _settings.FastPairModels.TryGetValue(id, out var model) ? model : null;
        Log.Info($"Fast Pair: device in pairing mode, model 0x{advert.ModelId} ({advert.Rssi} dBm){(known is null ? "" : $", previously {known}")}");
        try
        {
            var found = await _nearby.FindAsync(advert, known, SearchTime, search.Token);
            if (search.IsCancellationRequested) return; // paused or turned off meanwhile
            if (found is null)
            {
                Log.Info("Fast Pair: no unpaired Sony device found nearby");
                return;
            }
            if (_offered.TryGetValue(found.Id, out var when) && _time.GetUtcNow() - when < OfferCooldown) return;
            _offered[found.Id] = _time.GetUtcNow();
            DeviceOffered?.Invoke(new NearbyDeviceViewModel(found, _nearby, OnPaired));
        }
        catch (OperationCanceledException) { }
        finally
        {
            _search = null;
        }
    }

    private void OnPaired(NearbyDevice device)
    {
        if (device.FastPairModelId is { } id && device.Model is { } model)
            _settings.RememberFastPairModel(id, model.Model);
    }

    public void Dispose()
    {
        _search?.Cancel();
        _nearby.Dispose();
    }
}
