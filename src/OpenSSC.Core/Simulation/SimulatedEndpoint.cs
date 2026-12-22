using System.Globalization;
using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.Simulation;

/// <summary>A paired-device stand-in backed by a <see cref="SimulatedDevice"/>.</summary>
public sealed class SimulatedEndpoint : IDeviceEndpoint
{
    private bool _isConnected;

    public SimulatedEndpoint(string name, SimulatedDevice device, bool connected = true, string? address = null)
    {
        Name = name;
        Device = device;
        Model = ModelCatalog.Match(name);
        Address = address ?? "00:00:5E:00:53:" + ((uint)name.GetHashCode() % 256).ToString("X2", CultureInfo.InvariantCulture);
        Id = $"simulated:{name}";
        _isConnected = connected;
    }

    public SimulatedDevice Device { get; }
    public string Id { get; }
    public string Name { get; }
    public ModelInfo? Model { get; }
    public string? Address { get; }
    public bool IsConnected => _isConnected;

    public event EventHandler? ConnectionChanged;
    public event EventHandler? ChannelOffered { add { } remove { } }
    public event EventHandler? NameChanged { add { } remove { } }

    /// <summary>Simulates the device connecting to or disconnecting from this PC.</summary>
    public void SetConnected(bool connected)
    {
        if (_isConnected == connected) return;
        _isConnected = connected;
        if (!connected) Device.CloseChannel();
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken)
    {
        if (!_isConnected) throw new InvalidOperationException("The simulated device is not connected.");
        return Task.FromResult(new OpenedTransport(Device.Connect(), TransportKind.Simulated, Device.Generation, "Simulated")
        {
            Protocol = Device.Protocol,
        });
    }
}
