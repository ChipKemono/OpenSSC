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
    Soundbar,
    /// <summary>A hi-fi, party system, receiver or car stereo.</summary>
    AudioSystem,
}

/// <summary>
/// A model from Sony's published compatibility list (spec §2.2), or one that used the older Music
/// Center app. <see cref="Generation"/> is null
/// where no public source ties the model to a generation; the session then decides at run time.
/// <see cref="Aliases"/> are the names some models use as their Bluetooth name.
/// </summary>
public sealed record ModelInfo(string Model, DeviceCategory Category, ProtocolGeneration? Generation, params string[] Aliases)
{
    /// <summary>The friendliest name: the marketing name when the model has one.</summary>
    public string DisplayName => Aliases.Length > 0 ? Aliases[0] : Model;

    public bool IsSpeaker => Category is DeviceCategory.Speaker or DeviceCategory.PartySpeaker
        or DeviceCategory.WearableSpeaker or DeviceCategory.Soundbar or DeviceCategory.AudioSystem;

    /// <summary>
    /// The name of the model's upscaling engine (DSEE, DSEE HX, DSEE Extreme), from Sony's product
    /// specifications. Used until the device reports its own variant; null where not recorded.
    /// </summary>
    public string? Upscaling { get; init; }

    /// <summary>
    /// The input-source codes (spec §5.11) the model has, where known. The device's own list, when it
    /// sends one, is used instead.
    /// </summary>
    public IReadOnlyList<byte>? InputSources { get; init; }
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
        new("WH-1000XM6", DeviceCategory.OverEar, G2) { Upscaling = "DSEE Extreme" },
        new("WH-1000XM5", DeviceCategory.OverEar, G2) { Upscaling = "DSEE Extreme" },
        new("WH-1000XM4", DeviceCategory.OverEar, G1) { Upscaling = "DSEE Extreme" },
        new("WH-1000XM4C", DeviceCategory.OverEar, null),
        new("WH-1000XM3", DeviceCategory.OverEar, G1) { Upscaling = "DSEE HX" },
        new("WH-1000XM2", DeviceCategory.OverEar, G1) { Upscaling = "DSEE HX" },
        new("WH-ULT900N", DeviceCategory.OverEar, G2, "ULT WEAR") { Upscaling = "DSEE" },
        new("WH-XB910N", DeviceCategory.OverEar, G2) { Upscaling = "DSEE" },
        new("WH-XB900N", DeviceCategory.OverEar, G1),
        new("WH-XB700", DeviceCategory.OverEar, null),
        new("WH-CH730N", DeviceCategory.OverEar, null),
        new("WH-CH720N", DeviceCategory.OverEar, G2) { Upscaling = "DSEE" },
        new("WH-CH700N", DeviceCategory.OverEar, null),
        new("WH-CH530", DeviceCategory.OverEar, null),
        new("WH-CH520", DeviceCategory.OverEar, G2) { Upscaling = "DSEE" },
        new("WH-H910N", DeviceCategory.OverEar, null) { Upscaling = "DSEE HX" },
        new("WH-H900N", DeviceCategory.OverEar, null) { Upscaling = "DSEE HX" },
        new("WH-H810", DeviceCategory.OverEar, null) { Upscaling = "DSEE HX" },
        new("WH-H800", DeviceCategory.OverEar, null),
        new("MDR-XB950N1", DeviceCategory.OverEar, null),
        new("MDR-XB950B1", DeviceCategory.OverEar, null),
        new("WH-G910N", DeviceCategory.OverEar, null),

        // Earbuds
        new("WF-1000XM6", DeviceCategory.Earbuds, G2) { Upscaling = "DSEE Extreme" },
        new("WF-1000XM5", DeviceCategory.Earbuds, G2) { Upscaling = "DSEE Extreme" },
        new("WF-1000XM4", DeviceCategory.Earbuds, G2) { Upscaling = "DSEE Extreme" },
        new("WF-1000XM3", DeviceCategory.Earbuds, G1) { Upscaling = "DSEE HX" },
        new("WF-1000X", DeviceCategory.Earbuds, null),
        new("WF-LS900N", DeviceCategory.Earbuds, G2, "LinkBuds S") { Upscaling = "DSEE" },
        new("WF-LS910N", DeviceCategory.Earbuds, null, "LinkBuds Fit"),
        new("WF-L900", DeviceCategory.Earbuds, null, "LinkBuds") { Upscaling = "DSEE" },
        new("WF-L900UC", DeviceCategory.Earbuds, null),
        new("WF-L910", DeviceCategory.Earbuds, null, "LinkBuds Open"),
        new("WF-LC900", DeviceCategory.Earbuds, null, "LinkBuds Clip"),
        new("WF-C710N", DeviceCategory.Earbuds, null),
        new("WF-C700N", DeviceCategory.Earbuds, G2) { Upscaling = "DSEE" },
        new("WF-C510", DeviceCategory.Earbuds, G2) { Upscaling = "DSEE" },
        new("WF-C500", DeviceCategory.Earbuds, null) { Upscaling = "DSEE" },
        new("WF-H800", DeviceCategory.Earbuds, null) { Upscaling = "DSEE HX" },
        new("WF-SP900", DeviceCategory.Earbuds, null),
        new("WF-SP800N", DeviceCategory.Earbuds, G1),
        new("WF-SP700N", DeviceCategory.Earbuds, null),
        new("WF-G700N", DeviceCategory.Earbuds, null, "INZONE Buds"),

