using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.MusicCentre.Mc1;

/// <summary>
/// The later Music Centre protocol. The host asks for everything: protocol version, identity, the
/// functions the device has, and a settings tree. Each setting's status then gives its range or
/// choices, and its parameter the current value.
/// </summary>
public sealed class Mc1Session : MusicCentreSession
{
    private const byte HostClock = 0x00, HostLanguage = 0x01, LanguageEnglish = 0x01;
    private const byte VolumeUp = 0x00, VolumeDown = 0x01;
    private const string SourceKey = "source";

    /// <summary>How long a device may take to switch source.</summary>
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(5);

    private readonly Dictionary<ushort, Mc1Setting> _settings = [];

    /// <summary>How each setting is edited, including read-only ones, which the app is given as labels.</summary>
    private readonly Dictionary<ushort, DeviceControl> _editors = [];

    /// <summary>Statuses from set-up, applied once the controls exist.</summary>
    private readonly Dictionary<ushort, byte[]> _statuses = [];

    private uint _version;
    private bool _hasBattery;

    public Mc1Session(IByteTransport transport, string tag, SessionOptions? options = null)
        : base(transport, FrameType.SpeakerTable1, tag, options) { }

    public override string ProtocolDescription => $"Music Centre (MC1), version {_version >> 24}.{_version & 0xFFFFFF}";

    // ------------------------------------------------------------------ handshake

    protected override async Task HandshakeAsync(CancellationToken cancellationToken)
    {
        var ct = cancellationToken;
        if (Options.SettleDelay > TimeSpan.Zero) await Task.Delay(Options.SettleDelay, Options.Time, ct).ConfigureAwait(false);

        byte[]? protocol = null;
        for (int attempt = 0; attempt < 2 && protocol is null && IsOpen; attempt++)
            protocol = await QueryAsync(Mc1Message.ProtocolQuery, 0x00, ct).ConfigureAwait(false);
        if (!IsOpen) throw SessionException.Closed(CloseReason);
        if (protocol is null) throw new SessionException("The device did not answer the protocol query.");
        _version = Read(protocol, p => new PayloadCursor(p, 2).UInt32(), 0u);

        byte[] wantedHostInfo = Read(await QueryAsync(Mc1Message.CapabilityQuery, 0x00, ct).ConfigureAwait(false), ReadHostInfoRequest, []);
        string? model = await QueryTextAsync(0x00, ct).ConfigureAwait(false);
        string? firmware = await QueryTextAsync(0x01, ct).ConfigureAwait(false);
        var colour = await QueryAsync(Mc1Message.DeviceInfoQuery, 0x03, ct).ConfigureAwait(false);
        Identity = new DeviceIdentity(model, firmware, null, colour?.ElementAtOrDefault(2));

        var functions = ReadList(await QueryAsync(Mc1Message.FunctionsQuery, 0x00, ct).ConfigureAwait(false));
        Log.Info($"[{Tag}] MC1 protocol {_version:X8}, functions {Convert.ToHexString(functions)}");
        await SendHostInfoAsync(wantedHostInfo, ct).ConfigureAwait(false);

        var controls = new List<DeviceControl>();
        foreach (byte function in functions)
            if (await DescribeVolumeAsync(function, ct).ConfigureAwait(false) is { } volume) controls.Add(volume);
        if (functions.Contains(Mc1Function.SourceChange) && await DescribeSourcesAsync(ct).ConfigureAwait(false) is { } sources)
            controls.Add(sources);
        if (functions.Contains(Mc1Function.Settings)) controls.AddRange(await DescribeSettingsAsync(ct).ConfigureAwait(false));
        if (functions.Contains(Mc1Function.Restart)) controls.Add(PowerAction(Mc1Function.Restart, "Restart"));
        if (functions.Contains(Mc1Function.PowerOff)) controls.Add(PowerAction(Mc1Function.PowerOff, "Turn off"));
        _hasBattery = functions.Contains(Mc1Function.Battery);

        SetControls(controls);
        foreach (var control in controls)
            if (control.Kind is ControlKind.Action or ControlKind.Stepper) UpdateState(control.Key, s => s);
        foreach (var (id, status) in _statuses) ApplyStatus(id, status);
    }

