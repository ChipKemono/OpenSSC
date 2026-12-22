namespace OpenSSC.ViewModels;

public enum NoticeKind
{
    Connected,
    Disconnected,
    LowBattery,
    Charging,
    /// <summary>A setting changed on the device itself, for example the noise-control button.</summary>
    ModeChanged,
}

/// <summary>
/// Something worth a flyout above the taskbar. With <see cref="Progress"/> the flyout shows a bar;
/// otherwise it shows <see cref="Text"/>. <see cref="Value"/> appears on the right.
/// </summary>
public sealed record DeviceNotice(NoticeKind Kind, string Glyph, string? Text = null, int? Progress = null, string? Value = null);