        // Neckbands
        new("WI-1000XM2", DeviceCategory.Neckband, null) { Upscaling = "DSEE HX" },
        new("WI-1000X", DeviceCategory.Neckband, null) { Upscaling = "DSEE HX" },
        new("WI-C600N", DeviceCategory.Neckband, null),
        new("WI-C100", DeviceCategory.Neckband, null),
        new("WI-H700", DeviceCategory.Neckband, null) { Upscaling = "DSEE HX" },
        new("WI-SP600N", DeviceCategory.Neckband, null),

        // Wearable and neckband speakers
        new("HT-AN7", DeviceCategory.WearableSpeaker, null, "BRAVIA Theater U", "BRAVIA Theatre U"),
        new("SRS-NS7", DeviceCategory.WearableSpeaker, null),

        // Speakers
        new("SRS-LS1", DeviceCategory.Speaker, null),
        new("SRS-ULT10", DeviceCategory.Speaker, null, "ULT FIELD 1"),
        new("SRS-ULT30", DeviceCategory.Speaker, null),
        new("SRS-ULT50", DeviceCategory.Speaker, null),
        // Inputs confirmed on the owner's speaker: Bluetooth, the analogue input and USB.
        new("SRS-ULT70", DeviceCategory.Speaker, G2, "ULT FIELD 7") { InputSources = [0x02, 0x00, 0x01] },
        new("SRS-ULT500", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT700", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT900", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT900AC", DeviceCategory.PartySpeaker, null),
        new("SRS-ULT1000", DeviceCategory.PartySpeaker, null, "ULT TOWER 10"),
        new("SRS-ULT3000", DeviceCategory.PartySpeaker, null),

        // Older models that used SongPal or Music Center. Which protocol each one speaks shows when it
        // connects. The list is only for names and icons: an unlisted model works the same way.
        new("HT-MT300", DeviceCategory.Soundbar, null), new("HT-MT301", DeviceCategory.Soundbar, null),
        new("HT-MT500", DeviceCategory.Soundbar, null), new("HT-CT380", DeviceCategory.Soundbar, null),
        new("HT-CT780", DeviceCategory.Soundbar, null), new("HT-CT790", DeviceCategory.Soundbar, null),
        new("HT-NT3", DeviceCategory.Soundbar, null), new("HT-NT5", DeviceCategory.Soundbar, null),
        new("HT-RT5", DeviceCategory.Soundbar, null), new("HT-ST5", DeviceCategory.Soundbar, null),
        new("HT-ST7", DeviceCategory.Soundbar, null), new("HT-ST9", DeviceCategory.Soundbar, null),
        new("HT-ST5000", DeviceCategory.Soundbar, null), new("HT-ZF9", DeviceCategory.Soundbar, null),
        new("HT-Z9F", DeviceCategory.Soundbar, null), new("HT-SF200", DeviceCategory.Soundbar, null),
        new("HT-SF201", DeviceCategory.Soundbar, null),
        new("SRS-XB20", DeviceCategory.Speaker, null), new("SRS-XB21", DeviceCategory.Speaker, null),
        new("SRS-XB22", DeviceCategory.Speaker, null), new("SRS-XB23", DeviceCategory.Speaker, null),
        new("SRS-XB30", DeviceCategory.Speaker, null), new("SRS-XB31", DeviceCategory.Speaker, null),
        new("SRS-XB32", DeviceCategory.Speaker, null), new("SRS-XB33", DeviceCategory.Speaker, null),
        new("SRS-XB40", DeviceCategory.Speaker, null), new("SRS-XB402", DeviceCategory.Speaker, null), new("SRS-XB41", DeviceCategory.Speaker, null),
        new("SRS-XB43", DeviceCategory.Speaker, null), new("SRS-HG1", DeviceCategory.Speaker, null),
        new("SRS-HG10", DeviceCategory.Speaker, null), new("SRS-X11", DeviceCategory.Speaker, null),
        new("SRS-X33", DeviceCategory.Speaker, null), new("SRS-X55", DeviceCategory.Speaker, null),
        new("SRS-X77", DeviceCategory.Speaker, null), new("SRS-X88", DeviceCategory.Speaker, null),
        new("SRS-X99", DeviceCategory.Speaker, null), new("SRS-ZR5", DeviceCategory.Speaker, null),
        new("SRS-ZR7", DeviceCategory.Speaker, null),
        new("GTK-XB5", DeviceCategory.PartySpeaker, null), new("GTK-XB7", DeviceCategory.PartySpeaker, null),
        new("GTK-XB60", DeviceCategory.PartySpeaker, null), new("GTK-XB72", DeviceCategory.PartySpeaker, null),
        new("GTK-XB90", DeviceCategory.PartySpeaker, null), new("GTK-PG10", DeviceCategory.PartySpeaker, null),
        new("MHC-V11", DeviceCategory.AudioSystem, null), new("MHC-V21D", DeviceCategory.AudioSystem, null),
        new("MHC-V41D", DeviceCategory.AudioSystem, null), new("MHC-V71D", DeviceCategory.AudioSystem, null),
        new("MHC-V81D", DeviceCategory.AudioSystem, null), new("MHC-V90DW", DeviceCategory.AudioSystem, null),
        new("CMT-SBT100", DeviceCategory.AudioSystem, null), new("CMT-SBT300W", DeviceCategory.AudioSystem, null),
        new("CMT-X3CD", DeviceCategory.AudioSystem, null), new("CMT-X5CD", DeviceCategory.AudioSystem, null),
        new("CMT-X7CD", DeviceCategory.AudioSystem, null),
    ];

