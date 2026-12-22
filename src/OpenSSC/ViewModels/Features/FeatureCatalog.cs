using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Services;
using OpenSSC.ViewModels.Features.Connections;
using OpenSSC.ViewModels.Features.Controls;
using OpenSSC.ViewModels.Features.General;
using OpenSSC.ViewModels.Features.Generic;
using OpenSSC.ViewModels.Features.Lighting;
using OpenSSC.ViewModels.Features.NoiseControl;
using OpenSSC.ViewModels.Features.Power;
using OpenSSC.ViewModels.Features.Sound;

namespace OpenSSC.ViewModels.Features;

/// <summary>How OpenSSC covers one declared capability.</summary>
public enum CapabilitySupport
{
    /// <summary>A card or indicator in OpenSSC.</summary>
    Supported,
    /// <summary>Part of how the connection works; nothing to control.</summary>
    Automatic,
    /// <summary>Firmware updates, which OpenSSC leaves to Sony's app.</summary>
    SonyAppOnly,
    /// <summary>A feature OpenSSC has no control for yet.</summary>
    NotSupported,
}

/// <summary>
/// Decides which cards a device gets, from the capabilities it declared when it connected
/// (spec §5.1). This is the one place that maps capabilities to features: to support a new
/// setting, add its view-model here (or a definition to <see cref="SettingDefinitions"/>), and its
/// capability to <see cref="IsHandled"/>.
/// <para>Within a tab, cards appear in the order they are created here.</para>
/// </summary>
public static class FeatureCatalog
{
    private const ControlTable T1 = ControlTable.Table1;
    private const ControlTable T2 = ControlTable.Table2;

    public static List<FeatureViewModel> Create(FeatureContext c, AppSettings settings, DeviceDetails details)
    {
        var features = new List<FeatureViewModel>();
        void Add(bool applies, Func<FeatureViewModel> create)
        {
            if (applies) features.Add(create());
        }

        // Sound
        Add(c.IsGen2 && c.Supports(T1, 0x54), () => new SoundEffectViewModel(c));
        Add(c.IsGen2 ? c.Supports(T1, 0x50, 0x52, 0x53, 0x57) : c.Supports(T1, 0x51, 0x53), () => new EqualizerViewModel(c));
        Add(c.IsGen2 && c.Supports(T1, 0x55), () => new CustomEqViewModel(c));
        Add(c.Capabilities.Has(T1, c.IsGen2 ? (byte)0x51 : (byte)0x52), () => new BassLevelViewModel(c));

        // Noise control
        Add(NoiseControlViewModel.AppliesTo(c), () => new NoiseControlViewModel(c));
        Add(NcOptimizerViewModel.AppliesTo(c), () => new NcOptimizerViewModel(c));
        Add(ConversationDetectionViewModel.AppliesTo(c), () => new ConversationDetectionViewModel(c));

        // Controls
        Add(KeyAssignmentViewModel.AppliesTo(c), () => new KeyAssignmentViewModel(c));
        Add(PlaybackViewModel.AppliesTo(c), () => new PlaybackViewModel(c));
        Add(CallSettingsViewModel.AppliesTo(c), () => new CallSettingsViewModel(c));

        // Lights
        Add(LightingViewModel.AppliesTo(c), () => new LightingViewModel(c));
        Add(DjEffectViewModel.AppliesTo(c), () => new DjEffectViewModel(c));

        // Connections
        Add(PairedHostsViewModel.AppliesTo(c), () => new PairedHostsViewModel(c));

        // Battery & power
        Add(AutoPowerOffViewModel.AppliesTo(c), () => new AutoPowerOffViewModel(c));

        // Device-described settings
        foreach (var sub in GeneralSettingViewModel.SubFunctionsFor(c)) features.Add(new GeneralSettingViewModel(c, sub));

        // Simple settings from the definition table
        features.AddRange(CreateDefinedSettings(c));

        // Cards that close their tab
        features.Add(new FastPairCardViewModel(c, settings));
        Add(UsbPortViewModel.AppliesTo(c), () => new UsbPortViewModel(c));
        Add(PowerActionsViewModel.AppliesTo(c), () => new PowerActionsViewModel(c));
        features.Add(new DeviceInfoViewModel(c, details));
        return features;
    }

