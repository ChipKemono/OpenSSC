namespace OpenSSC.Core.Values;

/// <summary>Power values (spec §5.6).</summary>
public static class PowerValues
{
    public const byte AutoPowerOffWhenTakenOff = 0x10;
    public const byte AutoPowerOffNever = 0x11;

    public static string AutoPowerOffName(byte code) => code switch
    {
        0x00 => "After 5 minutes",
        0x04 => "After 15 minutes",
        0x01 => "After 30 minutes",
        0x02 => "After 1 hour",
        0x03 => "After 3 hours",
        AutoPowerOffWhenTakenOff => "When taken off",
        AutoPowerOffNever => "Don't turn off",
        _ => $"Option 0x{code:X2}",
    };

    /// <summary>Choices in display order. The 15-minute timer is generation 2 only.</summary>
    public static IReadOnlyList<ValueOption> AutoPowerOffOptions(bool generation2, bool withWearDetection)
    {
        var codes = new List<byte> { 0x00 };
        if (generation2) codes.Add(0x04);
        codes.AddRange([0x01, 0x02, 0x03]);
        if (withWearDetection) codes.Add(AutoPowerOffWhenTakenOff);
        codes.Add(AutoPowerOffNever);
        return codes.Select(c => new ValueOption(c, AutoPowerOffName(c))).ToArray();
    }

    public static bool IsTimer(byte code) => code is <= 0x04;

    public const byte PowerOffUser = 0x01;
}
