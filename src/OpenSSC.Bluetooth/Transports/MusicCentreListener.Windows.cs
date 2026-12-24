using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using OpenSSC.Core.Diagnostics;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace OpenSSC.Bluetooth.Transports;

public sealed partial class MusicCentreListener
{
    private const uint SdpServiceNameAttribute = 0x0100;
    private const byte SdpTextType = (4 << 3) | 5; // text, with a one-byte length

    private RfcommServiceProvider? _provider;
    private StreamSocketListener? _listener;

    private partial void Withdraw()
    {
        try { _provider?.StopAdvertising(); } catch { /* already stopped */ }
        _listener?.Dispose();
        _provider = null;
        _listener = null;
    }

    private async partial Task StartAsync()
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
                var name = Encoding.UTF8.GetBytes(ServiceName);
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
        string remote = args.Socket.Information.RemoteAddress?.RawName ?? "";
        Arrive(BluetoothAddressFormat.TryParse(remote, out ulong address) ? address : null, new RfcommTransport(args.Socket));
    }
}
