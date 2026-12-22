using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Power;

/// <summary>USB-port moisture detection (generation 2 table 2 power group, sub-function 0x02, capability 0x23).</summary>
public sealed partial class UsbPortViewModel : FeatureViewModel
{
    private static readonly SettingAddress Address = new(ControlTable.Table2, MessageGroups.Gen2Table2.Power, 0x02);

    public UsbPortViewModel(FeatureContext context)
        : base(context, FeatureSection.Power, "USB port", Glyphs.Usb)
    {
        IsExperimental = true;
    }

    public static bool AppliesTo(FeatureContext c) => c.IsGen2 && c.Capabilities.Has(ControlTable.Table2, 0x23);

    [ObservableProperty] private bool _moistureDetected;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(Address.Table, Address.Build(Operation.StatusQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (!Address.IsStatus(message) || !message.HasBytes(3)) return;
        MoistureDetected = message[2] == SpeakerValues.UsbMoistureDetected;
        Description = MoistureDetected
            ? "Moisture detected in the USB port. Let it dry before charging."
            : "Dry and ready to charge";
        IsAvailable = true;
    }
}