    /// <summary>Asks one question and waits for its answer, which has the next message ID and the same function.</summary>
    private Task<byte[]?> QueryAsync(byte id, byte function, CancellationToken ct) =>
        RequestAsync([id, function], p => p.Length >= 2 && p[0] == id + 1 && p[1] == function, ct);

    private async Task<string?> QueryTextAsync(byte what, CancellationToken ct) =>
        Read(await QueryAsync(Mc1Message.DeviceInfoQuery, what, ct).ConfigureAwait(false), p => p.Length > 2 ? new PayloadCursor(p, 2).Text() : null, null);

    /// <summary><c>[id, function, count, items…]</c></summary>
    private static byte[] ReadList(byte[]? reply)
    {
        if (reply is not { Length: > 2 }) return [];
        var cursor = new PayloadCursor(reply, 2);
        return cursor.Take(Math.Min(cursor.Byte(), cursor.Remaining)).ToArray();
    }

    /// <summary>The device's ID comes first, then the kinds of host information it wants.</summary>
    private static byte[] ReadHostInfoRequest(byte[] reply)
    {
        if (reply.Length <= 4) return [];
        var cursor = new PayloadCursor(reply, 3);
        cursor.Text();
        return cursor.Remaining == 0 ? [] : cursor.Take(Math.Min(cursor.Byte(), cursor.Remaining)).ToArray();
    }

    private async Task SendHostInfoAsync(byte[] wanted, CancellationToken ct)
    {
        foreach (byte kind in wanted)
        {
            var now = Options.Time.GetLocalNow();
            byte[]? payload = kind switch
            {
                HostClock => [Mc1Message.HostInfoSet, kind, PayloadText.Bcd(now.Hour), PayloadText.Bcd(now.Minute), PayloadText.Bcd(now.Second)],
                HostLanguage => [Mc1Message.HostInfoSet, kind, LanguageEnglish],
                _ => null,
            };
            if (payload is not null)
                await RequestAsync(payload, p => p.Length >= 2 && p[0] == Mc1Message.HostInfoResult && p[1] == kind, ct).ConfigureAwait(false);
        }
    }

    private static string VolumeKey(byte function) => $"volume:{function:X2}";

    private async Task<DeviceControl?> DescribeVolumeAsync(byte function, CancellationToken ct)
    {
        var control = new DeviceControl
        {
            Key = VolumeKey(function), Group = "Volume", Area = ControlArea.Volume, Kind = ControlKind.Number,
            Title = function switch
            {
                Mc1Function.MainVolume or Mc1Function.MainUpDown => "Volume",
                Mc1Function.SubwooferVolume or Mc1Function.SubwooferUpDown => "Subwoofer",
                Mc1Function.RearVolume or Mc1Function.RearUpDown => "Rear speakers",
                _ => "Mute",
            },
        };
        switch (function)
        {
            case Mc1Function.MainVolume or Mc1Function.SubwooferVolume or Mc1Function.RearVolume:
                var range = await QueryAsync(Mc1Message.VolumeCapabilityQuery, function, ct).ConfigureAwait(false);
                if (range is not { Length: >= 4 } || unchecked((sbyte)range[3] <= (sbyte)range[2])) return null;
                return control with { Minimum = unchecked((sbyte)range[2]), Maximum = unchecked((sbyte)range[3]) };
            case Mc1Function.MainUpDown or Mc1Function.SubwooferUpDown or Mc1Function.RearUpDown:
                return control with { Kind = ControlKind.Stepper };
            case Mc1Function.Mute or Mc1Function.MuteCycle:
                return control with { Kind = ControlKind.Toggle };
            default:
                return null;
        }
    }