    private static IEnumerable<FeatureViewModel> CreateDefinedSettings(FeatureContext c)
    {
        var usedGroups = new HashSet<string>();
        foreach (var definition in SettingDefinitions.All)
        {
            if (definition.Generation != c.Generation) continue;
            // Generation 1 lists every capability in its table-1 list, whatever table the setting uses.
            var table = c.IsGen2 ? definition.Address.Table : T1;
            if (!c.Supports(table, definition.Capabilities)) continue;
            if (definition.ExclusiveGroup is { } group && !usedGroups.Add(group)) continue;
            yield return definition.IsToggle
                ? new ToggleSettingViewModel(c, definition)
                : new ChoiceSettingViewModel(c, definition);
        }
    }

    /// <summary>How OpenSSC covers a capability the device declared (shown in the device information card).</summary>
    public static CapabilitySupport Support(ProtocolGeneration generation, ControlTable table, byte id)
    {
        if (IsHandled(generation, table, id)) return CapabilitySupport.Supported;
        if (IsFirmwareUpdate(generation, table, id)) return CapabilitySupport.SonyAppOnly;
        if (IsAutomatic(generation, table, id)) return CapabilitySupport.Automatic;
        return CapabilitySupport.NotSupported;
    }

    private static bool IsFirmwareUpdate(ProtocolGeneration generation, ControlTable table, byte id) =>
        table == T1 && (generation == ProtocolGeneration.Gen2 ? id is 0x30 or 0x32 or (>= 0x34 and <= 0x38) : id == 0x30);

    /// <summary>
    /// Capabilities that are part of how the link works rather than settings: status summaries,
    /// keep-alives, LE set-up, reconnection requests, logs, LE Audio plumbing and the like. OpenSSC
    /// needs no control for them (spec §5.1).
    /// </summary>
    private static bool IsAutomatic(ProtocolGeneration generation, ControlTable table, byte id) => (generation, table) switch
    {
        (ProtocolGeneration.Gen2, T1) => id is 0x10 or 0x11 or (>= 0x14 and <= 0x1A) or 0x1C or 0x1D or 0x27
            or 0x40 or 0x41 or 0x43 or 0x44 or (>= 0x45 and <= 0x4F) or (>= 0xC1 and <= 0xC3),
        (ProtocolGeneration.Gen2, T2) => id is 0x21 or 0x24 or 0x60 or 0x61 or 0x63 or 0x64 or 0x6F,
        _ => id is 0x14 or 0x17 or 0x22 or 0x23 or 0x92 or 0xC1,
    };

    /// <summary>True when OpenSSC has a control or indicator for the capability (shown in the device information card).</summary>
    public static bool IsHandled(ProtocolGeneration generation, ControlTable table, byte id)
    {
        if (SettingDefinitions.All.Any(d => d.Generation == generation &&
                                           (generation == ProtocolGeneration.Gen1 || d.Address.Table == table) &&
                                           d.Capabilities.Contains(id)))
            return true;

        return (generation, table) switch
        {
            (ProtocolGeneration.Gen2, T1) => id is 0x12 or 0x13 or 0x1B or (>= 0x20 and <= 0x25) or (>= 0x28 and <= 0x2A)
                or (>= 0x50 and <= 0x55) or 0x57 or 0x61 or (>= 0x64 and <= 0x67) or (>= 0x6A and <= 0x6D)
                or (>= 0x80 and <= 0x82) or (>= 0x90 and <= 0x94) or (>= 0xA1 and <= 0xA4) or (>= 0xD1 and <= 0xD4)
                or 0xF2 or 0xF3 or 0xF8 or 0xF9 or 0xFC or 0xFE,
            (ProtocolGeneration.Gen2, T2) => id is 0x23 or 0x30 or 0x32 or 0x33 or 0x70 or 0x73 or 0xFC,
            _ => id is 0x11 or 0x12 or 0x13 or 0x15 or 0x18 or 0x21 or 0x38 or (>= 0x51 and <= 0x53) or (>= 0x61 and <= 0x63)
                or 0x81 or (>= 0xD1 and <= 0xD4) or 0xF4 or 0xF5 or 0xF6,
        };
    }
}
