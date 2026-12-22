using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using OpenSSC.Core.Framing;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Simulation;

/// <summary>
/// Simulated devices from the Music Centre era, for demo mode and tests. The messages follow
/// docs/MUSIC-CENTRE-PROTOCOL.md and are written out here byte by byte rather than with the session's
/// own code, so that the tests compare two readings of the protocol. The settings are plausible,
/// not captured from hardware.
/// </summary>
public static class SimulatedMusicCentre
{
    private const byte Sound = 0x06, System = 0x0C;
    private const int Root = 0xFFFF;

    // ------------------------------------------------------------------ Tandem

    /// <summary>A soundbar in the style of an HT-MT300, on a Tandem version with the stepped handshake.</summary>
    public static SimulatedDevice TandemSoundbar(string model = "HT-MT300")
    {
        var d = new TandemDevice(0x5010, modelKind: 0x40, (0x17, 0), (0x0B, 0), (0x19, 0), (0x02, 0));
        d.Describe(0x07, [0x00, .. Text(model)]);
        d.Describe(0x07, [0x01, .. Text("1.23")]);
        d.Describe(Sound, [0x01, 0x01, 51]);                                 // volume 0 to 50, direct
        d.Describe(Sound, [0x03, 0x01]);                                     // mute, direct
        d.Describe(Sound, [0x02, 0x01, 13]);                                 // subwoofer 0 to 12
        d.Level(0x01, 18).Level(0x02, 6).Level(0x03, 0);

        d.Name(Sound, 0x12, 0, "Sound field");
        d.List(Sound, 0x12, 0, Root, selected: 0x0101,
            (0x0101, "Auto sound"), (0x0102, "Standard"), (0x0103, "Cinema"), (0x0104, "Music"), (0x0105, "Game"), (0x0106, "News"), (0x0107, "Sports"));
        d.Name(Sound, 0x20, 1, "Night mode");
        d.Toggle(Sound, 0x20, 1, Root, on: false);
        d.Name(Sound, 0x20, 2, "Voice");
        d.Toggle(Sound, 0x20, 2, Root, on: true);

        d.Children(System, 0x10, 0, Root, (0x0001, "Subwoofer placement"), (0x0002, "Audio delay"));
        d.List(System, 0x10, 0, 0x0001, selected: 0x0011, (0x0011, "Upright"), (0x0012, "Under the sofa"));
        d.Number(System, 0x10, 0, 0x0002, selectType: 0x02, value: 50, detail: [0x00, 0x00, 0x01, 0x2C, 0x00, 0x19, 0x00, 0x00], wide: true); // 0 to 300, step 25
        d.Name(System, 0x11, 0, "Display");
        d.List(System, 0x11, 0, Root, selected: 0x0021, (0x0021, "Bright"), (0x0022, "Dark"), (0x0023, "Off"));
        d.Toggle(System, 0x12, 0, Root, on: true);
        d.Name(System, 0x20, 1, "Bluetooth");
        d.Children(System, 0x20, 1, Root, (0x0001, "Bluetooth standby"), (0x0002, "AAC"));
        d.Toggle(System, 0x20, 1, 0x0001, on: true);
        d.Toggle(System, 0x20, 1, 0x0002, on: true);
        return d.Build();
    }

    /// <summary>
    /// A portable audio system on an older Tandem version: the short handshake, unnumbered sources,
    /// volume by steps only, an equaliser with presets, and a battery.
    /// </summary>
    public static SimulatedDevice TandemAudioSystem(string model = "GTK-XB90")
    {
        var d = new TandemDevice(0x4000, modelKind: 0x10, (0x0B, 0), (0x02, 0), (0x05, 0));
        d.Describe(0x07, [0x00, .. Text(model)]);
        d.Describe(0x1E, [0x00, 0x01, 0x03]);                                // one category: battery
        d.Describe(Sound, [0x01, 0x00, 0x00]);                               // volume, up and down only
        d.Level(0x01, 10);
        d.Equaliser(selected: 0x0202, levels: [4, 6, 8, 6, 4], (0x0201, "Flat"), (0x0202, "Rock"), (0x0203, "Custom"));
        return d.Build();
    }

