using OpenSSC.Core.Capabilities;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.General;

/// <summary>What OpenSSC learned while connecting, for the device information card.</summary>
/// <param name="Protocol">The Sound Connect protocol reply; null for Music Centre devices.</param>
public sealed record DeviceDetails(ProtocolInfo? Protocol, string? Transport, string? Address)
{
    /// <summary>The protocol in words, for devices that don't speak Sound Connect.</summary>
    public string? ProtocolName { get; init; }

    /// <summary>How many settings a Music Centre device described.</summary>
    public int SettingCount { get; init; }
}

/// <summary>One row of the device information card.</summary>
public sealed record InfoRow(string Label, string Value);

/// <summary>One capability the device declared, and how OpenSSC covers it.</summary>
public sealed record CapabilityRow(string Code, string Name, CapabilitySupport Support)
{
    public bool IsSupported => Support == CapabilitySupport.Supported;

    public string SupportText => Support switch
    {
        CapabilitySupport.Supported => "Available in OpenSSC",
        CapabilitySupport.Automatic => "Handled automatically",
        CapabilitySupport.SonyAppOnly => "Use Sony's app",
        _ => "Not supported yet",
    };
}

/// <summary>
/// Model, firmware, protocol and connection details, plus every capability the device declared.
/// Useful when reporting a problem: it shows exactly what the device told OpenSSC.
/// </summary>
public sealed class DeviceInfoViewModel : FeatureViewModel
{
    public DeviceInfoViewModel(FeatureContext context, DeviceDetails details)
        : base(context, FeatureSection.System, "About this device", Glyphs.Info)
    {
        var identity = context.Identity;
        var rows = new List<InfoRow>();
        void Row(string label, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) rows.Add(new InfoRow(label, value));
        }

        Row("Model", identity.ModelName ?? context.Model?.Model);
        Row("Firmware", identity.FirmwareVersion);
        if (identity.Series is { } series) Row("Product line", CommonValues.SeriesName(series));
        Row("Bluetooth address", details.Address);
        Row("Connection", details.Transport);
        Row("Protocol", details.ProtocolName ?? $"Generation {(int)context.Generation}" +
            (details.Protocol?.Revision is { } revision && context.IsGen2 ? $", revision {revision:X}" : ""));
        Rows = rows;

        var capabilities = context.Capabilities;
        Capabilities = capabilities.All
            .Select(c => new CapabilityRow(
                $"{(c.Table == ControlTable.Table1 ? "T1" : "T2")} 0x{c.Id:X2}",
                CapabilityNames.Describe(context.Generation, c.Table, c.Id),
                FeatureCatalog.Support(context.Generation, c.Table, c.Id)))
            // Gaps first, so what's missing is easy to see; then the rest in protocol order.
            .OrderBy(c => c.Support == CapabilitySupport.NotSupported ? 0 : 1)
            .ToArray();
        // Count features people can use; plumbing and firmware updates aren't features to control.
        int supported = Capabilities.Count(c => c.IsSupported);
        int controllable = supported + Capabilities.Count(c => c.Support == CapabilitySupport.NotSupported);
        Description = details.ProtocolName is not null
            ? $"{identity.ModelName ?? context.DeviceName} · firmware {identity.FirmwareVersion ?? "unknown"} · {details.SettingCount} settings"
            : capabilities.IsKnown
            ? $"{identity.ModelName ?? context.DeviceName} · firmware {identity.FirmwareVersion ?? "unknown"} · {supported} of {controllable} features available"
            : $"{identity.ModelName ?? context.DeviceName} didn't list its features, so OpenSSC asked for each one";
        IsAvailable = true;
    }

    public IReadOnlyList<InfoRow> Rows { get; }
    public IReadOnlyList<CapabilityRow> Capabilities { get; }
    public bool HasCapabilities => Capabilities.Count > 0;

    public override IEnumerable<OutgoingMessage> InitialQueries() => [];

    protected override void OnMessage(ProtocolMessage message) { }
}
