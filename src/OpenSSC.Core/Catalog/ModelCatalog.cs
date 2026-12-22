using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Catalog;

public enum DeviceCategory
{
    OverEar,
    Earbuds,
    Neckband,
    Speaker,
    PartySpeaker,
    WearableSpeaker,
}

/// <summary>
/// A model from Sony's published compatibility list (spec §2.2). <see cref="Generation"/> is null
/// where no public source ties the model to a generation; the session then decides at run time.
/// <see cref="Aliases"/> are the names some models use as their Bluetooth name.
/// </summary>
public sealed record ModelInfo(string Model, DeviceCategory Category, ProtocolGeneration? Generation, params string[] Aliases)
{
    /// <summary>The friendliest name: the marketing name when the model has one.</summary>
    public string DisplayName => Aliases.Length > 0 ? Aliases[0] : Model;

    public bool IsSpeaker => Category is DeviceCategory.Speaker or DeviceCategory.PartySpeaker or DeviceCategory.WearableSpeaker;
}

/// <summary>Looks up supported models by the Bluetooth name a device advertises.</summary>
public static class ModelCatalog
{
    private const ProtocolGeneration G1 = ProtocolGeneration.Gen1;
    private const ProtocolGeneration G2 = ProtocolGeneration.Gen2;

    public static IReadOnlyList<ModelInfo> All { get; } =
    [
        // Over-ear
        new("WH-1000XX", DeviceCategory.OverEar, null),
        new("WH-1000XM6", DeviceCategory.OverEar, G2),
        new("WH-1000XM5", DeviceCategory.OverEar, G2),
        new("WH-1000XM4", DeviceCategory.OverEar, G1),
        new("WH-1000XM4C", DeviceCategory.OverEar, null),
        new("WH-1000XM3", DeviceCategory.OverEar, G1),
        new("WH-1000XM2", DeviceCategory.OverEar, G1),
        new("WH-ULT900N", DeviceCategory.OverEar, G2, "ULT WEAR"),
        new("WH-XB910N", DeviceCategory.OverEar, G2),
        new("WH-XB900N", DeviceCategory.OverEar, G1),
        new("WH-XB700", DeviceCategory.OverEar, null),
        new("WH-CH730N", DeviceCategory.OverEar, null),
        new("WH-CH720N", DeviceCategory.OverEar, G2),
        new("WH-CH700N", DeviceCategory.OverEar, null),
        new("WH-CH530", DeviceCategory.OverEar, null),
        new("WH-CH520", DeviceCategory.OverEar, G2),
        new("WH-H910N", DeviceCategory.OverEar, null),
        new("WH-H900N", DeviceCategory.OverEar, null),
        new("WH-H810", DeviceCategory.OverEar, null),
        new("WH-H800", DeviceCategory.OverEar, null),
        new("MDR-XB950N1", DeviceCategory.OverEar, null),
        new("MDR-XB950B1", DeviceCategory.OverEar, null),
        new("WH-G910N", DeviceCategory.OverEar, null),

        // Earbuds
        new("WF-1000XM6", DeviceCategory.Earbuds, G2),
        new("WF-1000XM5", DeviceCategory.Earbuds, G2),
        new("WF-1000XM4", DeviceCategory.Earbuds, G2),
        new("WF-1000XM3", DeviceCategory.Earbuds, G1),
        new("WF-1000X", DeviceCategory.Earbuds, null),
        new("WF-LS900N", DeviceCategory.Earbuds, G2, "LinkBuds S"),
        new("WF-LS910N", DeviceCategory.Earbuds, null, "LinkBuds Fit"),
        new("WF-L900", DeviceCategory.Earbuds, null, "LinkBuds"),
        new("WF-L900UC", DeviceCategory.Earbuds, null),
        new("WF-L910", DeviceCategory.Earbuds, null, "LinkBuds Open"),
        new("WF-LC900", DeviceCategory.Earbuds, null, "LinkBuds Clip"),
        new("WF-C710N", DeviceCategory.Earbuds, null),
        new("WF-C700N", DeviceCategory.Earbuds, G2),
        new("WF-C510", DeviceCategory.Earbuds, G2),
        new("WF-C500", DeviceCategory.Earbuds, null),
        new("WF-H800", DeviceCategory.Earbuds, null),
        new("WF-SP900", DeviceCategory.Earbuds, null),
        new("WF-SP800N", DeviceCategory.Earbuds, G1),
        new("WF-SP700N", DeviceCategory.Earbuds, null),
        new("WF-G700N", DeviceCategory.Earbuds, null, "INZONE Buds"),

        // Neckbands
        new("WI-1000XM2", DeviceCategory.Neckband, null),
        new("WI-1000X", DeviceCategory.Neckband, null),
        new("WI-C600N", DeviceCategory.Neckband, null),
        new("WI-C100", DeviceCategory.Neckband, null),
        new("WI-H700", DeviceCategory.Neckband, null),
        new("WI-SP600N", DeviceCategory.Neckband, null),

        // Wearable and neckband speakers
        new("HT-AN7", DeviceCategory.WearableSpeaker, null, "BRAVIA Theater U", "BRAVIA Theatre U"),
        new("SRS-NS7", DeviceCategory.WearableSpeaker, null),

        // Speakers
        new("SRS-LS1", DeviceCategory.Speaker, null),
        new("SRS-ULT10", DeviceCategory.Speaker, null, "ULT FIELD 1"),
        new("SRS-ULT30", DeviceCategory.Speaker, null),
        new("SRS-ULT50", DeviceCategory.Speaker, null),
        new("SRS-ULT70", DeviceCategory.Speaker, G2, "ULT FIELD 7"),
        new("SRS-ULT500", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT700", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT900", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT900AC", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT1000", DeviceCategory.PartySpeaker, null, "ULT TOWER 10"),
        new("SRS-ULT3000", DeviceCategory.PartySpeaker, null),
    ];