    /// <summary>The behaviour of a Tandem device: introduction, description, then queries and changes.</summary>
    private sealed class TandemDevice(int version, byte modelKind, params (byte Code, byte Number)[] sources)
    {
        private readonly List<byte[]> _description = [];
        private readonly Dictionary<byte, byte> _levels = [];
        private readonly List<Setting> _settings = [];
        private int _source;
        private bool Numbered => version >= 0x5000;

        public sealed class Setting(byte family, byte type, byte control, int id, byte valueType)
        {
            public readonly byte Family = family, Type = type, Control = control, ValueType = valueType;
            public readonly int Id = id;
            public int[] Options = [];
            public int Selected;
            public byte[] Data = [];
        }

        public TandemDevice Describe(byte family, byte[] body)
        {
            _description.Add([family, .. body]);
            return this;
        }

        public TandemDevice Level(byte type, byte value)
        {
            _levels[type] = value;
            return this;
        }

        private static byte[] Head(byte type, byte control) => type == 0x20 ? [type, control] : [type];

        public void Name(byte family, byte type, byte control, string name) =>
            Describe(family, [.. Head(type, control), 0x00, .. Text(name)]);

        public void Children(byte family, byte type, byte control, int parent, params (int Id, string Name)[] children) =>
            Describe(family, [.. Head(type, control), 0x01, .. Id(parent), (byte)children.Length, .. children.SelectMany(c => (byte[])[.. Id(c.Id), .. Text(c.Name)])]);

        private Setting Element(byte family, byte type, byte control, int id, byte selectType, byte[] detail, byte valueType, params (int Id, string Name)[] options)
        {
            Describe(family, [.. Head(type, control), 0x02, .. Id(id), selectType, (byte)detail.Length, .. detail, (byte)options.Length,
                .. options.SelectMany(o => (byte[])[0x00, .. Id(o.Id), .. Text(o.Name)])]);
            var setting = new Setting(family, type, control, id, valueType) { Options = options.Select(o => o.Id).ToArray() };
            _settings.Add(setting);
            return setting;
        }

        public void List(byte family, byte type, byte control, int id, int selected, params (int Id, string Name)[] options) =>
            Element(family, type, control, id, 0x00, [], 0x00, options).Selected = selected;

        public void Toggle(byte family, byte type, byte control, int id, bool on) =>
            Element(family, type, control, id, 0x01, [], 0x01).Data = [on ? (byte)1 : (byte)0];

        public void Number(byte family, byte type, byte control, int id, byte selectType, short value, byte[] detail, bool wide) =>
            Element(family, type, control, id, selectType, detail, selectType).Data = wide ? [(byte)(value >> 8), (byte)value] : [(byte)value];

        /// <summary>Five bands of eleven levels. Levels count from 1 on the wire, so 6 is flat.</summary>
        public void Equaliser(int selected, byte[] levels, params (int Id, string Name)[] presets)
        {
            var setting = Element(Sound, 0x10, 0, Root, 0x10, [(byte)levels.Length, 11], 0x10, presets);
            setting.Selected = selected;
            setting.Data = levels.SelectMany((l, i) => new[] { (byte)(i + 1), l }).ToArray();
        }

        public SimulatedDevice Build()
        {
            byte[] introduction = Numbered
                ? [0x00, (byte)(version >> 8), (byte)version, modelKind, (byte)sources.Length, .. sources.SelectMany(s => new[] { s.Code, s.Number }), 0, 0, 0, 0]
                : [0x00, (byte)(version >> 8), (byte)version, modelKind, (byte)sources.Length, .. sources.Select(s => s.Code)];
            var device = new SimulatedDevice(ProtocolGeneration.Gen1) { Protocol = ControlProtocol.MusicCentreTandem };
            void Send(params byte[] p) => device.SendFrame(FrameType.Generic, p);

            device.Opened = () => Send(introduction);
            device.FrameHandler = frame =>
            {
                var p = frame.Payload;
                switch (p[0])
                {
                    case 0x04: Send(introduction); break;
                    // The description follows the last thing the host sends in each handshake.
                    case 0x0F when p[1] == 0x02 && Numbered:
                    case 0x05 when !Numbered:
                        foreach (var message in _description) Send(message);
                        Send(0x03);
                        break;
                    case 0x30:
                        _source = Array.FindIndex(sources, s => s.Code == p[3]);
                        Send(SourceMessage(0x31));
                        break;
                    case 0x35: Send(SourceMessage(0x36)); break;
                    case 0x66: Send(0x67, 0x00, 0x00, 65, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00); break;
                    case 0x91 when _levels.TryGetValue(p[1], out byte level): Send(0x92, p[1], level); break;
                    case 0x93 when _levels.TryGetValue(p[1], out byte current):
                        _levels[p[1]] = p[1] == 0x03 || p[2] == 0x02 ? p[3] : (byte)(current + (p[2] == 0x01 ? 1 : -1));
                        Send(0x94, p[1], _levels[p[1]]);
                        break;
                    case 0x91 or 0xF2:
                        if (Find(p) is { } asked) Send(Reply(asked));
                        break;
                    case 0x93 or 0xF4:
                        if (Find(p) is { } setting) Set(setting, p, Send);
                        break;
                }
            };
            return device;
        }

