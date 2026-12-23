using OpenSSC.Core.Messages;
using OpenSSC.Core.MusicCentre;

namespace OpenSSC.ViewModels.Features.MusicCentre;

/// <summary>
/// A card for one menu of a Music Centre device, such as "Volume" or "Speaker set-up". The device
/// describes its own settings, so the card has no knowledge of what they mean: it shows a row
/// for each one, with the editor its kind calls for.
/// </summary>
public sealed class DeviceControlGroupViewModel : FeatureViewModel
{
    private DeviceControlGroupViewModel(FeatureContext context, MusicCentreSession session, ControlArea area, string title,
        IReadOnlyList<DeviceControl> controls)
        : base(context, SectionOf(area), title, GlyphOf(area))
    {
        IsExperimental = true;
        Rows = controls.Select(c => new DeviceControlViewModel(c, session, context, OnWritten)).ToArray();
        Description = Rows.Count == 1 && !string.Equals(Rows[0].Title, title, StringComparison.OrdinalIgnoreCase) ? Rows[0].Title : null;
        foreach (var row in Rows)
            if (session.StateOf(row.Key) is { } state) row.Apply(row.Control, state);
        UpdateAvailability();
    }

    public IReadOnlyList<DeviceControlViewModel> Rows { get; }

    /// <summary>The only row, when its editor fits in the card's header. Null when the card has a list of rows.</summary>
    public DeviceControlViewModel? SingleRow => Rows is [{ IsEqualiser: false } only] ? only : null;

    public bool HasSingleRow => SingleRow is not null;
    public IReadOnlyList<DeviceControlViewModel> ListedRows => HasSingleRow ? [] : Rows;

    /// <summary>The cards for a device's controls, one per menu, in the device's order.</summary>
    public static IEnumerable<DeviceControlGroupViewModel> Create(FeatureContext context, MusicCentreSession session, IReadOnlyList<DeviceControl> controls) =>
        controls.GroupBy(c => (c.Area, c.Group))
            .OrderBy(g => g.Key.Area)
            .Select(g => new DeviceControlGroupViewModel(context, session, g.Key.Area, g.Key.Group, g.ToList()));

    /// <summary>Called on the UI thread when the device reports a control's state.</summary>
    public void Apply(DeviceControl control, ControlState state)
    {
        foreach (var row in Rows)
            if (row.Key == control.Key) row.Apply(control, state);
        UpdateAvailability();
    }

    private void OnWritten(bool isConfirmed) => Problem = isConfirmed ? null : NotConfirmedText;

    private void UpdateAvailability() => IsAvailable = Rows.Any(r => r.IsAvailable);

    public override IEnumerable<OutgoingMessage> InitialQueries() => [];

    protected override void OnMessage(ProtocolMessage message) { }

    public override void Dispose()
    {
        foreach (var row in Rows) row.Dispose();
        base.Dispose();
    }

    private static FeatureSection SectionOf(ControlArea area) => area switch
    {
        ControlArea.Volume or ControlArea.Source or ControlArea.Sound => FeatureSection.Sound,
        ControlArea.Lighting => FeatureSection.Lighting,
        ControlArea.Power => FeatureSection.Power,
        _ => FeatureSection.System,
    };

    private static string GlyphOf(ControlArea area) => area switch
    {
        ControlArea.Volume => Glyphs.Volume,
        ControlArea.Source => Glyphs.Input,
        ControlArea.Sound => Glyphs.Equalizer,
        ControlArea.Lighting => Glyphs.Lightbulb,
        ControlArea.Power => Glyphs.Power,
        _ => Glyphs.Settings,
    };
}