    private async Task<DeviceControl?> DescribeSourcesAsync(CancellationToken ct)
    {
        var sources = ReadList(await QueryAsync(Mc1Message.SourceCapabilityQuery, Mc1Function.SourceChange, ct).ConfigureAwait(false));
        return sources.Length == 0 ? null : new DeviceControl
        {
            Key = SourceKey, Title = "Input source", Group = "Input source", Area = ControlArea.Source, Kind = ControlKind.Choice,
            Options = sources.Distinct().Select(s => new ControlOption(s, SourceNames.Mc1(s))).ToArray(),
        };
    }

    private static DeviceControl PowerAction(byte function, string title) => new()
    {
        Key = $"power:{function:X2}", Title = title, Group = "Power", Area = ControlArea.Power, Kind = ControlKind.Action, NeedsConfirmation = true,
    };

    // ------------------------------------------------------------------ settings

    /// <summary>Fetches the tree and every setting's status, which holds what is needed to edit it.</summary>
    private async Task<List<DeviceControl>> DescribeSettingsAsync(CancellationToken ct)
    {
        var controls = new List<DeviceControl>();
        var reply = await RequestAsync([Mc1Message.SettingsCapabilityQuery, Mc1Function.Settings],
            p => p.Length >= 4 && p[0] == Mc1Message.SettingsCapabilityQuery + 1, ct, Options.DescriptionTimeout).ConfigureAwait(false);
        if (reply is null)
        {
            Log.Warn($"[{Tag}] the device sent no settings tree");
            return controls;
        }

        IReadOnlyList<Mc1Setting> tree;
        try { tree = Mc1SettingTree.Parse(reply[4..]); }
        catch (Exception ex) when (ex is InvalidDataException or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            Log.Warn($"[{Tag}] can't read the settings tree: {ex.Message}");
            return controls;
        }

        foreach (var setting in tree)
        {
            if (!IsOpen) break;
            _settings[setting.Id] = setting;
            var (high, low) = Split(setting.Id);
            var status = await RequestAsync([Mc1Message.SettingsStatusQuery, setting.Function, high, low],
                p => IsAbout(p, Mc1Message.SettingsStatusReply, setting), ct).ConfigureAwait(false);
            if (status is null)
            {
                Log.Warn($"[{Tag}] no status for \"{setting.Title}\" ({setting.Id:X4}); leaving it out");
                continue;
            }
            if (Read(status, p => Describe(setting, p), null) is not { } editor) continue;
            _editors[setting.Id] = editor;
            _statuses[setting.Id] = status;
            controls.Add(Published(setting, editor));
        }
        return controls;
    }

