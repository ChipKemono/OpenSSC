using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.ViewModels.Features;

namespace OpenSSC.AppTests;

/// <summary>
/// The device side of a single card, for tests that need no simulated device: it records what the card
/// sends and answers when the test says so. Replies reach a card through <see cref="FeatureViewModel.Receive"/>.
/// </summary>
internal sealed class FakeChannel(ProtocolGeneration generation, params byte[] table1Capabilities) : IDeviceChannel
{
    public List<string> Sent { get; } = [];

    /// <summary>Completes when the device has acknowledged a message. Acknowledges at once unless a test replaces it.</summary>
    public Func<Task<bool>> Acknowledge { get; set; } = () => Task.FromResult(true);

    /// <summary>What a request gets back.</summary>
    public Func<Task<ProtocolMessage?>> Answer { get; set; } = () => Task.FromResult<ProtocolMessage?>(null);

    public ProtocolGeneration Generation => generation;
    public CapabilitySet Capabilities { get; } = new(table1Capabilities.Select(id => new Capability(ControlTable.Table1, id, 0)), isKnown: true);

    public FeatureContext Context(TimeProvider? time = null) =>
        new(this, DeviceIdentity.Empty, null, "Test device", new FakeDialogs(), _ => { }, null, time);

    public Task<bool> SendAsync(ControlTable table, byte[] payload, CancellationToken cancellationToken = default)
    {
        Sent.Add(Convert.ToHexString(payload));
        return Acknowledge();
    }

    public async Task<ProtocolMessage?> RequestAsync(ControlTable table, byte[] payload, Func<ProtocolMessage, bool> isReply,
        TimeSpan? timeout = null, CancellationToken cancellationToken = default) =>
        await SendAsync(table, payload, cancellationToken) ? await Answer() : null;
}
