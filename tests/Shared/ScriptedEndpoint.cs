using OpenSSC.Core.Catalog;
using OpenSSC.Core.Devices;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Testing;

/// <summary>A paired device whose Bluetooth link and control channel the test controls.</summary>
public sealed class ScriptedEndpoint(string name = "WH-1000XM5", bool connected = true) : IDeviceEndpoint
{
    private bool _isConnected = connected;
    private int _opens;

    /// <summary>Answers each attempt to open the control channel; gets the attempt's number, from 1.</summary>
    public Func<int, CancellationToken, Task<OpenedTransport>> Open { get; set; } =
        (_, _) => throw new InvalidOperationException("No connection could be made because the target machine actively refused it.");

    /// <summary>How many times the control channel has been asked for.</summary>
    public int Opens => Volatile.Read(ref _opens);

    public string Id => $"scripted:{Name}";
    public string Name { get; } = name;
    public ModelInfo? Model { get; } = ModelCatalog.Match(name);
    public string? Address => "00:00:5E:00:53:01";
    public bool IsConnected => _isConnected;

    public event EventHandler? ConnectionChanged;
    public event EventHandler? ChannelOffered;
    public event EventHandler? NameChanged { add { } remove { } }

    public void SetConnected(bool connected)
    {
        _isConnected = connected;
        ConnectionChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The device opens a control channel itself.</summary>
    public void OfferChannel() => ChannelOffered?.Invoke(this, EventArgs.Empty);

    public Task<OpenedTransport> OpenControlTransportAsync(CancellationToken cancellationToken) =>
        Open(Interlocked.Increment(ref _opens), cancellationToken);

    public static Task<OpenedTransport> Opened(IByteTransport transport, ControlProtocol protocol = ControlProtocol.SoundConnect) =>
        Task.FromResult(new OpenedTransport(transport, TransportKind.Simulated, null, "Scripted") { Protocol = protocol });
}
