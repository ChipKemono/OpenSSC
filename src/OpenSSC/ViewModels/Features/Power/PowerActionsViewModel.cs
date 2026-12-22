using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Power;

/// <summary>
/// Turn the device off, and reset its settings (spec §4.9 "power off", §5.7 "reset type").
/// Power off: generation 2 power-group status set, sub-function 0x03, value 0x01; generation 1
/// message 0x22. Reset (generation 2 system sub-function 0x09) is sent as a status set, which
/// is inferred, so it is offered only on devices that declare it and marked experimental.
/// </summary>
public sealed partial class PowerActionsViewModel : FeatureViewModel
{
    private static readonly SettingAddress ResetAddress = new(ControlTable.Table1, MessageGroups.Gen2Table1.System, 0x09);

    public PowerActionsViewModel(FeatureContext context)
        : base(context, FeatureSection.Power, "Power and reset", Glyphs.Power)
    {
        Description = "Turn the device off, or return its settings to the factory defaults";
        CanPowerOff = context.IsGen2
            ? context.Capabilities.Has(ControlTable.Table1, 0x23)
            : context.Capabilities.Has(ControlTable.Table1, 0x21);
        CanReset = context.IsGen2 && context.Capabilities.Has(ControlTable.Table1, 0xF9);
        IsAvailable = CanPowerOff || CanReset;
    }

    public static bool AppliesTo(FeatureContext c) =>
        c.Capabilities.HasAny(ControlTable.Table1, c.IsGen2 ? [0x23, 0xF9] : [0x21]);

    public bool CanPowerOff { get; }
    public bool CanReset { get; }

    public override IEnumerable<OutgoingMessage> InitialQueries() => [];

    protected override void OnMessage(ProtocolMessage message) { }

    [RelayCommand]
    private async Task PowerOffAsync()
    {
        if (!await Context.Dialogs.ConfirmAsync($"Turn off {Context.DeviceName}?",
                "It disconnects from all your devices. Turn it on again with its power button.", "Turn off", cancellationToken: Context.SessionEnded))
            return;
        byte[] payload = Context.IsGen2
            ? new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Power, 0x03).Build(Operation.StatusSet, PowerValues.PowerOffUser)
            : [MessageGroups.Gen1Table1.PowerOff, 0x00, PowerValues.PowerOffUser];
        Send(ControlTable.Table1, payload);
    }

    [RelayCommand]
    private async Task ResetSettingsAsync()
    {
        if (!await Context.Dialogs.ConfirmAsync($"Reset settings on {Context.DeviceName}?",
                "Sound, noise control and button settings go back to their defaults. Paired devices are kept.", "Reset settings", cancellationToken: Context.SessionEnded))
            return;
        Send(ResetAddress.Table, ResetAddress.Build(Operation.StatusSet, ControlValues.ResetSettingsOnly));
    }

    [RelayCommand]
    private async Task FactoryResetAsync()
    {
        if (!await Context.Dialogs.ConfirmAsync($"Factory reset {Context.DeviceName}?",
                "Every setting and every paired device is erased, including this PC. You'll need to pair it again from Bluetooth settings. This can't be undone.",
                "Factory reset", cancellationToken: Context.SessionEnded))
            return;
        Send(ResetAddress.Table, ResetAddress.Build(Operation.StatusSet, ControlValues.ResetFactory));
    }
}
