using System.Buffers.Binary;
using OpenSSC.Core.Diagnostics;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Sessions;
using OpenSSC.Core.Transport;

namespace OpenSSC.Core.MusicCentre.Tandem;

/// <summary>
/// The original Music Centre (SongPal) protocol, used by soundbars, speakers and audio systems from
/// about 2013 onwards. The device speaks first: it announces its protocol version and sources, the
/// host sends the time and its language, and the device then describes itself and its settings
/// until it says it's done.
/// </summary>
public sealed class TandemSession : MusicCentreSession
{
    /// <summary>From this protocol version on, sources are numbered and the handshake has explicit steps.</summary>
    private const int NumberedSourcesVersion = 0x5000;

    private const string VolumeKey = "volume", SubwooferKey = "subwoofer", RearKey = "rear", MuteKey = "mute", SourceKey = "source";
    private const byte LanguageEnglish = 0x01;
    private const byte VolumeDown = 0x00, VolumeUp = 0x01, VolumeDirect = 0x02;

    private const byte BluetoothSource = 0x0B;

    /// <summary>How long a device may take to answer the check after leaving the Bluetooth input.</summary>
    private static readonly TimeSpan SourceCheckTimeout = TimeSpan.FromSeconds(4);

    /// <summary>How long a device may take to switch source.</summary>
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, TandemItem> _items = [];
    private readonly TaskCompletionSource<byte[]> _introduction = NewSignal();
    private TaskCompletionSource<byte[]> _described = NewSignal();
    private Description _description = new();
    private int _version;
    private List<Source> _sources = [];
    private bool _hasBattery;
    private bool _operational;
    private volatile int _introductions;
    private CancellationToken _sessionToken;

    public TandemSession(IByteTransport transport, string tag, SessionOptions? options = null)
        : base(transport, FrameType.Generic, tag, options) { }

    public override string ProtocolDescription => $"Music Centre (Tandem), version {_version >> 12:X}.{_version & 0xFFF:X3}";

    // ------------------------------------------------------------------ handshake

    protected override async Task HandshakeAsync(CancellationToken cancellationToken)
    {
        _sessionToken = cancellationToken;
        var introduction = await WaitAsync(_introduction.Task, Options.IntroductionDelay, cancellationToken).ConfigureAwait(false);

        // Quiet so far: ask the device to introduce itself, in both forms the protocol has.
        foreach (byte[] restart in new byte[][] { [TandemMessage.RestartRequest], [TandemMessage.RestartRequest, 0x00] })
        {
            if (introduction is not null || !IsOpen) break;
            await SendAsync(restart, cancellationToken).ConfigureAwait(false);
            introduction = await WaitAsync(_introduction.Task, Options.ReplyTimeout * 2, cancellationToken).ConfigureAwait(false);
        }
        if (!IsOpen) throw SessionException.Closed(CloseReason);
        if (introduction is null) throw new SessionException("The device did not introduce itself.");

        await DescribeAsync(cancellationToken).ConfigureAwait(false);
        _operational = true;
    }

