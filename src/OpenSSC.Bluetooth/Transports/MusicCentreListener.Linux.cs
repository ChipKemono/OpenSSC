using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Diagnostics;

namespace OpenSSC.Bluetooth.Transports;

public sealed partial class MusicCentreListener
{
    private readonly BlueZBus _bus;
    private bool _offered;

    public MusicCentreListener() : this(BlueZBus.Shared) { }

    internal MusicCentreListener(BlueZBus bus) => _bus = bus;

    private partial void Withdraw()
    {
        if (_offered) _bus.Profiles.Withdraw(ControlServiceIds.MusicCentreHost);
        _offered = false;
    }

    private async partial Task StartAsync()
    {
        lock (_gate)
        {
            if (_starting || _disposed || _offered) return;
            _starting = true;
        }
        bool offered = false;
        try
        {
            await _bus.StartAsync().ConfigureAwait(false);
            await _bus.Profiles.OfferAsync(ControlServiceIds.MusicCentreHost, ServiceName,
                (device, channel) => Arrive(_bus.Device(device)?.Address, channel)).ConfigureAwait(false);
            offered = true;
            Log.Info("Offering the Music Centre service to paired Sony devices");
        }
        catch (Exception ex)
        {
            // Not fatal: devices that offer a service of their own don't need this one.
            if (!_disposed) Log.Warn($"Couldn't offer the Music Centre service: {ex.Message}");
        }
        finally
        {
            lock (_gate)
            {
                _starting = false;
                _offered = offered;
                if (_disposed) Withdraw();
            }
        }
    }
}
