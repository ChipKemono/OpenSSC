using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Bluetooth.Transports;

/// <summary>
/// Accepts control channels opened by the device. Some Music Centre devices look for a service on
/// the phone or PC they are connected to and open the channel themselves. The service is offered
/// only once a paired Sony device might need it, and only channels from
/// devices that asked for one (<see cref="Accept"/>) are kept.
/// </summary>
public sealed partial class MusicCentreListener : IDisposable
{
    /// <summary>Music Center registers under this name; a device may look for it.</summary>
    private const string ServiceName = "com.sony.songpal.tandem";

    private readonly object _gate = new();
    private readonly Dictionary<ulong, Action> _accepted = [];
    private readonly Dictionary<ulong, IByteTransport> _waiting = [];
    private bool _starting, _disposed;

    /// <summary>
    /// Keeps channels from this address, and calls <paramref name="arrived"/> (on any thread) when
    /// one opens. Starts offering the service if it isn't offered yet.
    /// </summary>
    public void Accept(ulong address, Action arrived)
    {
        lock (_gate) _accepted[address] = arrived;
        StartAsync().LogFailure("Offering the Music Centre service");
    }

    /// <summary>Offers the service anew, after the Bluetooth radio was off or when it couldn't be offered before.</summary>
    public void OfferAgain()
    {
        lock (_gate)
        {
            if (_starting || _disposed || _accepted.Count == 0) return;
            Withdraw();
        }
        StartAsync().LogFailure("Offering the Music Centre service");
    }

    /// <summary>Stops keeping channels from this address.</summary>
    public void Forget(ulong address)
    {
        lock (_gate) _accepted.Remove(address);
        Drop(address);
    }

    /// <summary>Closes a channel nobody has taken, for example because the device disconnected.</summary>
    public void Drop(ulong address)
    {
        lock (_gate)
            if (_waiting.Remove(address, out var channel)) Close(channel);
    }

    /// <summary>Takes the channel this device opened, or null if it hasn't opened one.</summary>
    public OpenedTransport? Take(ulong address)
    {
        IByteTransport? channel;
        lock (_gate)
            if (!_waiting.Remove(address, out channel)) return null;
        return new OpenedTransport(channel, TransportKind.Rfcomm, null, "Bluetooth Classic (RFCOMM, opened by the device)")
        {
            Protocol = ControlProtocol.MusicCentreTandem,
        };
    }

    /// <summary>A device opened a channel. It is kept until someone takes it, or closed when nobody asked for it.</summary>
    /// <param name="address">Null when the system didn't say which device it is.</param>
    private void Arrive(ulong? address, IByteTransport channel)
    {
        Action? arrived = null;
        lock (_gate)
        {
            if (!_disposed && address is { } known && _accepted.TryGetValue(known, out arrived))
            {
                if (_waiting.Remove(known, out var earlier)) Close(earlier);
                _waiting[known] = channel;
            }
        }
        if (arrived is null)
        {
            Log.Info("Closed a Music Centre channel from a device that isn't listed");
            Close(channel);
            return;
        }
        Log.Info("A device opened a Music Centre channel to this PC");
        arrived();
    }

    /// <summary>An RFCOMM channel closes at once.</summary>
    private static void Close(IByteTransport channel) => channel.DisposeAsync().AsTask().LogFailure("Closing a Music Centre channel");

    /// <summary>Stops offering the service. Call with the lock held.</summary>
    private partial void Withdraw();

    /// <summary>Offers the service, unless it is offered already.</summary>
    private partial Task StartAsync();

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Withdraw();
            foreach (var channel in _waiting.Values) Close(channel);
            _waiting.Clear();
            _accepted.Clear();
        }
    }
}
