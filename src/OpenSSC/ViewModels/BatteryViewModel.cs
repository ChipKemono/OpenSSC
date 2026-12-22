using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using OpenSSC.Core.Codecs;
using OpenSSC.Core.Messages;
using OpenSSC.Core.MusicCentre;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;
using OpenSSC.ViewModels.Features;

namespace OpenSSC.ViewModels;

/// <summary>One battery shown in the device header: the device itself, an earbud, or the case.</summary>
public sealed partial class BatteryItemViewModel(string label) : ObservableObject
{
    public string Label { get; } = label;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph), nameof(Text))] private int _level;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph), nameof(Text))] private bool _isCharging;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Text))] private bool _isUnknown;

    public string Glyph => Glyphs.Battery(Level, IsCharging);
    public string Text => IsUnknown ? "—" : $"{Level}%";
}

/// <summary>
/// Battery levels for the header and the flyouts. Queries whichever battery messages the device
/// declared (single, left/right, case; with or without a low threshold) and raises the low-battery
/// and charging notices.
/// </summary>
public sealed partial class BatteryViewModel : ObservableObject
{
    private static readonly int[] LowBatteryThresholds = [10, 20];
    private readonly HashSet<int> _lowNotified = new();
    private readonly Action<DeviceNotice> _raiseNotice;
    private BatteryItemViewModel? _single, _left, _right, _case;
    private bool _hadReading;

    public BatteryViewModel(Action<DeviceNotice> raiseNotice) => _raiseNotice = raiseNotice;

    public ObservableCollection<BatteryItemViewModel> Items { get; } = new();

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph), nameof(SummaryText))] private int? _primaryLevel;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(Glyph), nameof(SummaryText))] private bool _isCharging;

    public bool HasReading => PrimaryLevel is not null;
    public string Glyph => Glyphs.Battery(PrimaryLevel ?? 0, IsCharging);
    public string SummaryText => PrimaryLevel is { } level ? $"{level}%{(IsCharging ? " · Charging" : "")}" : "";

    /// <summary>Raised once, when the first reading arrives after a connection.</summary>
    public event Action? FirstReading;

    public void Reset()
    {
        Items.Clear();
        _single = _left = _right = _case = null;
        _lowNotified.Clear();
        _hadReading = false;
        PrimaryLevel = null;
        IsCharging = false;
        OnPropertyChanged(nameof(HasReading));
    }

    public static IEnumerable<OutgoingMessage> Queries(FeatureContext c)
    {
        var caps = c.Capabilities;
        IEnumerable<(BatteryKind Kind, bool Threshold)> kinds;
        if (c.IsGen2)
        {
            kinds = caps.IsKnown
                ? new (byte Id, BatteryKind Kind, bool Threshold)[]
                    {
                        (0x28, BatteryKind.Single, true), (0x29, BatteryKind.LeftRight, true), (0x2A, BatteryKind.Case, true),
                        (0x20, BatteryKind.Single, false), (0x21, BatteryKind.LeftRight, false), (0x22, BatteryKind.Case, false),
                    }
                    .Where(k => caps.Has(ControlTable.Table1, k.Id))
                    .Select(k => (k.Kind, k.Threshold))
                    .DistinctBy(k => k.Kind)
                : [(BatteryKind.Single, false), (BatteryKind.LeftRight, false), (BatteryKind.Case, false)];
        }
        else
        {
            kinds = caps.IsKnown
                ? new (byte Id, BatteryKind Kind)[] { (0x11, BatteryKind.Single), (0x15, BatteryKind.LeftRight), (0x18, BatteryKind.Case) }
                    .Where(k => caps.Has(ControlTable.Table1, k.Id))
                    .Select(k => (k.Kind, false))
                : [(BatteryKind.Single, false)];
        }
        return kinds.Select(k => new OutgoingMessage(ControlTable.Table1, BatteryCodec.Query(c.Generation, k.Kind, k.Threshold))).ToArray();
    }

    /// <summary>Applies a battery message. Returns false for anything else.</summary>
    public bool Apply(ProtocolMessage m, ProtocolGeneration generation)
    {
        if (BatteryCodec.Decode(m, generation) is not { } reading) return false;
        switch (reading.Kind)
        {
            case BatteryKind.Single:
                Update(ref _single, "Battery", reading.Primary);
                break;
            case BatteryKind.LeftRight:
                Update(ref _left, "Left", reading.Primary);
                Update(ref _right, "Right", reading.Right);
                break;
            case BatteryKind.Case:
                Update(ref _case, "Case", reading.Primary);
                break;
        }
        UpdatePrimary();
        return true;
    }

    /// <summary>Applies a reading from a Music Centre device.</summary>
    public void Apply(MusicCentreBattery reading)
    {
        Update(ref _single, "Battery", new BatteryLevel(reading.Percent, reading.IsCharging ? ChargingState.Charging : ChargingState.NotCharging));
        UpdatePrimary();
    }

    private void Update(ref BatteryItemViewModel? item, string label, BatteryLevel? level)
    {
        if (level is not { } value) return;
        if (item is null)
        {
            item = new BatteryItemViewModel(label);
            // Keep a stable order: device or earbuds first, case last.
            Items.Insert(label == "Case" ? Items.Count : Items.Count(i => i.Label != "Case"), item);
        }
        item.Level = value.Percent;
        item.IsCharging = value.IsCharging;
        // Earbuds report 0 with an unknown state while in the case or out of range.
        item.IsUnknown = value.State == ChargingState.Unknown && value.Percent == 0;
    }

    /// <summary>The level that matters for notices: the device, or the lower earbud.</summary>
    private void UpdatePrimary()
    {
        var known = new[] { _single, _left, _right }.Where(i => i is { IsUnknown: false }).Cast<BatteryItemViewModel>().ToList();
        if (known.Count == 0)
        {
            // Both earbuds are in the case or out of range: the last level is no longer true.
            PrimaryLevel = null;
            IsCharging = false;
            OnPropertyChanged(nameof(HasReading));
            return;
        }
        bool first = !_hadReading;
        _hadReading = true;
        var lowest = known.MinBy(i => i.Level)!;
        bool wasCharging = IsCharging;
        PrimaryLevel = lowest.Level;
        IsCharging = known.All(i => i.IsCharging);
        OnPropertyChanged(nameof(HasReading));
        if (first) FirstReading?.Invoke();
        RaiseBatteryNotices(lowest.Level, first, wasCharging);
    }

    private void RaiseBatteryNotices(int level, bool first, bool wasCharging)
    {
        if (IsCharging)
        {
            _lowNotified.Clear();
            if (!first && !wasCharging)
                _raiseNotice(new DeviceNotice(NoticeKind.Charging, Glyphs.Battery(level, true), Progress: level, Value: $"{level}%"));
            return;
        }

        foreach (var threshold in LowBatteryThresholds)
            if (level > threshold + 3) _lowNotified.Remove(threshold);

        int? crossed = null;
        foreach (var threshold in LowBatteryThresholds) // ascending: report only the most severe
        {
            if (level <= threshold && _lowNotified.Add(threshold)) crossed ??= threshold;
        }
        // On the first reading the "connected" flyout already shows the level.
        if (crossed is not null && !first)
            _raiseNotice(new DeviceNotice(NoticeKind.LowBattery, Glyphs.Battery(level, false), Text: "Low battery", Value: $"{level}%"));
    }
}