    private static bool IsAbout(byte[] p, byte message, Mc1Setting setting) =>
        p.Length >= 4 && p[0] == message && p[1] == setting.Function && BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(2)) == setting.Id;

    /// <summary>Settings that can't be written are shown as text.</summary>
    private static DeviceControl Published(Mc1Setting setting, DeviceControl editor) =>
        setting.CanWrite || editor.Kind == ControlKind.Action ? editor : editor with { Kind = ControlKind.Label };

    /// <summary>
    /// Reads a status: <c>[id, function, setting, name type, name, availability, confirmation…]</c>, then
    /// the range or the choices. Returns null if it isn't something a person can edit.
    /// </summary>
    private static DeviceControl? Describe(Mc1Setting setting, byte[] status)
    {
        var cursor = ReadStatusHeader(status, out string name, out _, out bool asksFirst);
        var control = new DeviceControl
        {
            Key = setting.Key, Title = name.Length > 0 ? name : setting.Title, Group = setting.Group, Area = setting.Area,
            Kind = ControlKind.Toggle, NeedsConfirmation = asksFirst,
        };
        switch (setting.Function)
        {
            case Mc1Function.Boolean:
                return control;
            case Mc1Function.Execute:
                return control with { Kind = ControlKind.Action, NeedsConfirmation = true };
            case Mc1Function.Text:
                cursor.Byte(); // what to do after the change
                cursor.Byte(); // which characters are allowed
                return control with { Kind = ControlKind.Text, MaximumLength = cursor.Byte() };
            case Mc1Function.RangeInteger:
                cursor.Byte();
                control = control with { Kind = ControlKind.Number, Minimum = cursor.Int32(), Maximum = cursor.Int32(), Step = Math.Max((int)cursor.Byte(), 1) };
                return control.Maximum > control.Minimum ? control : null;
            case Mc1Function.RangeFloat:
                cursor.Byte();
                double low = Tidy(cursor.Single()), high = Tidy(cursor.Single());
                return high > low ? control with { Kind = ControlKind.Number, Minimum = low, Maximum = high, Step = 0.1, Decimals = 1 } : null;
            case Mc1Function.EnumText or Mc1Function.EnumInteger or Mc1Function.EnumFloat:
                var choices = ReadChoices(setting.Function, ref cursor);
                return choices.Count == 0 ? null : control with
                {
                    Kind = ControlKind.Choice,
                    Options = choices.Select((c, i) => new ControlOption(i, c.Label)).ToArray(),
                };
            default:
                return null;
        }
    }

    /// <summary>Reads the part every status starts with, leaving the cursor on what follows.</summary>
    private static PayloadCursor ReadStatusHeader(byte[] status, out string name, out bool isAvailable, out bool asksFirst)
    {
        var cursor = new PayloadCursor(status, 4);
        name = ReadText(ref cursor);
        isAvailable = cursor.Byte() == 0x00;
        asksFirst = cursor.Byte() != 0x00;
        return cursor;
    }

    /// <summary>A text type (0 for the ID of a translated text, 1 for the text itself), a length and the text.</summary>
    private static string ReadText(ref PayloadCursor cursor)
    {
        bool isId = cursor.Byte() == 0x00;
        string text = cursor.Text();
        return isId ? PayloadText.Humanise(text) : text;
    }

    private static List<(string Label, bool IsAvailable)> ReadChoices(byte function, ref PayloadCursor cursor)
    {
        int count = cursor.Byte();
        var choices = new List<(string, bool)>(count);
        for (int i = 0; i < count; i++)
        {
            bool available = cursor.Byte() == 0x00;
            cursor.Take(2); // confirmations before and after
            choices.Add((function switch
            {
                Mc1Function.EnumInteger => cursor.Int32().ToString(CultureInfo.CurrentCulture),
                Mc1Function.EnumFloat => Tidy(cursor.Single()).ToString(CultureInfo.CurrentCulture),
                _ => ReadText(ref cursor),
            }, available));
        }
        return choices;
    }

    /// <summary>Drops the noise from turning a 32-bit float into a double: 0.1 rather than 0.100000001.</summary>
    private static double Tidy(float value) => Math.Round(value, 4);

    private static (byte High, byte Low) Split(ushort id) => ((byte)(id >> 8), (byte)id);

    // ------------------------------------------------------------------ reading

    public override async Task RefreshAsync(CancellationToken cancellationToken)
    {
        foreach (var control in Controls)
        {
            if (cancellationToken.IsCancellationRequested || !IsOpen) return;
            if (QueryFor(control.Key) is { } query) await SendAsync(query, cancellationToken).ConfigureAwait(false);
        }
    }

    public override async Task RefreshBatteryAsync(CancellationToken cancellationToken)
    {
        if (_hasBattery) await SendAsync([Mc1Message.PowerStatusQuery, Mc1Function.Battery], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The message that asks for a control's value, or null if it has none to ask for.</summary>
    private byte[]? QueryFor(string key)
    {
        if (key == SourceKey) return [Mc1Message.SourceQuery, Mc1Function.SourceChange];
        if (VolumeFunction(key) is { } volume)
            return volume is Mc1Function.MainUpDown or Mc1Function.SubwooferUpDown or Mc1Function.RearUpDown ? null : [Mc1Message.VolumeQuery, volume];
        if (SettingOf(key) is not { CanRead: true } setting || setting.Function == Mc1Function.Execute) return null;
        var (high, low) = Split(setting.Id);
        return [Mc1Message.SettingsQuery, setting.Function, high, low];
    }

    private static byte? VolumeFunction(string key) =>
        key.StartsWith("volume:", StringComparison.Ordinal) ? byte.Parse(key[7..], NumberStyles.HexNumber, CultureInfo.InvariantCulture) : null;

    private Mc1Setting? SettingOf(string key) =>
        key.StartsWith("setting:", StringComparison.Ordinal)
            ? _settings.GetValueOrDefault(ushort.Parse(key[8..], NumberStyles.HexNumber, CultureInfo.InvariantCulture))
            : null;

    // ------------------------------------------------------------------ writing

    public override async Task<bool> WriteAsync(DeviceControl control, ControlWrite write, CancellationToken cancellationToken = default)
    {
        byte[]? payload;
        if (control.Key == SourceKey) payload = [Mc1Message.SourceSet, Mc1Function.SourceChange, (byte)write.Value];
        else if (VolumeFunction(control.Key) is { } volume) payload = VolumeWrite(volume, control, write);
        else if (control.Key.StartsWith("power:", StringComparison.Ordinal))
            payload = [Mc1Message.PowerSet, byte.Parse(control.Key[6..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)];
        else payload = SettingOf(control.Key) is { } setting ? SettingWrite(setting, control, write) : null;
        if (payload is null) return false;

        // The device announces the source itself once it has switched, which can take a moment.
        if (control.Key == SourceKey)
            return await RequestAsync(payload, p => p[0] == Mc1Message.SourceNotify, cancellationToken, SourceTimeout).ConfigureAwait(false) is not null;

        bool sent = await SendAsync(payload, cancellationToken).ConfigureAwait(false);
        // Read it back, so its state is what the device kept rather than what was asked for.
        if (sent && QueryFor(control.Key) is { } query)
            await RequestAsync(query, p => p.Length > 1 && p[0] == query[0] + 1 && p[1] == query[1], cancellationToken).ConfigureAwait(false);
        return sent;
    }

    private static byte[] VolumeWrite(byte function, DeviceControl control, ControlWrite write) => function switch
    {
        Mc1Function.MainVolume or Mc1Function.SubwooferVolume or Mc1Function.RearVolume =>
            [Mc1Message.VolumeSet, function, unchecked((byte)(sbyte)Math.Clamp(write.Value, control.Minimum, control.Maximum))],
        Mc1Function.Mute => [Mc1Message.VolumeSet, function, write.Value != 0 ? (byte)1 : (byte)0],
        Mc1Function.MuteCycle => [Mc1Message.VolumeSet, function],
        _ => [Mc1Message.VolumeSet, function, write.Value > 0 ? VolumeUp : VolumeDown],
    };

    private static byte[]? SettingWrite(Mc1Setting setting, DeviceControl control, ControlWrite write)
    {
        if (!setting.CanWrite && setting.Function != Mc1Function.Execute) return null;
        var number = new byte[4];
        byte[] value;
        switch (setting.Function)
        {
            case Mc1Function.Boolean:
                value = [write.Value != 0 ? (byte)0x00 : (byte)0x01]; // 0 means on
                break;
            case Mc1Function.EnumText or Mc1Function.EnumInteger or Mc1Function.EnumFloat:
                value = [(byte)write.Value];
                break;
            case Mc1Function.RangeInteger:
                BinaryPrimitives.WriteInt32BigEndian(number, (int)Math.Round(Math.Clamp(write.Value, control.Minimum, control.Maximum)));
                value = number;
                break;
            case Mc1Function.RangeFloat:
                BinaryPrimitives.WriteSingleBigEndian(number, (float)Math.Clamp(write.Value, control.Minimum, control.Maximum));
                value = number;
                break;
            case Mc1Function.Text:
                value = [0x01, .. PayloadText.Prefixed(write.Text ?? "", control.MaximumLength ?? 255)];
                break;
            case Mc1Function.Execute:
                value = [];
                break;
            default:
                return null;
        }
        var (high, low) = Split(setting.Id);
        return [Mc1Message.SettingsSet, setting.Function, high, low, .. value];
    }

    // ------------------------------------------------------------------ messages

    protected override void OnMessage(byte[] payload)
    {
        switch (payload[0])
        {
            case Mc1Message.VolumeReply or Mc1Message.VolumeNotify:
                double level = payload[1] is Mc1Function.Mute or Mc1Function.MuteCycle ? payload[2] : unchecked((sbyte)payload[2]);
                UpdateState(VolumeKey(payload[1]), s => s with { Value = level });
                break;
            case Mc1Message.SourceReply or Mc1Message.SourceNotify:
                UpdateState(SourceKey, s => s with { Value = payload[2] });
                break;
            case Mc1Message.PowerStatusReply or Mc1Message.PowerStatusNotify when payload[1] == Mc1Function.Battery && payload[2] <= 100:
                UpdateBattery(new MusicCentreBattery(payload[2], payload[3] != 0x00));
                break;
            case Mc1Message.SettingsStatusReply or Mc1Message.SettingsStatusNotify:
                ApplyStatus(BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(2)), payload);
                break;
            case Mc1Message.SettingsReply or Mc1Message.SettingsNotify:
                ApplyValue(BinaryPrimitives.ReadUInt16BigEndian(payload.AsSpan(2)), payload);
                break;
        }
    }

    /// <summary>Availability, and possibly a new range or new choices. During set-up there is no control to update yet.</summary>
    private void ApplyStatus(ushort id, byte[] p)
    {
        if (!_settings.TryGetValue(id, out var setting) || p[1] != setting.Function || FindControl(setting.Key) is not { } current) return;
        if (Describe(setting, p) is not { } editor) return;
        _editors[id] = editor;
        var published = Published(setting, editor);
        // Records compare lists by reference, so compare those by content.
        if (!published.Options.SequenceEqual(current.Options) || published with { Options = current.Options, Bands = current.Bands } != current)
            ReplaceControl(published);

        var cursor = ReadStatusHeader(p, out _, out bool available, out _);
        var disabled = new HashSet<int>();
        if (setting.Function is Mc1Function.EnumText or Mc1Function.EnumInteger or Mc1Function.EnumFloat)
        {
            var choices = ReadChoices(setting.Function, ref cursor);
            for (int i = 0; i < choices.Count; i++)
                if (!choices[i].IsAvailable) disabled.Add(i);
        }
        UpdateState(setting.Key, s => s with { IsEnabled = available, DisabledOptions = disabled });
    }

    private void ApplyValue(ushort id, byte[] p)
    {
        if (!_settings.TryGetValue(id, out var setting) || p[1] != setting.Function || !_editors.TryGetValue(id, out var editor)) return;
        var cursor = new PayloadCursor(p, 4);
        double? value = null;
        string? text = null;
        switch (setting.Function)
        {
            case Mc1Function.Boolean: value = cursor.Byte() == 0x00 ? 1 : 0; break;
            case Mc1Function.EnumText or Mc1Function.EnumInteger or Mc1Function.EnumFloat: value = cursor.Byte(); break;
            case Mc1Function.RangeInteger: value = cursor.Int32(); break;
            case Mc1Function.RangeFloat: value = Tidy(cursor.Single()); break;
            case Mc1Function.Text: text = ReadText(ref cursor); break;
            default: return; // the result of an action
        }
        text ??= editor.Kind switch
        {
            ControlKind.Toggle => value == 1 ? "On" : "Off",
            ControlKind.Choice => editor.Options.FirstOrDefault(o => o.Id == value)?.Label,
            _ => value?.ToString(CultureInfo.CurrentCulture),
        };
        UpdateState(setting.Key, s => s with { Value = value, Text = text });
    }
}
