using OpenSSC.Core.Messages;
using OpenSSC.Services;

namespace OpenSSC.ViewModels.Features.Connections;

/// <summary>
/// The Google Fast Pair card on every device's Connections tab. Fast Pair pop-ups are an app-wide
/// setting: when any supported Sony device is in pairing mode near this PC, OpenSSC offers to
/// connect it, as phones do.
/// </summary>
public sealed class FastPairCardViewModel : FeatureViewModel
{
    public FastPairCardViewModel(FeatureContext context, AppSettings settings)
        : base(context, FeatureSection.Connections, "Google Fast Pair", Glyphs.Bluetooth)
    {
        Settings = settings;
        Description = "When a Sony device is in pairing mode near this PC, OpenSSC offers to connect it";
        IsAvailable = true;
    }

    public AppSettings Settings { get; }

    public override IEnumerable<OutgoingMessage> InitialQueries() => [];

    protected override void OnMessage(ProtocolMessage message) { }
}
