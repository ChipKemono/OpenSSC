using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Values;

namespace OpenSSC.ViewModels.Features.Generic;

/// <summary>
/// Describes a simple setting: one value byte in a parameter message, either on/off or one of a
/// list of codes. Settings like this need no code of their own: see <see cref="SettingDefinitions"/>.
/// </summary>
public sealed record SettingDefinition
{
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string Glyph { get; init; }
    public required FeatureSection Section { get; init; }
    public required ProtocolGeneration Generation { get; init; }
    public required SettingAddress Address { get; init; }

    /// <summary>The setting applies when the device declares any of these capability IDs.</summary>
    public required byte[] Capabilities { get; init; }

    /// <summary>
    /// Only one definition per exclusive group is used per device: the first whose capability the
    /// device declares. Lets a richer variant replace a basic one.
    /// </summary>
    public string? ExclusiveGroup { get; init; }

    /// <summary>Offset of the value byte in the parameter payload. Negative counts from the end (-1 = last byte).</summary>
    public int ValueOffset { get; init; } = 2;

    public OnOffCoding Coding { get; init; } = OnOffCoding.ZeroIsOn;

    /// <summary>Codes and labels for a list setting; null for an on/off setting.</summary>
    public IReadOnlyList<ValueOption>? Options { get; init; }

    /// <summary>Extra bytes after the sub-function in the query (generation-1 voice prompts use a detail byte).</summary>
    public byte[] QuerySuffix { get; init; } = [];

    /// <summary>Also read the generation-2 status (availability) for this setting.</summary>
    public bool QueryStatus { get; init; } = true;

    /// <summary>Explains an unavailable status, from the byte after the availability byte.</summary>
    public Func<byte, string?>? UnavailableReason { get; init; }

    /// <summary>
    /// False for layouts confirmed on hardware or by several public sources; true when the layout is
    /// inferred from the protocol's shared conventions. Shown as an "Experimental" badge.
    /// </summary>
    public bool Experimental { get; init; } = true;

    public bool IsToggle => Options is null;
}
