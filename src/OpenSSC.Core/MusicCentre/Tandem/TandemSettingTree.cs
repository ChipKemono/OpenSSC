namespace OpenSSC.Core.MusicCentre.Tandem;

/// <summary>Where a setting lives in the protocol: which message family, type, control number and item.</summary>
internal readonly record struct TandemAddress(bool IsSystem, byte Type, byte ControlNumber, int ItemId)
{
    public string Key => $"{(IsSystem ? "system" : "sound")}:{Type:X2}:{ControlNumber:X2}:{ItemId:X4}";

    /// <summary>The "whole" types carry a control number after the type byte; the others don't.</summary>
    public static bool HasControlNumber(byte type) => type == SoundType.Whole;

    /// <summary>Type, and control number where the type has one: the start of every message about this setting.</summary>
    public byte[] Selector => HasControlNumber(Type) ? [Type, ControlNumber] : [Type];
}

/// <summary>One setting found in the tree, with the select type that decides how it is written.</summary>
internal sealed record TandemItem(TandemAddress Address, byte SelectType, DeviceControl Control);

/// <summary>
/// Collects the capability messages a Tandem device sends about its sound (0x06) or system (0x0C)
/// settings, and turns them into controls. Each category is a small tree: sub-category messages name
/// the items under a parent, and an element message says how one item is edited and lists its choices.
/// The root item of every category has ID 0xFFFF.
/// </summary>
internal sealed class TandemSettingTree(bool isSystem)
{
    private const int RootId = 0xFFFF;
    private readonly SortedDictionary<(byte Type, byte Control), Category> _categories = [];

    /// <summary>Adds one capability message. Types that aren't setting trees are ignored.</summary>
    public void Add(byte[] payload)
    {
        var cursor = new PayloadCursor(payload, 1);
        byte type = cursor.Byte();
        if (!isSystem && type == SoundType.SupportedCategories) NoteSoundMode(ref cursor);
        if (!IsTree(type)) return;
        byte control = TandemAddress.HasControlNumber(type) ? cursor.Byte() : (byte)0;
        if (!_categories.TryGetValue((type, control), out var category))
            _categories[(type, control)] = category = new Category();

        switch (cursor.Byte())
        {
            case 0x00: category.Name = cursor.Text(); break;
            case 0x01: AddChildren(category, ref cursor, extended: false); break;
            case 0x02: AddElement(category, ref cursor, extended: false); break;
            case 0x20:
                category.Name = ReadName(ref cursor, extended: true);
                break;
            case 0x21: AddChildren(category, ref cursor, extended: true); break;
            case 0x22: AddElement(category, ref cursor, extended: true); break;
        }
    }

    /// <summary>A device can have a sound mode it says nothing more about; it is then a plain switch.</summary>
    private void NoteSoundMode(ref PayloadCursor cursor)
    {
        int count = cursor.Byte();
        for (int i = 0; i < count && cursor.Remaining >= 2; i++)
        {
            byte type = cursor.Byte();
            cursor.Byte();
            if (type == SoundType.SoundMode && !_categories.ContainsKey((type, 0))) _categories[(type, 0)] = new Category();
        }
    }

    private bool IsTree(byte type) => isSystem
        ? type is SystemType.SpeakerSetup or SystemType.Display or SystemType.PowerStatus or SystemType.ClockTimer
            or SystemType.Whole or SystemType.System or SystemType.Lighting
        : type is SoundType.Equaliser or SoundType.SoundMode or SoundType.SoundField or SoundType.Whole;

    private static void AddChildren(Category category, ref PayloadCursor cursor, bool extended)
    {
        int parent = cursor.UInt16();
        int count = cursor.Byte();
        for (int i = 0; i < count; i++)
        {
            int id = cursor.UInt16();
            var child = new Child(parent, id, ReadName(ref cursor, extended));
            // The same item can come in both the plain and the extended form.
            int known = category.Children.FindIndex(c => c.Parent == parent && c.Id == id);
            if (known >= 0) category.Children[known] = child;
            else category.Children.Add(child);
        }
    }

    private static void AddElement(Category category, ref PayloadCursor cursor, bool extended)
    {
        int item = cursor.UInt16();
        byte selectType = cursor.Byte();
        byte[] detail = cursor.Take(cursor.Byte()).ToArray();
        int count = cursor.Byte();
        var options = new List<ControlOption>(count);
        for (int i = 0; i < count; i++)
        {
            cursor.Byte(); // the kind of choice; only used for icons
            int id = cursor.UInt16();
            options.Add(new ControlOption(id, ReadName(ref cursor, extended)));
        }
        // A long list arrives in several messages for the same item.
        if (category.Elements.TryGetValue(item, out var earlier) && earlier.SelectType == selectType)
            options.InsertRange(0, earlier.Options.Where(o => options.All(n => n.Id != o.Id)));
        category.Elements[item] = new Element(selectType, detail, options);
    }

    /// <summary>A name. The extended form adds a name type before it and a description code after it.</summary>
    private static string ReadName(ref PayloadCursor cursor, bool extended)
    {
        if (!extended) return cursor.Text();
        bool isId = cursor.Byte() == 0x01;
        string name = cursor.Text();
        cursor.Byte();
        return isId ? PayloadText.Humanise(name) : name;
    }

