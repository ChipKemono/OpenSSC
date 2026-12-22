namespace OpenSSC.Core.Values;

/// <summary>Noise and ambient control values (spec §5.3).</summary>
public static class NoiseControlValues
{
    /// <summary>Generation-2 noise-cancelling strength. Off (0x00) is expressed by the mode instead.</summary>
    public static IReadOnlyList<ValueOption> Gen2Strengths { get; } =
    [
        new(0x02, "Maximum (dual microphone)"),
        new(0x01, "Reduced (single microphone)"),
        new(0x03, "Automatic"),
        new(0x05, "Automatic (dual microphone)"),
        new(0x04, "Automatic (single microphone)"),
    ];

    public static IReadOnlyList<ValueOption> AdaptationSensitivities { get; } =
    [
        new(0x00, "Standard"),
        new(0x01, "High"),
        new(0x02, "Low"),
    ];

    /// <summary>Noise-adaptation state uses the generation-2 coding: 0x00 = on.</summary>
    public const byte AdaptationOn = 0x00;
    public const byte AdaptationOff = 0x01;
    public const byte AdaptationPaused = 0x02; // shown as on

    /// <summary>NC optimiser progress (calibration status).</summary>
    public static string CalibrationProgress(byte code) => code switch
    {
        0x00 => "Ready",
        0x01 => "Measuring fit…",
        0x02 => "Measuring air pressure…",
        0x10 => "Optimising…",
        0x11 => "Finished",
        _ => $"Working (0x{code:X2})",
    };

    /// <summary>Air pressure result: 0x07 to 0x0A mean 0.7 to 1.0 atm; 0x00 means not measured.</summary>
    public static string? PressureText(byte code) => code is >= 0x07 and <= 0x0A ? $"{code / 10.0:0.0} atm" : null;
}
