using System.Net.Sockets;
using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Transport;

namespace OpenSSC.Bluetooth.Transports;

/// <summary>The control channel over a Bluetooth Classic RFCOMM socket (spec §2.1), opened by BlueZ.</summary>
public sealed class RfcommTransport : IByteTransport
{
    private readonly Socket _socket;

    internal RfcommTransport(Socket socket) => _socket = socket;

    /// <summary>
    /// Finds the Sony control service in the device's SDP records (Sound Connect or Music Centre,
    /// either UUID spelling) and opens a socket to it.
    /// </summary>
    internal static async Task<OpenedTransport> ConnectAsync(BlueZBus bus, string path, CancellationToken ct)
    {
        var device = bus.Device(path) ?? throw new ControlChannelException("The device isn't paired any more.");
        if (FindService(device) is not { } kind)
        {
            // BlueZ reads the services while pairing, and again on the first connection when that failed.
            throw device.Services.Count > 0 || device.ServicesResolved
                ? new ControlServiceNotFoundException($"{device.Name} doesn't offer the Sony settings service over Bluetooth Classic.")
                : new ControlChannelException("The device hasn't sent its list of Bluetooth services yet.");
        }

        var transport = await bus.Profiles.ConnectAsync(device, kind.Uuid, ct).ConfigureAwait(false);
        Log.Info($"[{device.Name}] RFCOMM open ({kind})");
        return new OpenedTransport(transport, TransportKind.Rfcomm, kind.Generation, "Bluetooth Classic (RFCOMM)")
        {
            Protocol = kind.Protocol,
        };
    }

    /// <summary>Returns the control service among the services BlueZ has cached, if any.</summary>
    internal static ControlServiceIds.RfcommService? FindService(BlueZDevice device) =>
        ControlServiceIds.RfcommServices.FirstOrDefault(s => device.Services.Contains(s.Uuid));

    public ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken) =>
        _socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken);

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        while (data.Length > 0)
            data = data[await _socket.SendAsync(data, SocketFlags.None, cancellationToken).ConfigureAwait(false)..];
    }

    /// <summary>
    /// Ends the channel for the device too. BlueZ keeps a copy of the socket, so only closing ours would
    /// leave the channel open, and no other app could connect to the device's settings.
    /// </summary>
    internal void Close()
    {
        try { _socket.Shutdown(SocketShutdown.Both); }
        catch (Exception ex) when (ex is SocketException or ObjectDisposedException) { /* already closed */ }
        _socket.Dispose();
    }

    public ValueTask DisposeAsync()
    {
        Close();
        return ValueTask.CompletedTask;
    }
}
