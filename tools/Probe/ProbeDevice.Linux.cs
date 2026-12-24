using OpenSSC.Bluetooth.BlueZ;
using OpenSSC.Bluetooth.Transports;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Transport;

/// <summary>A paired device, through BlueZ.</summary>
internal sealed class ProbeDevice(BlueZDevice device)
{
    public string Name => device.Name ?? "";
    public ulong Address => device.Address;
    public string Status => device.IsConnected ? "Connected" : "Disconnected";

    public static async Task<ProbeDevice?> FindAsync(string name)
    {
        await BlueZBus.Shared.StartAsync();
        var paired = BlueZBus.Shared.Devices.Where(d => d is { IsPaired: true, IsClassic: true }).ToList();
        if (paired.Find(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase)) is { } device) return new ProbeDevice(device);
        Console.WriteLine($"No paired device named \"{name}\". Paired: {string.Join(", ", paired.Select(d => d.Name))}");
        return null;
    }

    /// <summary>BlueZ keeps one list for every kind of service, and reads it from the device when it connects.</summary>
    public Task<IReadOnlyList<Guid>> ListServicesAsync()
    {
        Console.WriteLine($"{device.Services.Count} services, as BlueZ remembers them");
        return Task.FromResult(device.Services);
    }

    public Task<OpenedTransport> ConnectAsync(CancellationToken ct) => RfcommTransport.ConnectAsync(BlueZBus.Shared, device.Path, ct);

    public async Task<IByteTransport> ConnectToServiceAsync(Guid service, CancellationToken ct) =>
        await BlueZBus.Shared.Profiles.ConnectAsync(device, service, ct);
}
