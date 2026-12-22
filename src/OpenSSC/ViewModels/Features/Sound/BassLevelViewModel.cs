using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Messages;

namespace OpenSSC.ViewModels.Features.Sound;

/// <summary>
/// Bass enhancement level as its own message (generation 2 EQ sub-function 0x01, capability 0x51;
/// generation 1 sub-function 0x02, capability 0x52). Signed level between the capability's
/// minimum and maximum.
/// </summary>
public sealed partial class BassLevelViewModel : FeatureViewModel
{
    private readonly SettingAddress _address;
    private readonly Debouncer _write;

    public BassLevelViewModel(FeatureContext context)
        : base(context, FeatureSection.Sound, "Bass level", Glyphs.Slider)
    {
        Description = "Adds or removes low-frequency punch";
        _address = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Equalizer, context.IsGen2 ? (byte)0x01 : (byte)0x02);
        _write = Debounce(TimeSpan.FromMilliseconds(250), () =>
            Send(_address.Table, _address.Build(Operation.ParameterSet, unchecked((byte)(sbyte)Level))));
        IsExperimental = context.IsGen2;
    }

    [ObservableProperty] private int _minimum = -10;
    [ObservableProperty] private int _maximum = 10;
    [ObservableProperty] private int _level;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_address.Table, _address.Build(Operation.CapabilityQuery));
        yield return new(_address.Table, _address.Build(Operation.ParameterQuery));
    }

    protected override void OnMessage(ProtocolMessage message)
    {
        if (_address.IsCapability(message) && message.HasBytes(4))
        {
            int min = unchecked((sbyte)message[2]), max = unchecked((sbyte)message[3]);
            if (min < max)
            {
                Minimum = min;
                Maximum = max;
            }
        }
        else if (_address.IsParameter(message) && message.HasBytes(3))
        {
            if (!_write.IsPending) Level = Math.Clamp(unchecked((sbyte)message[2]), Minimum, Maximum); // the user is moving the slider
            IsAvailable = true;
        }
    }

    partial void OnLevelChanged(int value)
    {
        if (!IsApplyingDeviceState) _write.Trigger();
    }
}