        private byte[] SourceMessage(byte id) =>
            Numbered ? [id, sources[_source].Code, sources[_source].Number, 0x00] : [id, sources[_source].Code];

        private static int IdAt(byte[] p) => p[1] == 0x20 ? 3 : 2;

        private Setting? Find(byte[] p)
        {
            byte family = p[0] >= 0xF0 ? System : Sound;
            int id = BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(IdAt(p)));
            return _settings.Find(s => s.Family == family && s.Type == p[1] && (p[1] != 0x20 || s.Control == p[2]) &&
                                       (s.Id == id || s.Options.Contains(id)));
        }

        private static byte[] Reply(Setting s)
        {
            bool isSound = s.Family == Sound;
            // A list answers with the ID of the choice, not its own.
            byte[] id = Id(s.Options.Length > 0 ? s.Selected : s.Id);
            byte[] option = !isSound ? []
                : s.Type != 0x10 ? [0x00]
                : [0x01, 5, 1, 0x00, 0x64, 2, 0x01, 0x4A, 3, 0x03, 0xE8, 4, 0x0D, 0x05, 5, 0x27, 0x10]; // 100, 330, 1k, 3.33k, 10k
            return [isSound ? (byte)0x92 : (byte)0xF3, .. Head(s.Type, s.Control), .. id, .. option, 0x00, 0x00, s.ValueType, (byte)s.Data.Length, .. s.Data];
        }

