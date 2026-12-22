using System.IO.Compression;
using System.Text.Json;

namespace OpenSSC.Core.MusicCentre.Mc1;

/// <summary>One setting from the device's settings tree, before its status is known.</summary>
internal sealed record Mc1Setting(ushort Id, byte Function, string Title, string Group, ControlArea Area, bool CanRead, bool CanWrite)
{
    public string Key => $"setting:{Id:X4}";
}

/// <summary>
/// Reads the settings tree an MC1 device sends: a ZIP archive holding <c>settings_tree.json</c>.
/// Every node has an ID, a type and usually a name; folders have children. Values, ranges and
/// choices aren't in the tree, they come from each setting's status message.
/// </summary>
internal static class Mc1SettingTree
{
    private const string EntryName = "settings_tree.json";

    /// <summary>A tree is a few kilobytes. The limit keeps a damaged archive from filling the memory.</summary>
    private const int MaximumSize = 4 * 1024 * 1024;

    /// <summary>Throws <see cref="InvalidDataException"/> or <see cref="JsonException"/> if the archive can't be read.</summary>
    public static IReadOnlyList<Mc1Setting> Parse(byte[] archive)
    {
        using var zip = new ZipArchive(new MemoryStream(archive), ZipArchiveMode.Read);
        var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(EntryName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException($"The settings archive has no {EntryName}.");
        using var json = new MemoryStream();
        using (var stream = entry.Open())
        {
            var buffer = new byte[16 * 1024];
            int read;
            while ((read = stream.Read(buffer)) > 0)
            {
                if (json.Length + read > MaximumSize) throw new InvalidDataException("The settings tree is too large.");
                json.Write(buffer, 0, read);
            }
        }
        json.Position = 0;
        using var document = JsonDocument.Parse(json);
        var settings = new List<Mc1Setting>();
        if (document.RootElement.ValueKind != JsonValueKind.Object) return settings;
        foreach (var node in Sorted(document.RootElement.EnumerateObject().Select(p => p.Value)))
            Visit(node, null, ControlArea.System, settings);
        return settings;
    }

    private static void Visit(JsonElement node, string? group, ControlArea area, List<Mc1Setting> settings)
    {
        string type = node.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
        area = type switch { "sound" => ControlArea.Sound, "power" => ControlArea.Power, "system" or "other" => ControlArea.System, _ => area };
        string title = TitleOf(node, type);

        if (type is "sound" or "system" or "power" or "other" or "dir" or "eq-w-pre")
        {
            if (!node.TryGetProperty("c", out var children) || children.ValueKind != JsonValueKind.Array) return;
            foreach (var child in Sorted(children.EnumerateArray())) Visit(child, title, area, settings);
            return;
        }

        if (FunctionOf(type) is not { } function || node.GetProperty("id").GetInt32() is not (>= 0 and <= 0xFFFF and var id)) return;
        settings.Add(new Mc1Setting((ushort)id, function, title, group ?? "Settings", area, Flag(node, "get"), Flag(node, "set")));
    }

    /// <summary>Nodes that have an ID, in ID order, which is the order the device means them to be shown in.</summary>
    private static IEnumerable<JsonElement> Sorted(IEnumerable<JsonElement> nodes) =>
        nodes.Where(n => n.ValueKind == JsonValueKind.Object && n.TryGetProperty("id", out var id) && id.TryGetInt32(out _))
             .OrderBy(n => n.GetProperty("id").GetInt32());

    private static bool Flag(JsonElement node, string name) =>
        !node.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.False;

    /// <summary>The name is "r:" and the text itself, or "e:" and the ID of a translated text.</summary>
    private static string TitleOf(JsonElement node, string type)
    {
        string? text = node.TryGetProperty("txt", out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (text is { Length: > 2 } && text[1] == ':') return text[0] == 'e' ? PayloadText.Humanise(text[2..]) : text[2..];
        return type switch
        {
            "sound" => "Sound",
            "power" => "Power",
            "system" => "System",
            "eq-w-pre" => "Equaliser",
            _ => "Other settings",
        };
    }

    private static byte? FunctionOf(string type) => type switch
    {
        "s" => Mc1Function.Text,
        "b" => Mc1Function.Boolean,
        "es" => Mc1Function.EnumText,
        "ei" => Mc1Function.EnumInteger,
        "ef" => Mc1Function.EnumFloat,
        "ri" => Mc1Function.RangeInteger,
        "rf" => Mc1Function.RangeFloat,
        "xc" => Mc1Function.Execute,
        _ => null, // actions carried out by Sony's app, web links and help pages
    };
}