    /// <summary>
    /// Exchanges settings and collects the device's description of itself. If the device introduces
    /// itself again part-way, it has started over, so this does too.
    /// </summary>
    private async Task DescribeAsync(CancellationToken ct)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            int introduction = _introductions;
            await DescribeOnceAsync(ct).ConfigureAwait(false);
            if (introduction == _introductions) return;
        }
        throw new SessionException("The device kept starting over.");
    }

    private async Task DescribeOnceAsync(CancellationToken ct)
    {
        bool stepped = _version >= NumberedSourcesVersion;
        if (stepped) await SendAsync([TandemMessage.InitialLink, 0x01], ct).ConfigureAwait(false);       // host details follow
        else await SendAsync([TandemMessage.LauncherStatus, 0x02, 0x01], ct).ConfigureAwait(false);      // app in front, top screen

        var now = Options.Time.GetLocalNow();
        await SendAsync([TandemMessage.Clock, PayloadText.Bcd(now.Hour), PayloadText.Bcd(now.Minute), PayloadText.Bcd(now.Second)], ct).ConfigureAwait(false);
        await SendAsync([TandemMessage.HostSettings, 0x00, 0x00, LanguageEnglish], ct).ConfigureAwait(false); // don't read messages or content aloud
        if (stepped) await SendAsync([TandemMessage.InitialLink, 0x02], ct).ConfigureAwait(false);       // device details, please

        bool complete = await WaitAsync(_described.Task, Options.DescriptionTimeout, ct).ConfigureAwait(false) is not null;
        if (!IsOpen) throw SessionException.Closed(CloseReason);
        if (!complete)
        {
            if (_description.IsEmpty) throw new SessionException("The device didn't describe its settings.");
            Log.Warn($"[{Tag}] the device didn't finish describing itself; using what arrived");
        }
        if (stepped) await SendAsync([TandemMessage.InitialLink, 0x00], ct).ConfigureAwait(false);
        ApplyDescription();
    }

    /// <summary>
    /// The device's opening message: <c>[00, version, version, model kind, count, sources…]</c>. It
    /// arrives when the channel opens, and again whenever the device starts over.
    /// </summary>
    private void OnIntroduction(byte[] payload)
    {
        var cursor = new PayloadCursor(payload, 1);
        _version = cursor.UInt16();
        byte modelKind = cursor.Byte();
        int count = cursor.Byte();
        var sources = new List<Source>();
        for (int i = 0; i < count; i++)
        {
            byte code = cursor.Byte();
            byte number = _version >= NumberedSourcesVersion ? cursor.Byte() : (byte)0;
            if (SourceNames.Tandem(code) is { } name) sources.Add(new Source(code, number, name));
        }
        _sources = sources;
        _description = new Description();
        _introductions++;
        Log.Info($"[{Tag}] Tandem protocol {_version:X4}, model kind 0x{modelKind:X2}, sources {string.Join(" ", sources.Select(s => $"{s.Code:X2}.{s.Number}"))}");

        // Let go of a description that will never finish, and get ready for the new one.
        var unfinished = _described;
        _described = NewSignal();
        unfinished.TrySetResult(payload);
        _introduction.TrySetResult(payload);

        if (!_operational) return;
        // The device started over, for example after a mode change. Set up again on the same channel.
        _operational = false;
        _ = RestartAsync();
    }

    private async Task RestartAsync()
    {
        try
        {
            await Task.Run(() => DescribeAsync(_sessionToken), _sessionToken).ConfigureAwait(false);
            _operational = true;
            RaiseRestarted();
        }
        catch (Exception ex)
        {
            // Closing the channel makes the connection start again from the beginning.
            Log.Warn($"[{Tag}] set-up after a device restart failed: {ex.Message}");
            await CloseAsync().ConfigureAwait(false);
        }
    }

    protected override bool IsRestart(byte[] payload) => payload.Length > 0 && payload[0] == TandemMessage.ConnectRequest;

    private void ApplyDescription()
    {
        var d = _description;
        Identity = new DeviceIdentity(d.Model, d.Firmware, null, d.Colour);
        _hasBattery = d.HasBattery;

        var controls = new List<DeviceControl>();
        void AddLevel(string key, string title, LevelCapability? capability)
        {
            if (capability is not { } c) return;
            controls.Add(new DeviceControl
            {
                Key = key, Title = title, Group = "Volume", Area = ControlArea.Volume,
                Kind = c.IsDirect && c.Steps > 1 ? ControlKind.Number : ControlKind.Stepper,
                Minimum = 0, Maximum = Math.Max(c.Steps - 1, 0),
            });
        }
        AddLevel(VolumeKey, "Volume", d.Volume);
        if (d.MuteIsDirect is not null)
            controls.Add(new DeviceControl { Key = MuteKey, Title = "Mute", Group = "Volume", Area = ControlArea.Volume, Kind = ControlKind.Toggle });
        AddLevel(SubwooferKey, "Subwoofer", d.Subwoofer);
        AddLevel(RearKey, "Rear speakers", d.Rear);

        if (_sources.Count > 0)
            controls.Add(new DeviceControl
            {
                Key = SourceKey, Title = "Input source", Group = "Input source", Area = ControlArea.Source, Kind = ControlKind.Choice,
                Options = _sources.Select((s, i) => new ControlOption(i, NameOf(s, d)) { LeavesBluetooth = s.Code != BluetoothSource }).ToArray(),
            });

        _items.Clear();
        foreach (var item in d.Sound.BuildItems().Concat(d.System.BuildItems()))
        {
            _items[item.Address.Key] = item;
            controls.Add(item.Control);
        }
        SetControls(controls);

        // Nothing reports a state for these until they are used, but they are ready to use now.
        foreach (var control in controls)
            if (control.Kind is ControlKind.Stepper or ControlKind.Action || control.Key == SourceKey) UpdateState(control.Key, s => s);
    }

    /// <summary>The name given on the device, or the kind of source, numbered when there are several.</summary>
    private string NameOf(Source source, Description d)
    {
        if (d.SourceNames.TryGetValue((source.Code, source.Number), out var renamed)) return renamed;
        var alike = _sources.Where(s => s.Code == source.Code).ToList();
        return alike.Count > 1 ? $"{source.Name} {alike.IndexOf(source) + 1}" : source.Name;
    }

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
        if (_hasBattery) await SendAsync([TandemMessage.BatteryQuery], cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The message that asks for a control's value, or null if it has none to ask for.</summary>
    private byte[]? QueryFor(string key) => key switch
    {
        VolumeKey => [TandemMessage.SoundQuery, SoundType.Volume],
        SubwooferKey => [TandemMessage.SoundQuery, SoundType.Subwoofer],
        RearKey => [TandemMessage.SoundQuery, SoundType.Rear],
        MuteKey => [TandemMessage.SoundQuery, SoundType.Mute],
        // Older versions announce the source by themselves and have no query for it.
        SourceKey => _version >= NumberedSourcesVersion ? [TandemMessage.CurrentSourceQuery, 0x00] : null,
        _ => _items.TryGetValue(key, out var item) && item.SelectType != SelectType.Execute ? QueryFor(item) : null,
    };

    private static byte[] QueryFor(TandemItem item)
    {
        var (high, low) = Split(item.Address.ItemId);
        // For an equaliser, also ask for the bands' frequencies.
        byte option = item.SelectType == SelectType.EqualiserBands ? (byte)0x01 : (byte)0x00;
        return item.Address.IsSystem
            ? [TandemMessage.SystemQuery, .. item.Address.Selector, high, low]
            : [TandemMessage.SoundQuery, .. item.Address.Selector, high, low, option];
    }

    // ------------------------------------------------------------------ writing

    public override async Task<bool> WriteAsync(DeviceControl control, ControlWrite write, CancellationToken cancellationToken = default)
    {
        byte[]? payload = control.Key switch
        {
            VolumeKey => LevelSet(SoundType.Volume, control, write),
            SubwooferKey => LevelSet(SoundType.Subwoofer, control, write),
            RearKey => LevelSet(SoundType.Rear, control, write),
            MuteKey => [TandemMessage.SoundSet, SoundType.Mute, _description.MuteIsDirect == true ? (byte)0x01 : (byte)0x00, write.Value != 0 ? (byte)1 : (byte)0],
            SourceKey => SourceSet((int)write.Value),
            _ => _items.TryGetValue(control.Key, out var item) ? ItemSet(item, control, write) : null,
        };
        if (payload is null) return false;

        // The device announces the source itself once it has switched, which can take a moment.
        if (control.Key == SourceKey)
        {
            if (FindControl(SourceKey)?.MayDisconnect(StateOf(SourceKey)?.Value, (int)write.Value) == true) _ = CheckStillThereAsync();
            return await RequestAsync(payload, p => p[0] == TandemMessage.SourceNotify, cancellationToken, SourceTimeout).ConfigureAwait(false) is not null;
        }

        bool sent = await SendAsync(payload, cancellationToken).ConfigureAwait(false);
        // Read the setting back, so its state is what the device kept rather than what was asked for.
        if (sent && control.Kind != ControlKind.Action && QueryFor(control.Key) is { } query)
        {
            byte reply = query[0] == TandemMessage.SystemQuery ? TandemMessage.SystemReply : TandemMessage.SoundReply;
            await RequestAsync(query, p => p.Length > 1 && p[0] == reply && p[1] == query[1], cancellationToken).ConfigureAwait(false);
        }
        return sent;
    }

    /// <summary>
    /// After leaving the Bluetooth input: closes the channel if the device has gone, instead of
    /// showing controls that do nothing. If it is still there, this device doesn't need the warning.
    /// </summary>
    private async Task CheckStillThereAsync()
    {
        await Task.Delay(Options.SourceCheckDelay, Options.Time).ConfigureAwait(false);
        if (!IsOpen || _version < NumberedSourcesVersion) return;
        byte[]? reply = null;
        using var timeout = new CancellationTokenSource(SourceCheckTimeout, Options.Time);
        try
        {
            reply = await RequestAsync([TandemMessage.CurrentSourceQuery, 0x00], p => p[0] == TandemMessage.CurrentSourceReply,
                timeout.Token, SourceCheckTimeout).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { }
        if (!IsOpen) return;
        if (reply is null)
        {
            Log.Info($"[{Tag}] no answer after leaving the Bluetooth input; the device has disconnected");
            CloseReason = "The device disconnected when it left its Bluetooth input. Switch it back to Bluetooth and reconnect it.";
            await CloseAsync().ConfigureAwait(false);
        }
        else if (FindControl(SourceKey) is { } control)
        {
            ReplaceControl(control with { Options = control.Options.Select(o => o with { LeavesBluetooth = false }).ToArray() });
            UpdateState(SourceKey, s => s);
        }
    }

    private static byte[] LevelSet(byte type, DeviceControl control, ControlWrite write) => control.Kind == ControlKind.Stepper
        ? [TandemMessage.SoundSet, type, write.Value > 0 ? VolumeUp : VolumeDown, 0x00]
        : [TandemMessage.SoundSet, type, VolumeDirect, (byte)Math.Clamp(write.Value, 0, control.Maximum)];

    private byte[]? SourceSet(int index)
    {
        if (index < 0 || index >= _sources.Count) return null;
        var source = _sources[index];
        byte[] payload = [TandemMessage.SelectSource, 0x00, 0x01, source.Code, 0x00];
        return _version >= NumberedSourcesVersion ? [.. payload, source.Number, 0x00] : payload;
    }

    private byte[]? ItemSet(TandemItem item, DeviceControl control, ControlWrite write)
    {
        int id = item.Address.ItemId;
        byte type;
        byte[] data;
        switch (item.SelectType)
        {
            // Picking from a list addresses the choice itself, with no value.
            case SelectType.List or SelectType.MultiItemList or SelectType.DescribedList or SelectType.DescribedListWithDialog:
                (id, type, data) = ((int)write.Value, ValueType.None, []);
                break;
            case SelectType.ListWithCaution:
                (id, type, data) = ((int)write.Value, ValueType.Caution, []);
                break;
            case SelectType.EqualiserBands when write.Bands is null:
                (id, type, data) = ((int)write.Value, ValueType.None, []);
                break;
            case SelectType.EqualiserBands:
                // A curve is written to the preset in use, every band at once.
                id = (int?)StateOf(control.Key)?.Value ?? id;
                type = ValueType.AllBands;
                data = write.Bands.OrderBy(b => b.Key)
                    .SelectMany(b => new[] { (byte)b.Key, (byte)(Math.Clamp(b.Value, control.Minimum, control.Maximum) - control.Minimum + 1) }).ToArray();
                break;
            case SelectType.OnOff:
                (type, data) = (ValueType.OnOff, [write.Value != 0 ? (byte)1 : (byte)0]);
                break;
            case SelectType.Picker:
                data = new byte[2];
                type = ValueType.Int16;
                BinaryPrimitives.WriteInt16BigEndian(data, (short)Math.Round(write.Value * Math.Pow(10, control.Decimals)));
                break;
            case SelectType.WarpSlider:
                (type, data) = (ValueType.WarpSlider, [unchecked((byte)(sbyte)Math.Round(write.Value))]);
                break;
            case SelectType.LateralSlider:
                (type, data) = (ValueType.LateralSlider, [unchecked((byte)(sbyte)Math.Round(write.Value))]);
                break;
            case SelectType.PlusMinus:
                (type, data) = (ValueType.PlusMinus, [write.Value > 0 ? (byte)0x00 : (byte)0x01]);
                break;
            case SelectType.HighMidLow:
                (type, data) = (ValueType.HighMidLow, [(byte)write.Value]);
                break;
            case SelectType.Execute:
                (type, data) = (ValueType.Execute, [0x00]);
                break;
            case SelectType.JogDial:
                (type, data) = (ValueType.JogDial, [unchecked((byte)(sbyte)Math.Round(write.Value)), 0x01]);
                break;
            default:
                return null;
        }
        var (high, low) = Split(id);
        byte message = item.Address.IsSystem ? TandemMessage.SystemSet : TandemMessage.SoundSet;
        return [message, .. item.Address.Selector, high, low, type, (byte)data.Length, .. data];
    }

    private static (byte High, byte Low) Split(int id) => ((byte)(id >> 8), (byte)id);

    // ------------------------------------------------------------------ messages

    protected override void OnMessage(byte[] payload)
    {
        switch (payload[0])
        {
            case TandemMessage.ConnectRequest: OnIntroduction(payload); break;
            case TandemMessage.LinkComplete: _described.TrySetResult(payload); break;
            case TandemMessage.SoundCapability or TandemMessage.SystemCapability or TandemMessage.GeneralInfo
                or TandemMessage.CommonInfo or TandemMessage.Rename:
                _description.Add(payload);
                break;
            case TandemMessage.SoundReply: OnSoundReply(payload); break;
            case TandemMessage.SoundChanged: OnSoundChanged(payload); break;
            case TandemMessage.SystemReply: OnSettingReply(payload, isSystem: true); break;
            case TandemMessage.SystemChanged: OnSettingsChanged(payload, isSystem: true); break;
            case TandemMessage.SourceNotify or TandemMessage.CurrentSourceReply: OnSource(payload); break;
            case TandemMessage.BatteryReply or TandemMessage.BatteryNotify: OnBattery(payload); break;
            case TandemMessage.DisconnectRequest: _ = CloseAsync(); break;
        }
    }

    private void OnSoundReply(byte[] p)
    {
        switch (p[1])
        {
            case SoundType.Volume: SetLevel(VolumeKey, p[2]); break;
            case SoundType.Subwoofer: SetLevel(SubwooferKey, p[2]); break;
            case SoundType.Rear: SetLevel(RearKey, p[2]); break;
            case SoundType.Mute: SetLevel(MuteKey, p[2]); break;
            default: OnSettingReply(p, isSystem: false); break;
        }
    }

    private void OnSoundChanged(byte[] p)
    {
        // Volume changes carry the new value in the same place as a reply; settings list what to read again.
        if (p[1] is SoundType.Volume or SoundType.Subwoofer or SoundType.Rear or SoundType.Mute) OnSoundReply(p);
        else OnSettingsChanged(p, isSystem: false);
    }

    private void SetLevel(string key, byte value) => UpdateState(key, s => s with { Value = value });

    /// <summary>
    /// A setting's value: <c>[id, type, (control), item, (option), description, enable, value type, length, value]</c>.
    /// For a list, "item" is the choice that is selected.
    /// </summary>
    private void OnSettingReply(byte[] p, bool isSystem)
    {
        var cursor = new PayloadCursor(p, 1);
        byte type = cursor.Byte();
        byte controlNumber = TandemAddress.HasControlNumber(type) ? cursor.Byte() : (byte)0;
        int id = cursor.UInt16();
        if (FindItem(isSystem, type, controlNumber, id) is not { } item) return;

        if (!isSystem && cursor.Byte() == 0x01) ReadBandFrequencies(item, ref cursor);
        if (cursor.Remaining < 4) return;
        cursor.Byte(); // description code
        bool enabled = cursor.Byte() == 0x00;
        byte valueType = cursor.Byte();
        var data = cursor.Take(Math.Min(cursor.Byte(), cursor.Remaining)).ToArray();
        bool isOption = item.Address.ItemId != id;

        UpdateState(item.Address.Key, state =>
        {
            if (!isOption) state = state with { IsEnabled = enabled };
            else if (enabled) state = state with { IsEnabled = true, DisabledOptions = Without(state.DisabledOptions, id) };
            return Decode(item, state, valueType, data, isOption ? id : null);
        });
    }

    private ControlState Decode(TandemItem item, ControlState state, byte valueType, byte[] data, int? option)
    {
        if (option is { } selected) state = state with { Value = selected };
        var control = FindControl(item.Address.Key) ?? item.Control;
        return valueType switch
        {
            ValueType.OnOff or ValueType.HighMidLow when data.Length >= 1 => state with { Value = data[0] },
            ValueType.Int16 when data.Length >= 2 =>
                state with { Value = BinaryPrimitives.ReadInt16BigEndian(data) / Math.Pow(10, control.Decimals) },
            ValueType.WarpSlider or ValueType.LateralSlider or ValueType.JogDial when data.Length >= 1 =>
                state with { Value = unchecked((sbyte)data[0]) },
            ValueType.AllBands => state with
            {
                Bands = Enumerable.Range(0, data.Length / 2).DistinctBy(i => data[i * 2])
                    .ToDictionary(i => (int)data[i * 2], i => data[i * 2 + 1] - 1 + (int)control.Minimum),
            },
            ValueType.OneBand when data.Length >= 2 => state with
            {
                Bands = new Dictionary<int, int>(state.Bands) { [data[0]] = data[1] - 1 + (int)control.Minimum },
            },
            ValueType.Label or ValueType.TimeZone => state with { Text = System.Text.Encoding.UTF8.GetString(data).TrimEnd('\0', ' ') },
            _ => state,
        };
    }

    private void ReadBandFrequencies(TandemItem item, ref PayloadCursor cursor)
    {
        int count = cursor.Byte();
        var labels = new Dictionary<int, string>();
        for (int i = 0; i < count; i++)
        {
            int band = cursor.Byte(), frequency = cursor.UInt16();
            if (frequency > 0) labels[band] = frequency >= 1000 ? $"{frequency / 1000.0:0.##}k" : $"{frequency}";
        }
        if (FindControl(item.Address.Key) is not { } control || labels.Count == 0) return;
        var bands = control.Bands.Select(b => labels.TryGetValue(b.Id, out var label) ? b with { Label = label } : b).ToArray();
        if (!bands.SequenceEqual(control.Bands)) ReplaceControl(control with { Bands = bands });
    }

    /// <summary>
    /// Settings changed on the device: <c>[id, type, (control), count, (item, enable)…]</c>. No values
    /// are included, so each enabled setting is read again.
    /// </summary>
    private void OnSettingsChanged(byte[] p, bool isSystem)
    {
        var cursor = new PayloadCursor(p, 1);
        byte type = cursor.Byte();
        byte controlNumber = TandemAddress.HasControlNumber(type) ? cursor.Byte() : (byte)0;
        int count = cursor.Byte();
        var changed = new List<TandemItem>();
        for (int i = 0; i < count; i++)
        {
            int id = cursor.UInt16();
            bool enabled = cursor.Byte() == 0x00;
            if (FindItem(isSystem, type, controlNumber, id) is not { } item) continue;
            UpdateState(item.Address.Key, s => item.Address.ItemId == id
                ? s with { IsEnabled = enabled }
                : s with { DisabledOptions = enabled ? Without(s.DisabledOptions, id) : new HashSet<int>(s.DisabledOptions) { id } });
            if (!changed.Contains(item)) changed.Add(item);
        }
        // Not awaited: this runs on the read loop, which has to be free to receive the acknowledgements.
        if (changed.Count > 0)
            _ = Task.Run(async () =>
            {
                foreach (var item in changed.Where(i => i.SelectType != SelectType.Execute))
                    await SendAsync(QueryFor(item), CancellationToken.None).ConfigureAwait(false);
            });
    }

    private static HashSet<int> Without(IReadOnlySet<int> set, int id)
    {
        var copy = new HashSet<int>(set);
        copy.Remove(id);
        return copy;
    }

    /// <summary>The setting with this item ID, or the list this ID is a choice of.</summary>
    private TandemItem? FindItem(bool isSystem, byte type, byte controlNumber, int id)
    {
        if (_items.TryGetValue(new TandemAddress(isSystem, type, controlNumber, id).Key, out var item)) return item;
        return _items.Values.FirstOrDefault(i => i.Address.IsSystem == isSystem && i.Address.Type == type &&
                                                 i.Address.ControlNumber == controlNumber && i.Control.Options.Any(o => o.Id == id));
    }

    /// <summary>
    /// A device can be playing from a source it didn't announce (an HT-MT300 leaves out Bluetooth).
    /// Adds it to the choices and returns its index, or -1 if it isn't a source to show.
    /// </summary>
    private int AddSource(byte code, byte number)
    {
        if (SourceNames.Tandem(code) is not { } name || FindControl(SourceKey) is not { } control) return -1;
        int index = _sources.Count;
        _sources = [.. _sources, new Source(code, number, name)];
        ReplaceControl(control with { Options = [.. control.Options, new ControlOption(index, name) { LeavesBluetooth = code != BluetoothSource }] });
        return index;
    }

    private void OnSource(byte[] p)
    {
        byte code = p[1];
        byte number = _version >= NumberedSourcesVersion && p.Length > 2 ? p[2] : (byte)0;
        int index = _sources.FindIndex(s => s.Code == code && s.Number == number);
        if (index < 0) index = _sources.FindIndex(s => s.Code == code);
        if (index < 0) index = AddSource(code, number);
        UpdateState(SourceKey, s => s with { Value = index >= 0 ? index : null });
    }

    /// <summary>A battery reading. A stereo pair reports two; the lower one is shown.</summary>
    private void OnBattery(byte[] p)
    {
        var levels = new List<MusicCentreBattery>();
        for (int at = 2; at + 2 < p.Length; at += 10)
        {
            if (p[at + 1] <= 100) levels.Add(new MusicCentreBattery(p[at + 1], p[at + 2] != 0x00));
            if (p[1] == 0x00) break;
        }
        if (levels.MinBy(l => l.Percent) is { } lowest) UpdateBattery(lowest);
    }

    private static TaskCompletionSource<byte[]> NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private sealed record Source(byte Code, byte Number, string Name);

    private readonly record struct LevelCapability(bool IsDirect, int Steps);

    /// <summary>What the device has said about itself since its opening message.</summary>
    private sealed class Description
    {
        public readonly TandemSettingTree Sound = new(isSystem: false), System = new(isSystem: true);
        public readonly Dictionary<(byte Code, byte Number), string> SourceNames = [];
        public string? Model, Firmware;
        public byte? Colour;
        public LevelCapability? Volume, Subwoofer, Rear;
        public bool? MuteIsDirect;
        public bool HasBattery;
        public bool IsEmpty = true;

        public void Add(byte[] p)
        {
            IsEmpty = false;
            switch (p[0])
            {
                case TandemMessage.SoundCapability when p[1] is SoundType.Volume or SoundType.Subwoofer or SoundType.Rear:
                    var level = new LevelCapability(p[2] == 0x01, p[3]);
                    if (p[1] == SoundType.Volume) Volume = level;
                    else if (p[1] == SoundType.Subwoofer) Subwoofer = level;
                    else Rear = level;
                    break;
                case TandemMessage.SoundCapability when p[1] == SoundType.Mute: MuteIsDirect = p[2] == 0x01; break;
                case TandemMessage.SoundCapability: Sound.Add(p); break;
                case TandemMessage.SystemCapability: System.Add(p); break;
                case TandemMessage.GeneralInfo when p[1] == 0x00: Model = new PayloadCursor(p, 2).Text(); break;
                case TandemMessage.GeneralInfo when p[1] == 0x01: Firmware = new PayloadCursor(p, 2).Text(); break;
                case TandemMessage.GeneralInfo when p[1] == 0x03: Colour = p[2]; break;
                case TandemMessage.CommonInfo when p[1] == 0x00: HasBattery |= p.AsSpan(3).Contains((byte)0x03); break;
                case TandemMessage.CommonInfo when p[1] == 0x03: HasBattery |= p[2] > 0; break;
                case TandemMessage.Rename when p[1] == 0x00: AddSourceNames(p); break;
            }
        }

        private void AddSourceNames(byte[] p)
        {
            var cursor = new PayloadCursor(p, 2);
            int count = cursor.Byte();
            for (int i = 0; i < count; i++)
            {
                var source = (cursor.Byte(), cursor.Byte());
                if (cursor.Text() is { Length: > 0 } name) SourceNames[source] = name;
            }
        }
    }
}