    /// <summary>Name prefixes Sony uses; a match means "probably a Sony device", model unknown.</summary>
    private static readonly (string Prefix, DeviceCategory Category)[] FamilyPrefixes =
    [
        ("WH-", DeviceCategory.OverEar), ("MDR-", DeviceCategory.OverEar), ("WF-", DeviceCategory.Earbuds),
        ("WI-", DeviceCategory.Neckband), ("LinkBuds", DeviceCategory.Earbuds), ("INZONE", DeviceCategory.OverEar),
        ("SRS-", DeviceCategory.Speaker), ("ULT FIELD", DeviceCategory.Speaker), ("ULT TOWER", DeviceCategory.PartySpeaker),
        ("ULT WEAR", DeviceCategory.OverEar), ("HT-", DeviceCategory.Soundbar), ("BRAVIA Theat", DeviceCategory.Soundbar),
        // Music Center era: party speakers, hi-fis, home cinema, receivers, glass speakers and car stereos.
        ("GTK-", DeviceCategory.PartySpeaker), ("MHC-", DeviceCategory.AudioSystem), ("CMT-", DeviceCategory.AudioSystem),
        ("SHAKE-", DeviceCategory.AudioSystem), ("BDV-", DeviceCategory.AudioSystem), ("STR-", DeviceCategory.AudioSystem),
        ("LSPX-", DeviceCategory.Speaker), ("MEX-", DeviceCategory.AudioSystem), ("DSX-", DeviceCategory.AudioSystem),
        ("XAV-", DeviceCategory.AudioSystem),
    ];

    /// <summary>
    /// Finds the catalogue entry for a Bluetooth name such as "WH-1000XM5", "LE_WH-1000XM5" or
    /// "ULT FIELD 7". The longest match wins, so "WH-1000XM4C" is not mistaken for "WH-1000XM4".
    /// A name that goes on after the match is another model, such as a WF-1000XM7 next to the
    /// WF-1000X. Only a model number may have one or two more letters, for a region or colour.
    /// </summary>
    public static ModelInfo? Match(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var words = StripLePrefix(name).Split([.. name.Where(c => !char.IsLetterOrDigit(c))], StringSplitOptions.RemoveEmptyEntries);
        string key = Normalise(name);
        var wordEnds = new List<int>();
        foreach (var word in words) wordEnds.Add(wordEnds.LastOrDefault() + word.Length);

        ModelInfo? best = null;
        int bestLength = 0;
        foreach (var model in All)
        {
            foreach (var candidate in model.Aliases.Prepend(model.Model))
            {
                string c = Normalise(candidate);
                if (c.Length <= bestLength) continue;
                for (int at = key.IndexOf(c, StringComparison.Ordinal); at >= 0; at = key.IndexOf(c, at + 1, StringComparison.Ordinal))
                {
                    int end = at + c.Length;
                    var rest = key.AsSpan(end, wordEnds.First(e => e >= end) - end);
                    if (rest.Length > (candidate == model.Model ? 2 : 0) || rest.ContainsAnyInRange('0', '9')) continue;
                    best = model;
                    bestLength = c.Length;
                    break;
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