        private static void Set(Setting s, byte[] p, Action<byte[]> send)
        {
            int at = IdAt(p);
            int id = BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(at));
            if (s.Options.Contains(id)) s.Selected = id;
            if (p[at + 2] != 0x00) s.Data = p[(at + 4)..];
            send([s.Family == Sound ? (byte)0x94 : (byte)0xF5, .. Head(s.Type, s.Control), 0x01, .. Id(id), 0x00]);
        }
    }

    // ------------------------------------------------------------------ MC1

    private const string Mc1Tree = """
        {
          "a": { "id": 1, "type": "sound", "txt": "r:Sound", "c": [
            { "id": 17, "type": "es", "txt": "e:SOUND_MODE" },
            { "id": 18, "type": "b", "txt": "r:ClearAudio+" },
            { "id": 19, "type": "eq-w-pre", "txt": "r:Equaliser", "c": [
              { "id": 21, "type": "ri", "txt": "r:Treble" },
              { "id": 20, "type": "ri", "txt": "r:Bass" } ] } ] },
          "b": { "id": 2, "type": "system", "txt": "r:System", "c": [
            { "id": 33, "type": "s", "txt": "r:Device name" },
            { "id": 34, "type": "ei", "txt": "r:Sleep timer (minutes)" },
            { "id": 35, "type": "s", "txt": "r:Serial number", "set": false },
            { "id": 36, "type": "xc", "txt": "r:Forget paired devices" },
            { "id": 37, "type": "something-new", "txt": "r:Unknown" } ] }
        }
        """;

    /// <summary>A speaker that speaks MC1, with volume, sources, a settings tree and a battery.</summary>
    public static SimulatedDevice Mc1Speaker(string model = "SRS-MC1")
    {
        var device = new SimulatedDevice(ProtocolGeneration.Gen1) { Protocol = ControlProtocol.MusicCentreMc1 };
        void Send(params byte[] p) => device.SendFrame(FrameType.SpeakerTable1, p);

        byte volume = 12, muted = 0, source = 0x17;
        var statuses = new Dictionary<int, byte[]>
        {
            // name type and name, available, no question before; then what the type needs
            [17] = [0x00, .. Text("SOUND_MODE"), 0, 0, 3, 0, 0, 0, 1, .. Text("Standard"), 0, 0, 0, 1, .. Text("Live"), 1, 0, 0, 1, .. Text("Party")],
            [18] = [0x01, .. Text("ClearAudio+"), 0, 0, 0],
            [20] = [0x01, .. Text("Bass"), 0, 0, 0, .. Int(-10), .. Int(10), 1, 0],
            [21] = [0x01, .. Text("Treble"), 0, 0, 0, .. Int(-10), .. Int(10), 1, 0],
            [33] = [0x01, .. Text("Device name"), 0, 0, 0, 0, 32],
            [34] = [0x01, .. Text("Sleep timer (minutes)"), 0, 0, 3, 0, 0, 0, .. Int(0), 0, 0, 0, .. Int(30), 0, 0, 0, .. Int(60)],
            [35] = [0x01, .. Text("Serial number"), 0, 0, 0, 0, 32],
            [36] = [0x01, .. Text("Forget paired devices"), 0, 0, 0],
        };
        var values = new Dictionary<int, byte[]>
        {
            [17] = [0], [18] = [0x00], [20] = Int(3), [21] = Int(-2), [33] = [0x01, .. Text("Kitchen")], [34] = [1], [35] = [0x01, .. Text("1234567")],
        };

        device.FrameHandler = frame =>
        {
            var p = frame.Payload;
            int id = p.Length >= 4 ? BinaryPrimitives.ReadUInt16BigEndian(p.AsSpan(2)) : -1;
            switch (p[0])
            {
                case 0x00: Send(0x01, 0x00, 0x02, 0x00, 0x00, 0x04, 0x00); break;
                case 0x02: Send([0x03, 0x00, 0x01, .. Text("AABBCC"), 2, 0x00, 0x01]); break;
                case 0x04 when p[1] == 0x03: Send(0x05, 0x03, 0x01); break;
                case 0x04: Send([0x05, p[1], .. Text(p[1] == 0x01 ? "2.0.0" : model)]); break;
                case 0x06: Send(0x07, 0x00, 7, 0x17, 0x20, 0x30, 0xC0, 0xC2, 0xD0, 0xD6); break;
                case 0x08: Send(0x09, p[1], 0x00); break;
                case 0x20: Send(0x21, 0x20, 2, 0x17, 0xA0); break;
                case 0x26: Send(0x27, 0x20, source); break;
                case 0x28: source = p[2]; Send(0x29, 0x20, source); break;
                case 0x30:
                    var zip = Zip(Mc1Tree);
                    Send([0x31, 0x30, (byte)(zip.Length >> 8), (byte)zip.Length, .. zip]);
                    break;
                case 0x32 when statuses.TryGetValue(id, out var status): Send([0x33, p[1], p[2], p[3], .. status]); break;
                case 0x36 when values.TryGetValue(id, out var value): Send([0x37, p[1], p[2], p[3], .. value]); break;
                case 0x38 when id == 36: Send(0x39, p[1], p[2], p[3], 0x00); break;
                case 0x38 when values.ContainsKey(id):
                    values[id] = p[4..];
                    Send([0x39, p[1], p[2], p[3], .. values[id]]);
                    break;
                case 0xC2: Send(0xC3, 0xC2, 80, 0x00, 0x00); break;
                case 0xC8: Send(0xC9, p[1], 0x00); device.CloseChannel(); break;
                case 0xD0: Send(0xD1, p[1], 0, 50); break;
                case 0xD6: Send(0xD7, p[1], p[1] == 0xD6 ? muted : volume); break;
                case 0xD8 when p[1] == 0xD6: muted = p[2]; Send(0xD9, p[1], muted); break;
                case 0xD8: volume = p[2]; Send(0xD9, p[1], volume); break;
            }
        };
        return device;
    }

    private static byte[] Zip(string json)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        using (var entry = zip.CreateEntry("settings_tree.json").Open())
            entry.Write(Encoding.UTF8.GetBytes(json));
        return buffer.ToArray();
    }

    private static byte[] Text(string text) => [(byte)Encoding.UTF8.GetByteCount(text), .. Encoding.UTF8.GetBytes(text)];

    private static byte[] Id(int id) => [(byte)(id >> 8), (byte)id];

    private static byte[] Int(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}
