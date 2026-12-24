using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Transport;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

/// <summary>A paired device, through Windows.</summary>
internal sealed class ProbeDevice(BluetoothDevice device)
{
    public string Name => device.Name;
    public ulong Address => device.BluetoothAddress;
    public string Status => device.ConnectionStatus.ToString();

    public static async Task<ProbeDevice?> FindAsync(string name)
    {
        var infos = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true));
        var info = infos.FirstOrDefault(i => i.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (info is null)
        {
            Console.WriteLine($"No paired device named \"{name}\". Paired: {string.Join(", ", infos.Select(i => i.Name))}");
            return null;
        }
        if (await BluetoothDevice.FromIdAsync(info.Id) is { } device) return new ProbeDevice(device);
        Console.WriteLine($"Windows can't open \"{info.Name}\". Is Bluetooth on?");
        return null;
    }

    public async Task<IReadOnlyList<Guid>> ListServicesAsync()
    {
        var found = await device.GetRfcommServicesAsync(BluetoothCacheMode.Uncached);
        if (found.Services.Count == 0)
        {
            Console.WriteLine("The device didn't answer; showing what Windows remembers from pairing.");
            found = await device.GetRfcommServicesAsync(BluetoothCacheMode.Cached);
        }
        Console.WriteLine($"{found.Services.Count} RFCOMM services ({found.Error})");
        return [.. found.Services.Select(s => s.ServiceId.Uuid)];
    }

    public Task<OpenedTransport> ConnectAsync(CancellationToken ct) => RfcommTransport.ConnectAsync(device, ct);

    public Task<IByteTransport> ConnectToServiceAsync(Guid service, CancellationToken ct) => RfcommTransport.ConnectToServiceAsync(device, service, ct);
}
