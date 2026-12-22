using OpenSSC.Core.Catalog;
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

    /// <summary>Title and description used instead on speakers (Sony names some features differently there).</summary>
    public string? SpeakerTitle { get; init; }
    public string? SpeakerDescription { get; init; }

    /// <summary>A title worked out from the device, such as the name of its upscaling engine; null keeps <see cref="Title"/>.</summary>
    public Func<FeatureContext, string?>? TitleFor { get; init; }

    /// <summary>
    /// Looks at every message from the device and returns a better title when one says so (for
    /// example the upscaling indicator naming the engine); null leaves the title alone.
    /// </summary>
    public Func<ProtocolMessage, string?>? TitleFromMessage { get; init; }

    /// <summary>
    /// For a list setting: the device's capability reply lists the codes it supports, as a count
    /// followed by the codes (as the speaker lighting-mode list does). Options it doesn't list are hidden.
    /// </summary>
    public bool OptionsFromCapability { get; init; }

    /// <summary>For a list setting: the codes a known model supports, used when the device doesn't list them.</summary>
    public Func<ModelInfo?, IReadOnlyList<byte>?>? ModelOptions { get; init; }

    public bool IsToggle => Options is null;
}
