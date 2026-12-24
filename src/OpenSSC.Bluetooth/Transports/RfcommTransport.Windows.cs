using System.Runtime.InteropServices.WindowsRuntime;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Devices;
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

    internal RfcommTransport(StreamSocket socket)
    {
        _socket = socket;
        _input = socket.InputStream;
        _output = socket.OutputStream;
    }

    /// <summary>
    /// Finds the Sony control service in the device's SDP records (Sound Connect or Music Centre,
    /// either UUID spelling) and opens a socket to it. Tries the records Windows has cached first, and
    /// asks the device for them only when the service isn't there.
    /// </summary>
    public static async Task<OpenedTransport> ConnectAsync(BluetoothDevice device, CancellationToken ct)
    {
        var (service, kind) = await FindServiceAsync(device, BluetoothCacheMode.Cached, ct)
                                    ?? await FindServiceAsync(device, BluetoothCacheMode.Uncached, ct)
                                    ?? throw new ControlServiceNotFoundException($"{device.Name} doesn't offer the Sony settings service over Bluetooth Classic.");

        var socket = await OpenSocketAsync(service, ct);
        Log.Info($"[{device.Name}] RFCOMM open ({kind})");
        return new OpenedTransport(new RfcommTransport(socket), TransportKind.Rfcomm, kind.Generation, "Bluetooth Classic (RFCOMM)")
        {
            Protocol = kind.Protocol,
        };
    }

    /// <summary>Opens a socket to any RFCOMM service, for the developer probe to try one out.</summary>
    public static async Task<IByteTransport> ConnectToServiceAsync(BluetoothDevice device, Guid uuid, CancellationToken ct)
    {
        var result = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(uuid), BluetoothCacheMode.Uncached).AsTask(ct);
        if (result.Services.Count == 0) throw new ControlServiceNotFoundException($"{device.Name} has no service {uuid}.");
        return new RfcommTransport(await OpenSocketAsync(result.Services[0], ct));
    }

    private static async Task<StreamSocket> OpenSocketAsync(RfcommDeviceService service, CancellationToken ct)
    {
        var socket = new StreamSocket();
        try
        {
            await socket.ConnectAsync(service.ConnectionHostName, service.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Returns the control service in the cached SDP records, if any.</summary>
    public static async Task<ControlServiceIds.RfcommService?> DetectCachedServiceAsync(BluetoothDevice device)
    {
        try
        {
            return (await FindServiceAsync(device, BluetoothCacheMode.Cached, CancellationToken.None))?.Kind;
        }
        catch (Exception ex)
        {
            Log.Warn($"[{device.Name}] SDP lookup failed: {ex.Message}");
            return null;
        }
    }

    private static async Task<(RfcommDeviceService Service, ControlServiceIds.RfcommService Kind)?> FindServiceAsync(
        BluetoothDevice device, BluetoothCacheMode mode, CancellationToken ct)
    {
        BluetoothError? error = null;
        bool anyAnswer = false;
        foreach (var kind in ControlServiceIds.RfcommServices)
        {
            var result = await device.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(kind.Uuid), mode).AsTask(ct);
            if (result.Error == BluetoothError.Success && result.Services.Count > 0)
                return (result.Services[0], kind);
            if (result.Error == BluetoothError.Success) anyAnswer = true;
            else error = result.Error;
        }

        // Not being able to ask is different from there being no service: it can pass.
        if (error is not null) Log.Warn($"[{device.Name}] SDP lookup ({mode}): {error}");
        if (error is not null && !anyAnswer && mode == BluetoothCacheMode.Uncached)
            throw new ControlChannelException("Windows couldn't read the device's list of Bluetooth services.");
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
