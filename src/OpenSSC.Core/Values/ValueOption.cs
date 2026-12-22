namespace OpenSSC.Core.Values;

/// <summary>A protocol code with the label OpenSSC shows for it.</summary>
public sealed record ValueOption(byte Code, string Label)
{
    public override string ToString() => Label;
}

public static class ValueOptionExtensions
{
    public static ValueOption? Find(this IEnumerable<ValueOption> options, byte code) =>
        options.FirstOrDefault(o => o.Code == code);

    /// <summary>The label for <paramref name="code"/>, or a neutral fallback for unknown codes.</summary>
    public static string LabelFor(this IEnumerable<ValueOption> options, byte code) =>
        options.Find(code)?.Label ?? $"Option 0x{code:X2}";
}
