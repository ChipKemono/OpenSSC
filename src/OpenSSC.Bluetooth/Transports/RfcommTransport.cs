using System.Runtime.InteropServices.WindowsRuntime;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;
using Windows.Storage.Streams;

namespace OpenSSC.Bluetooth.Transports;

/// <summary>The control channel over a Bluetooth Classic RFCOMM socket (spec §2.1).</summary>
public sealed class RfcommTransport : IByteTransport
{
    private readonly StreamSocket _socket;
    private readonly IInputStream _input;
    private readonly IOutputStream _output;

    private RfcommTransport(StreamSocket socket)
    {
        _socket = socket;
        _input = socket.InputStream;
        _output = socket.OutputStream;
    }

    /// <summary>
    /// Finds the Sony control service in the device's SDP records (generation 2 or 1, either UUID
    /// spelling) and opens a socket to it. Cached records are tried first so a device that is
    /// switched off is never paged just to look at them.
    /// </summary>
    public static async Task<OpenedTransport> ConnectAsync(BluetoothDevice device, CancellationToken ct)
    {
        var (service, generation) = await FindServiceAsync(device, BluetoothCacheMode.Cached, ct)
                                    ?? await FindServiceAsync(device, BluetoothCacheMode.Uncached, ct)
                                    ?? throw new ControlServiceNotFoundException($"{device.Name} doesn't offer the Sony settings service over Bluetooth Classic.");

        var socket = new StreamSocket();
        try
        {
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
        }
        catch
        {
            socket.Dispose();
            throw;
        }

        Log.Info($"[{device.Name}] RFCOMM open (generation {(int)generation} service)");
        return new OpenedTransport(new RfcommTransport(socket), TransportKind.Rfcomm, generation, "Bluetooth Classic (RFCOMM)");
    }

    /// <summary>Returns the generation of the control service in the cached SDP records, if any.</summary>
    public static async Task<ProtocolGeneration?> DetectCachedServiceAsync(BluetoothDevice device)
    {
        try
        {
            return (await FindServiceAsync(device, BluetoothCacheMode.Cached, CancellationToken.None))?.Generation;
        }
        catch (Exception ex)
        {
            Log.Warn($"[{device.Name}] SDP lookup failed: {ex.Message}");
            return null;
        }
    }

    private static async Task<(RfcommDeviceService Service, ProtocolGeneration Generation)?> FindServiceAsync(
        BluetoothDevice device, BluetoothCacheMode mode, CancellationToken ct)
    {
        foreach (var (uuid, generation) in ControlServiceIds.RfcommServices)
        {
            var result = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(uuid), mode).AsTask(ct);
            if (result.Error == BluetoothError.Success && result.Services.Count > 0)
                return (result.Services[0], generation);
        }
        return null;
    }

    public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var winBuffer = new Windows.Storage.Streams.Buffer((uint)buffer.Length);
        var read = await _input.ReadAsync(winBuffer, winBuffer.Capacity, InputStreamOptions.Partial).AsTask(cancellationToken).ConfigureAwait(false);
        if (read.Length == 0) return 0;
        var bytes = read.ToArray();
        bytes.CopyTo(buffer);
        return bytes.Length;
    }

    public async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        await _output.WriteAsync(data.ToArray().AsBuffer()).AsTask(cancellationToken).ConfigureAwait(false);
        await _output.FlushAsync().AsTask(cancellationToken).ConfigureAwait(false);
    }

    public ValueTask DisposeAsync()
    {
        try { _socket.Dispose(); } catch { /* already closed */ }
        return ValueTask.CompletedTask;
    }
}

/// <summary>The device has no Sony control service in its SDP records, so RFCOMM can't be used at all.</summary>
public sealed class ControlServiceNotFoundException(string message) : Exception(message);
