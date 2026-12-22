using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace OpenSSC.Bluetooth.Transports;

/// <summary>
/// Accepts control channels opened by the device. Some Music Centre devices look for a service on
/// the phone or PC they are connected to and open the channel themselves. The service is offered
/// only once a paired Sony device might need it, and only channels from
/// devices that asked for one (<see cref="Accept"/>) are kept.
/// </summary>
public sealed class MusicCentreListener : IDisposable
{
    private const uint SdpServiceNameAttribute = 0x0100;
    private const byte SdpTextType = (4 << 3) | 5; // text, with a one-byte length

    private readonly object _gate = new();
    private readonly Dictionary<ulong, Action> _accepted = [];
    private readonly Dictionary<ulong, StreamSocket> _waiting = [];
    private RfcommServiceProvider? _provider;
    private StreamSocketListener? _listener;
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

    private void Withdraw()
    {
        try { _provider?.StopAdvertising(); } catch { /* already stopped */ }
        _listener?.Dispose();
        _provider = null;
        _listener = null;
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
            if (_waiting.Remove(address, out var socket)) socket.Dispose();
    }

    /// <summary>Takes the channel this device opened, or null if it hasn't opened one.</summary>
    public OpenedTransport? Take(ulong address)
    {
        StreamSocket? socket;
        lock (_gate)
            if (!_waiting.Remove(address, out socket)) return null;
        return new OpenedTransport(new RfcommTransport(socket), TransportKind.Rfcomm, null, "Bluetooth Classic (RFCOMM, opened by the device)")
        {
            Protocol = ControlProtocol.MusicCentreTandem,
        };
    }

    private async Task StartAsync()
    {
        lock (_gate)
        {
            if (_starting || _disposed || _provider is not null) return;
            _starting = true;
        }
        RfcommServiceProvider? provider = null;
        StreamSocketListener? listener = null;
        try
        {
            provider = await RfcommServiceProvider.CreateAsync(RfcommServiceId.FromUuid(ControlServiceIds.MusicCentreHost));
            listener = new StreamSocketListener();
            listener.ConnectionReceived += OnConnectionReceived;
            await listener.BindServiceNameAsync(provider.ServiceId.AsString(), SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication);
            lock (_gate)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                // Music Center registers under this name; a device may look for it.
                var name = Encoding.UTF8.GetBytes("com.sony.songpal.tandem");
                byte[] attribute = [SdpTextType, (byte)name.Length, .. name];
                provider.SdpRawAttributes[SdpServiceNameAttribute] = attribute.AsBuffer();
                provider.StartAdvertising(listener);
                (_provider, _listener) = (provider, listener);
            }
            Log.Info("Offering the Music Centre service to paired Sony devices");
        }
        catch (Exception ex)
        {
            // Not fatal: devices that offer a service of their own don't need this one.
            listener?.Dispose();
            if (!_disposed) Log.Warn($"Couldn't offer the Music Centre service: {ex.Message}");
        }
        finally
        {
            lock (_gate) _starting = false;
        }
    }

    private void OnConnectionReceived(StreamSocketListener sender, StreamSocketListenerConnectionReceivedEventArgs args)
    {
        var socket = args.Socket;
        string remote = socket.Information.RemoteAddress?.RawName ?? "";
        Action? arrived = null;
        lock (_gate)
        {
            if (!_disposed && BluetoothAddressFormat.TryParse(remote, out ulong address) && _accepted.TryGetValue(address, out arrived))
            {
                if (_waiting.Remove(address, out var earlier)) earlier.Dispose();
                _waiting[address] = socket;
            }
        }
        if (arrived is null)
        {
            Log.Info("Closed a Music Centre channel from a device that isn't listed");
            socket.Dispose();
            return;
        }
        Log.Info("A device opened a Music Centre channel to this PC");
        arrived();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Withdraw();
            foreach (var socket in _waiting.Values) socket.Dispose();
            _waiting.Clear();
            _accepted.Clear();
        }
    }
}
