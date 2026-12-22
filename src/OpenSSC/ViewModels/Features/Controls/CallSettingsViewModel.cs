using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;

namespace OpenSSC.ViewModels.Features.Controls;

/// <summary>
/// Call settings (generation 2 system sub-function 0x08, capability 0xF8): how loudly you hear
/// your own voice, and the call volume. Maximums come from the capability reply.
/// </summary>
public sealed partial class CallSettingsViewModel : FeatureViewModel
{
    private static readonly SettingAddress Address = new(ControlTable.Table1, MessageGroups.Gen2Table1.System, 0x08);
    private readonly Debouncer _write;
    private ProtocolMessage? _last;

    public CallSettingsViewModel(FeatureContext context)
        : base(context, FeatureSection.Controls, "Calls", Glyphs.Call)
    {
        Description = "Hear your own voice during calls, and set the call volume";
        IsExperimental = true;
        _write = Debounce(TimeSpan.FromMilliseconds(250), Write);
    }

    public static bool AppliesTo(FeatureContext c) => c.IsGen2 && c.Supports(ControlTable.Table1, 0xF8);

    [ObservableProperty] private int _ownVoiceLevel;
    [ObservableProperty] private int _ownVoiceMaximum = 4;
    [ObservableProperty] private int _callVolume;
    [ObservableProperty] private int _callVolumeMaximum = 15;
    [ObservableProperty] private bool _hasCallVolume;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(Address.Table, Address.Build(Operation.CapabilityQuery));
        yield return new(Address.Table, Address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (Address.IsCapability(message) && message.HasBytes(3))
        {
            if (message[2] >= 2) OwnVoiceMaximum = message[2];
            if (message.ByteAt(3) is { } max && max >= 2) CallVolumeMaximum = max;
        }
        else if (Address.IsParameter(message) && message.HasBytes(3))
        {
            _last = message;
            HasCallVolume = message.HasBytes(4);
            IsAvailable = true;
            if (_write.IsPending) return; // the user is moving a slider
            OwnVoiceLevel = Math.Min(message[2], OwnVoiceMaximum);
            if (HasCallVolume) CallVolume = Math.Min(message[3], CallVolumeMaximum);
        }
    }

    partial void OnOwnVoiceLevelChanged(int value)
    {
        if (!IsApplyingDeviceState) _write.Trigger();
    }

    partial void OnCallVolumeChanged(int value)
    {
        if (!IsApplyingDeviceState) _write.Trigger();
    }

    private void Write()
    {
        if (_last is null) return;
        var payload = Address.ToSet(_last);
        payload[2] = (byte)OwnVoiceLevel;
        if (HasCallVolume) payload[3] = (byte)CallVolume;
        Send(Address.Table, payload);
    }
}
