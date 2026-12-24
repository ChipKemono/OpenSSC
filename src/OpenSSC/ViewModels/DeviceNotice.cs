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
/// Something worth telling the user about a device: in a flyout above the taskbar on Windows, in a
/// notification on Linux. With <see cref="Progress"/> the flyout shows a bar; otherwise it shows
/// <see cref="Text"/>. <see cref="Value"/> appears on the right.
/// </summary>
public sealed record DeviceNotice(NoticeKind Kind, string Glyph, string? Text = null, int? Progress = null, string? Value = null)
{
    /// <summary>The same notice with the device's name, which takes the place of the bar.</summary>
    public DeviceNotice Naming(string device) => this with { Text = Text is null ? device : $"{device} · {Text}", Progress = null };
}