    /// <summary>Every editable setting, in the device's order.</summary>
    public IReadOnlyList<TandemItem> BuildItems()
    {
        var items = new List<TandemItem>();
        foreach (var ((type, control), category) in _categories)
        {
            bool several = _categories.Keys.Count(k => k.Type == type) > 1;
            string group = string.IsNullOrWhiteSpace(category.Name)
                ? DefaultName(type) + (several ? $" {control}" : "")
                : category.Name;
            if (!isSystem && type == SoundType.SoundMode && category is { Elements.Count: 0, Children.Count: 0 })
                category.Elements[RootId] = new Element(SelectType.OnOff, [], []);
            var visited = new HashSet<int>();
            Visit(RootId, group);

            void Visit(int id, string title)
            {
                // An item is one setting, wherever it is listed. Damaged messages can even list it below itself.
                if (!visited.Add(id)) return;
                if (category.Elements.TryGetValue(id, out var element))
                {
                    var address = new TandemAddress(isSystem, type, control, id);
                    if (Describe(address, title, group, element) is { } described)
                        items.Add(new TandemItem(address, element.SelectType, described));
                }
                foreach (var child in category.Children.Where(c => c.Parent == id))
                    // Below the first level, keep the sub-menu's name so "Level" under "Subwoofer" stays clear.
                    Visit(child.Id, id == RootId ? child.Name : $"{title} · {child.Name}");
            }
        }
        return items;
    }

    private DeviceControl? Describe(TandemAddress address, string title, string group, Element element)
    {
        var control = new DeviceControl
        {
            Key = address.Key,
            Title = title,
            Group = group,
            Area = AreaOf(address.Type),
            Kind = ControlKind.Choice,
        };
        var detail = element.Detail;
        sbyte Signed(int index, sbyte fallback) => index < detail.Length ? unchecked((sbyte)detail[index]) : fallback;

        switch (element.SelectType)
        {
            case SelectType.List or SelectType.MultiItemList or SelectType.DescribedList
                or SelectType.DescribedListWithDialog or SelectType.ListWithCaution:
                if (element.Options.Count == 0) return null;
                return control with
                {
                    Options = element.Options,
                    NeedsConfirmation = element.SelectType is SelectType.ListWithCaution or SelectType.DescribedListWithDialog,
                };

            case SelectType.OnOff:
                return control with { Kind = ControlKind.Toggle };

            case SelectType.Picker:
                var range = new PayloadCursor(detail);
                double minimum = detail.Length >= 2 ? range.Int16() : 0;
                double maximum = detail.Length >= 4 ? range.Int16() : 0;
                int interval = detail.Length >= 6 ? range.UInt16() : 1;
                int decimals = detail.Length >= 7 ? Math.Min((int)range.Byte(), 6) : 0;
                string? unit = detail.Length >= 8 ? range.Byte() switch { 1 => "Hz", 2 => "kHz", 3 => "MHz", _ => null } : null;
                if (maximum <= minimum) return null;
                double scale = Math.Pow(10, decimals);
                return control with
                {
                    Kind = ControlKind.Number, Minimum = minimum / scale, Maximum = maximum / scale,
                    Step = Math.Max(interval, 1) / scale, Decimals = decimals, Unit = unit,
                };

            case SelectType.WarpSlider or SelectType.LateralSlider or SelectType.JogDial:
                if (Signed(1, 0) <= Signed(0, 0)) return null;
                return control with
                {
                    Kind = ControlKind.Number, Minimum = Signed(0, 0), Maximum = Signed(1, 0),
                    Step = detail.Length > 2 ? Math.Max((int)detail[2], 1) : 1,
                };

            case SelectType.PlusMinus:
                return control with { Kind = ControlKind.Stepper, Minimum = Signed(0, 0), Maximum = Signed(1, 0) };

            case SelectType.EqualiserBands:
                if (detail.Length < 2 || detail[0] == 0 || detail[1] < 2) return null;
                // Levels count from 1 on the wire; show them centred on zero.
                int half = (detail[1] - 1) / 2;
                return control with
                {
                    Kind = ControlKind.Equaliser,
                    Options = element.Options,
                    Bands = Enumerable.Range(1, detail[0]).Select(b => new ControlBand(b, $"Band {b}")).ToArray(),
                    Minimum = -half, Maximum = detail[1] - 1 - half,
                };

            case SelectType.HighMidLow:
                return control with { Options = [new(0, "High"), new(1, "Medium"), new(2, "Low")] };

            case SelectType.Execute:
                return control with { Kind = ControlKind.Action, NeedsConfirmation = true };

            case SelectType.Label or SelectType.TimeZone:
                return control with { Kind = ControlKind.Label };

            default:
                return null; // a type OpenSSC doesn't know how to edit
        }
    }

    private ControlArea AreaOf(byte type) => (isSystem, type) switch
    {
        (false, _) => ControlArea.Sound,
        (true, SystemType.SpeakerSetup) => ControlArea.Sound,
        (true, SystemType.Lighting) => ControlArea.Lighting,
        (true, SystemType.PowerStatus) => ControlArea.Power,
        _ => ControlArea.System,
    };

    private string DefaultName(byte type) => (isSystem, type) switch
    {
        (false, SoundType.Equaliser) => "Equaliser",
        (false, SoundType.SoundMode) => "Sound mode",
        (false, SoundType.SoundField) => "Sound field",
        (false, _) => "Sound settings",
        (true, SystemType.SpeakerSetup) => "Speaker set-up",
        (true, SystemType.Display) => "Display",
        (true, SystemType.PowerStatus) => "Power",
        (true, SystemType.ClockTimer) => "Clock and timer",
        (true, SystemType.Lighting) => "Lighting",
        _ => "System settings",
    };

    private sealed class Category
    {
        public string? Name;
        public readonly List<Child> Children = [];
        public readonly Dictionary<int, Element> Elements = [];
    }

    private sealed record Child(int Parent, int Id, string Name);

    private sealed record Element(byte SelectType, byte[] Detail, List<ControlOption> Options);
}