    /// <summary>Name prefixes Sony uses; a match means "probably a Sony device", model unknown.</summary>
    private static readonly (string Prefix, DeviceCategory Category)[] FamilyPrefixes =
    [
        ("WH-", DeviceCategory.OverEar), ("MDR-", DeviceCategory.OverEar), ("WF-", DeviceCategory.Earbuds),
        ("WI-", DeviceCategory.Neckband), ("LinkBuds", DeviceCategory.Earbuds), ("INZONE", DeviceCategory.OverEar),
        ("SRS-", DeviceCategory.Speaker), ("ULT FIELD", DeviceCategory.Speaker), ("ULT TOWER", DeviceCategory.PartySpeaker),
        ("ULT WEAR", DeviceCategory.OverEar), ("HT-", DeviceCategory.WearableSpeaker), ("BRAVIA Theat", DeviceCategory.WearableSpeaker),
    ];

    /// <summary>
    /// Finds the catalogue entry for a Bluetooth name such as "WH-1000XM5", "LE_WH-1000XM5" or
    /// "ULT FIELD 7". The longest match wins, so "WH-1000XM4C" is not mistaken for "WH-1000XM4".
    /// </summary>
    public static ModelInfo? Match(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string key = Normalise(name);

        ModelInfo? best = null;
        int bestLength = 0;
        foreach (var model in All)
        {
            foreach (var candidate in model.Aliases.Prepend(model.Model))
            {
                string c = Normalise(candidate);
                if (c.Length > bestLength && key.Contains(c, StringComparison.Ordinal))
                {
                    best = model;
                    bestLength = c.Length;
                }
            }
        }
        return best;
    }

    /// <summary>For an unknown name with a Sony family prefix, the likely category; otherwise null.</summary>
    public static DeviceCategory? GuessFamily(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        string trimmed = StripLePrefix(name.Trim());
        foreach (var (prefix, category) in FamilyPrefixes)
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return category;
        return null;
    }

    /// <summary>Windows lists the LE side of some dual-mode devices as "LE_&lt;name&gt;".</summary>
    public static string StripLePrefix(string name) =>
        name.StartsWith("LE_", StringComparison.OrdinalIgnoreCase) ? name[3..] : name;

    private static string Normalise(string text)
    {
        var chars = StripLePrefix(text).Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant);
        return new string(chars.ToArray());
    }
}
