using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Controls;

/// <summary>
/// Device volume and media controls (generation 2 playback group 0xA0, capabilities 0xA1 to 0xA4).
/// Volume is the parameter with sub-function 0x20 (or 0x30 with a mute flag); the step count comes
/// from the capability reply. Playback state and commands use the status messages; their
/// sub-function is inferred, so the transport buttons only appear if the device answers.
/// </summary>
public sealed partial class PlaybackViewModel : FeatureViewModel
{
    private readonly SettingAddress _volumeAddress;
    private readonly SettingAddress _transportAddress;
    private readonly bool _withMute;
    private readonly Debouncer _write;
    private ProtocolMessage? _lastVolume;

    public PlaybackViewModel(FeatureContext context)
        : base(context, FeatureSection.Controls, "Volume and playback", Glyphs.Volume)
    {
        Description = "The device's own volume, and play, pause and skip";
        IsExperimental = true;
        _withMute = context.Capabilities.HasAny(ControlTable.Table1, 0xA2, 0xA3);
        _volumeAddress = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Playback, _withMute ? (byte)0x30 : (byte)0x20);
        byte transportSub = context.FirstSupported(ControlTable.Table1, 0xA1, 0xA2, 0xA3, 0xA4) is { } cap ? (byte)(cap - 0xA0) : (byte)0x01;
        _transportAddress = new SettingAddress(ControlTable.Table1, MessageGroups.Gen2Table1.Playback, transportSub);
        _write = new Debouncer(TimeSpan.FromMilliseconds(200), WriteVolume);
    }

    public static bool AppliesTo(FeatureContext c) => c.IsGen2 && c.Capabilities.HasAny(ControlTable.Table1, 0xA1, 0xA2, 0xA3, 0xA4);

    [ObservableProperty] private int _volume;
    [ObservableProperty] private int _volumeMaximum = 30;
    [ObservableProperty] private bool _isMuted;
    [ObservableProperty] private bool _hasVolume;
    [ObservableProperty] private bool _hasMute;
    [ObservableProperty] private bool _hasTransport;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(PlayPauseGlyph))] private bool _isPlaying;
    [ObservableProperty] private string? _playbackText;

    public string PlayPauseGlyph => IsPlaying ? Glyphs.Pause : Glyphs.Play;

    public override IEnumerable<OutgoingMessage> InitialQueries()
    {
        yield return new(_volumeAddress.Table, new SettingAddress(_volumeAddress.Table, _volumeAddress.Group, 0x20).Build(Operation.CapabilityQuery));
        yield return new(_volumeAddress.Table, _volumeAddress.Build(Operation.ParameterQuery));
        yield return new(_transportAddress.Table, _transportAddress.Build(Operation.StatusQuery));
    }

    protected override void OnMessage(ProtocolMessage m)
    {
        if (m.Table == ControlTable.Table1 && m.Id == _volumeAddress.IdOf(Operation.CapabilityReply) && m.SubFunction is 0x20 or 0x30 && m.HasBytes(3))
        {
            if (m[2] > 0) VolumeMaximum = m[2];
        }
        else if (_volumeAddress.IsParameter(m) && m.HasBytes(3))
        {
            _lastVolume = m;
            Volume = Math.Min(m[2], VolumeMaximum);
            HasMute = _withMute && m.HasBytes(4);
            if (HasMute) IsMuted = m[3] == 0x01;
            HasVolume = IsAvailable = true;
        }
        else if (_transportAddress.IsStatus(m) && m.HasBytes(3) && m[2] <= 0x03)
        {
            IsPlaying = m[2] == 0x01;
            PlaybackText = ControlValues.PlaybackStateName(m[2]);
            HasTransport = IsAvailable = true;
        }
    }

    partial void OnVolumeChanged(int value)
    {
        if (!IsApplyingDeviceState) _write.Trigger();
    }

    partial void OnIsMutedChanged(bool value)
    {
        if (!IsApplyingDeviceState) WriteVolume();
    }

    private void WriteVolume()
    {
        if (_lastVolume is null) return;
        var payload = _volumeAddress.ToSet(_lastVolume);
        payload[2] = (byte)Math.Clamp(Volume, 0, 255);
        if (HasMute && payload.Length > 3) payload[3] = IsMuted ? (byte)0x01 : (byte)0x00;
        Send(_volumeAddress.Table, payload);
    }

    [RelayCommand]
    private void PlayPause() => Command(IsPlaying ? ControlValues.PlaybackPause : ControlValues.PlaybackPlay);

    [RelayCommand]
    private void Next() => Command(ControlValues.PlaybackNext);

    [RelayCommand]
    private void Previous() => Command(ControlValues.PlaybackPrevious);

    private void Command(byte code) => Send(_transportAddress.Table, _transportAddress.Build(Operation.StatusSet, code));

    public override void Dispose() => _write.Dispose();
}
