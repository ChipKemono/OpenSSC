namespace OpenSSC.Core.MusicCentre;

/// <summary>What kind of editor a control needs.</summary>
public enum ControlKind
{
    /// <summary>On or off. Value 0 or 1.</summary>
    Toggle,
    /// <summary>One of <see cref="DeviceControl.Options"/>. The value is the option's ID.</summary>
    Choice,
    /// <summary>A number between the minimum and the maximum.</summary>
    Number,
    /// <summary>Up and down only. Write +1 or -1; a value is shown if the device reports one.</summary>
    Stepper,
    /// <summary>Presets (as options) plus a level for each band.</summary>
    Equaliser,
    /// <summary>A button. Writing any value runs it.</summary>
    Action,
    /// <summary>Editable text.</summary>
    Text,
    /// <summary>Read-only text.</summary>
    Label,
}

/// <summary>Where a control belongs, so the app can put it on the right tab.</summary>
public enum ControlArea { Volume, Source, Sound, Lighting, Power, System }

public sealed record ControlOption(int Id, string Label)
{
    /// <summary>True for an input other than Bluetooth, on a device that may drop the Bluetooth link when it switches.</summary>
    public bool LeavesBluetooth { get; init; }
}

public sealed record ControlBand(int Id, string Label);

/// <summary>
/// One setting as the device described it. Music Centre devices describe their own settings (name,
/// type, choices, range), so OpenSSC needs no per-model tables. Immutable: when a device changes a
/// description, the session publishes a new instance with the same <see cref="Key"/>.
/// </summary>
public sealed record DeviceControl
{
    /// <summary>Stable within a session.</summary>
    public required string Key { get; init; }
    public required string Title { get; init; }
    public required ControlKind Kind { get; init; }
    public required ControlArea Area { get; init; }

    /// <summary>The menu the device lists this under, such as "Speaker set-up". Controls sharing a group share a card.</summary>
    public required string Group { get; init; }

    public IReadOnlyList<ControlOption> Options { get; init; } = [];
    public IReadOnlyList<ControlBand> Bands { get; init; } = [];

    /// <summary>Range of a number, or of every equaliser band.</summary>
    public double Minimum { get; init; }
    public double Maximum { get; init; }
    public double Step { get; init; } = 1;
    public int Decimals { get; init; }
    public string? Unit { get; init; }

    /// <summary>Longest text the device accepts, for <see cref="ControlKind.Text"/>.</summary>
    public int? MaximumLength { get; init; }

    /// <summary>True for changes to confirm first: turning the device off, restarting it, and actions of unknown effect.</summary>
    public bool NeedsConfirmation { get; init; }

    /// <summary>True when changing from one choice to another may make the device disconnect.</summary>
    public bool MayDisconnect(double? from, int to) =>
        Options.FirstOrDefault(o => o.Id == to) is { LeavesBluetooth: true } &&
        Options.FirstOrDefault(o => o.Id == from) is { LeavesBluetooth: false };
}

/// <summary>What the device last reported for a control.</summary>
public sealed record ControlState
{
    /// <summary>False while the device says the setting can't be used.</summary>
    public bool IsEnabled { get; init; } = true;

    /// <summary>0 or 1, an option ID, or a number, depending on the kind. Null when not known.</summary>
    public double? Value { get; init; }

    public string? Text { get; init; }

    /// <summary>Equaliser band levels by band ID.</summary>
    public IReadOnlyDictionary<int, int> Bands { get; init; } = new Dictionary<int, int>();

    /// <summary>Options the device says can't be picked right now.</summary>
    public IReadOnlySet<int> DisabledOptions { get; init; } = new HashSet<int>();
}

/// <summary>A change to write to a control. Set the member that matches the control's kind.</summary>
public sealed record ControlWrite
{
    public double Value { get; init; }
    public string? Text { get; init; }

    /// <summary>Every band's level, for an equaliser curve.</summary>
    public IReadOnlyDictionary<int, int>? Bands { get; init; }
}
