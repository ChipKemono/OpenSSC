namespace OpenSSC.ViewModels.Features;

/// <summary>The tabs of a device page. Declaration order is display order.</summary>
public enum FeatureSection
{
    Sound,
    NoiseControl,
    Controls,
    Lighting,
    Connections,
    Power,
    System,
}

public static class FeatureSectionInfo
{
    public static string Title(FeatureSection section) => section switch
    {
        FeatureSection.Sound => "Sound",
        FeatureSection.NoiseControl => "Noise control",
        FeatureSection.Controls => "Controls",
        FeatureSection.Lighting => "Lights & party",
        FeatureSection.Connections => "Connections",
        FeatureSection.Power => "Battery & power",
        _ => "System",
    };

    public static string Glyph(FeatureSection section) => section switch
    {
        FeatureSection.Sound => Glyphs.Equalizer,
        FeatureSection.NoiseControl => Glyphs.Ambient,
        FeatureSection.Controls => Glyphs.Touch,
        FeatureSection.Lighting => Glyphs.Lightbulb,
        FeatureSection.Connections => Glyphs.Bluetooth,
        FeatureSection.Power => Glyphs.Leaf,
        _ => Glyphs.Settings,
    };
}
