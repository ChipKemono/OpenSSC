using System.Text;
using OpenSSC.Core.Messages;
using OpenSSC.Core.Sessions;

namespace OpenSSC.Core.Simulation;

/// <summary>
/// Ready-made simulated devices for demo mode (<c>OpenSSC --demo</c>) and tests. Values are
/// plausible, not captured from hardware, except where the ULT FIELD 7 profile mirrors layouts
/// confirmed on a real speaker.
/// </summary>
public static class SimulatedProfiles
{
    private const ControlTable T1 = ControlTable.Table1;
    private const ControlTable T2 = ControlTable.Table2;

    private static SettingAddress A1(byte group, byte sub) => new(T1, group, sub);
    private static SettingAddress A2(byte group, byte sub) => new(T2, group, sub);

    /// <summary>The address demo mode uses for "this PC", so one host in each list is labelled as it.</summary>
    public const string DemoPcAddress = "3C:22:FB:7E:42:10";

    public static IReadOnlyList<SimulatedEndpoint> DemoEndpoints() =>
    [
        new SimulatedEndpoint("WH-1000XM5", OverEarGen2("WH-1000XM5"), connected: true, "AC:80:0A:12:34:56"),
        new SimulatedEndpoint("WF-1000XM5", EarbudsGen2("WF-1000XM5"), connected: true, "AC:80:0A:65:43:21"),
        new SimulatedEndpoint("ULT FIELD 7", SpeakerGen2("ULT FIELD 7"), connected: true, "F8:4E:17:AA:BB:CC"),
        new SimulatedEndpoint("WH-1000XM4", OverEarGen1("WH-1000XM4"), connected: false, "38:18:4C:11:22:33"),
        new SimulatedEndpoint("HT-MT300", SimulatedMusicCentre.TandemSoundbar("HT-MT300"), connected: true, "04:5D:4B:44:55:66"),
        new SimulatedEndpoint("GTK-XB90", SimulatedMusicCentre.TandemAudioSystem("GTK-XB90"), connected: true, "04:5D:4B:22:33:44"),
        new SimulatedEndpoint("SRS-MC1", SimulatedMusicCentre.Mc1Speaker("SRS-MC1"), connected: true, "04:5D:4B:77:88:99"), // not a real model
    ];

    /// <summary>Generation-2 over-ear headphones in the style of a WH-1000XM5.</summary>
    public static SimulatedDevice OverEarGen2(string model)
    {
        var d = Base(ProtocolGeneration.Gen2, model, "2.3.1", series: 0x30);
        d.Capabilities(T1, 0x12, 0x13, 0x20, 0x23, 0x25, 0x50, 0x6B, 0xA1, 0xD1, 0xE1, 0xE2, 0xF1, 0xF2, 0xF3, 0xF4, 0xF9)
         .Capabilities(T2, 0x31, 0x32, 0x40, 0x47);

        d.Status(A1(0x20, 0x00), 80, 0x00)                          // battery 80 %, not charging
         .Status(A1(0x10, 0x02), 0x10)                              // codec LDAC
         .Status(A1(0x10, 0x03), 0x02, 0x01)                        // upscaling active
         .Parameter(A1(0x60, 0x17), 0x01, 0x01, 0x00, 0x00, 0x0A)   // noise cancelling, ambient level 10
         .Capability(A1(0x50, 0x00), 0x06, 0x15)
         .Parameter(A1(0x50, 0x00), 0x10, 0x06, 10, 12, 11, 10, 9, 10)
         .Capability(A1(0xA0, 0x20), 30, 15)
         .Parameter(A1(0xA0, 0x20), 18)
         .Parameter(A1(0x20, 0x05), 0x11, 0x00)                     // auto power-off: never (last timer 5 min)
         .Capability(A1(0xF0, 0x02), 0x00, 5, 15, 30)
         .Parameter(A1(0xF0, 0x02), 0x01, 0x01)                     // conversation detection off
         .Extended(A1(0xF0, 0x02), 0x00, 0x01, 0x01)
         .Status(A1(0xF0, 0x03), 0x00)
         .Parameter(A1(0xF0, 0x03), 0x01, 0x00)                     // one custom key: noise control
         .Parameter(A1(0xF0, 0x01), 0x00)                           // pause when taken off: on
         .Parameter(A1(0xF0, 0x04), 0x30)                           // phone's voice assistant
         .Parameter(A1(0xE0, 0x00), 0x00)                           // prefer sound quality
         .Parameter(A1(0xE0, 0x01), 0x01)                           // upscaling automatic
         .Parameter(A2(0x40, 0x00), 0x00)                           // voice prompts on
         .Parameter(A2(0x40, 0x31), 0x00)                           // power on/off sound on
         .Parameter(A2(0x30, 0x01), 0x01);                          // keep sound on playing device: off
        GeneralSetting(d, 0xD1, "Touch sensor control panel", "Turn off to avoid accidental touches", on: true);
        Hosts(d, withClass: true);
        PowerOff(d);
        return d;
    }

    /// <summary>Generation-2 earbuds with case battery, two touch sensors and noise adaptation.</summary>
    public static SimulatedDevice EarbudsGen2(string model)
    {
        var d = Base(ProtocolGeneration.Gen2, model, "4.0.2", series: 0x30);
        d.Capabilities(T1, 0x12, 0x21, 0x22, 0x24, 0x50, 0x6D, 0xB0, 0xE1, 0xF4, 0xF5, 0xF7, 0xF8, 0xFA, 0xFC, 0xF3)
         .Capabilities(T2, 0x32, 0x40, 0x46);

        d.Status(A1(0x20, 0x01), 70, 0x00, 65, 0x00)                // left 70 %, right 65 %
         .Status(A1(0x20, 0x02), 40, 0x01)                          // case 40 %, charging
         .Status(A1(0x10, 0x02), 0x02)                              // AAC
         .Parameter(A1(0x60, 0x19), 0x01, 0x01, 0x00, 0x00, 0x0C, 0x00, 0x00)
         .Capability(A1(0x50, 0x00), 0x06, 0x15)
         .Parameter(A1(0x50, 0x00), 0xA0, 0x06, 13, 11, 10, 10, 11, 12)
         .Parameter(A1(0x20, 0x04), 0x01, 0x01)                     // auto power-off 30 min
         .Parameter(A1(0xB0, 0x00), 0x01)                           // spatial sound off
         .Parameter(A1(0xF0, 0x0C), 0x00, 0x00)                     // conversation detection on
         .Extended(A1(0xF0, 0x0C), 0x01, 0x00)
         .Status(A1(0xF0, 0x03), 0x00, 0x00)
         .Parameter(A1(0xF0, 0x03), 0x02, 0x00, 0x20)               // left: noise control, right: playback
         .Parameter(A1(0xF0, 0x04), 0x31)
         .Parameter(A1(0xF0, 0x05), 0x01)                           // wake word off
         .Parameter(A1(0xF0, 0x07), 0x02, 0x02)                     // hybrid silicone, medium
         .Capability(A1(0xF0, 0x08), 4, 10)
         .Parameter(A1(0xF0, 0x08), 2, 6)
         .Parameter(A1(0xF0, 0x0A), 0x00)                           // automatic volume on
         .Parameter(A1(0xE0, 0x00), 0x01)
         .Parameter(A2(0x40, 0x00), 0x00)
         .Parameter(A2(0x40, 0x30), 0x01);
        Hosts(d, withClass: true);
        return d;
    }

    /// <summary>A ULT FIELD 7 style speaker (layouts confirmed on the real speaker, firmware 3000).</summary>
    public static SimulatedDevice SpeakerGen2(string model)
    {
        var d = Base(ProtocolGeneration.Gen2, model, "3000", series: 0x11);
        d.Capabilities(T1, 0x10, 0x12, 0x20, 0x23, 0x27, 0x2C, 0x2E, 0x38, 0x54, 0x55, 0x83, 0xE1)
         .Capabilities(T2, 0x31, 0x32, 0x70, 0xFA, 0xFC);

        d.Status(A1(0x20, 0x00), 62, 0x01)                          // 62 %, charging
         .Status(A1(0x10, 0x02), 0x02)
         .Status(A1(0x20, 0x0C), 0x00)
         .Parameter(A1(0x20, 0x0C), 0x01)                           // battery care off
         .Parameter(A1(0x50, 0x30), 0x02)                           // ULT 1
         .Capability(A1(0x50, 0x31), 7, 21)
         .Extended(A1(0x50, 0x31), 7, 0x01, 0x00, 63, 0x01, 0x00, 160, 0x01, 0x01, 0x90, 0x01, 0x03, 0xE8,
                   0x01, 0x0B, 0xB8, 0x01, 0x17, 0x70, 0x01, 0x3E, 0x80)
         .Status(A1(0x50, 0x31), 0x01)                              // custom EQ unavailable until Custom is chosen
         .Parameter(A1(0x50, 0x31), 7, 10, 12, 13, 10, 9, 10, 11)
         .Status(A1(0x80, 0x30), 0x00)
         .Parameter(A1(0x80, 0x30), 0x00)                           // sound field optimisation on
         .Parameter(A1(0xE0, 0x00), 0x00)
         .Capability(A2(0xF0, 0x0E), 16, 0x01, 0x02, 0x03, 0x04, 0x05, 0x07, 0x08, 0x09, 0x0A, 0x0B, 0x0C, 0x0D, 0x0E, 0x0F, 0x10, 0x11)
         .Status(A2(0xF0, 0x0E), 0x00)
         .Parameter(A2(0xF0, 0x0E), 0x02)                           // lights: Rave
         .Parameter(A2(0x30, 0x01), 0x01)
         .Status(A1(0x20, 0x0E), 0x00)
         .Parameter(A1(0x20, 0x0E), 0x01)                           // STAMINA off
         .Capability(A2(0xF0, 0x0C), 3, 0x02, 0x00, 0x01)           // inputs: Bluetooth, analogue, USB
         .Parameter(A2(0xF0, 0x0C), 0x02)                           // input: Bluetooth
         .Capability(A2(0x70, 0x00), 5, 0x01, 0x02, 0x03, 0x04, 0x0B, 7, 21)
         .Status(A2(0x70, 0x00), 0x00, 0x00)
         .Parameter(A2(0x70, 0x00), 0x00, 7, 10, 10, 10, 10, 10, 10, 10); // DJ effects off

        // STAMINA asks the host to confirm first (alert 0x84 to turn on, 0x82 to turn off).
        byte? pendingStamina = null;
        d.On((device, m) =>
        {
            if (m.Table == T1 && m.Id == 0x28 && m.SubFunction == 0x0E && m.HasBytes(3))
            {
                pendingStamina = m[2];
                device.Notify(T1, 0x99, 0x00, m[2] == 0x00 ? (byte)0x84 : (byte)0x82, 0x01);
                return true;
            }
            if (m.Table == T1 && m.Id == 0x98 && m.SubFunction == 0x00 && m.HasBytes(4) && m[2] is 0x82 or 0x84)
            {
                if (m[3] == 0x01 && pendingStamina is { } value)
                {
                    device.Parameter(A1(0x20, 0x0E), value);
                    device.Notify(T1, 0x29, 0x0E, value);
                }
                pendingStamina = null;
                return true;
            }
            return false;
        });

        // Custom EQ is only available while the Custom sound effect is selected.
        d.On((device, m) =>
        {
            if (m.Table != T1 || m.Id != 0x58 || m.SubFunction != 0x30 || !m.HasBytes(3)) return false;
            device.Parameter(A1(0x50, 0x30), m[2]);
            device.Notify(T1, 0x59, 0x30, m[2]);
            byte available = m[2] == 0x04 ? (byte)0x00 : (byte)0x01;
            device.Status(A1(0x50, 0x31), available);
            device.Notify(T1, 0x55, 0x31, available);
            return true;
        });
        Hosts(d, withClass: true);
        PowerOff(d);
        return d;
    }

    /// <summary>Generation-1 headphones in the style of a WH-1000XM4.</summary>
    public static SimulatedDevice OverEarGen1(string model)
    {
        var d = Base(ProtocolGeneration.Gen1, model, "2.9.0", series: null);
        byte? pendingMultipoint = null;
        d.Capabilities(T1, 0x11, 0x12, 0x13, 0x14, 0x21, 0x22, 0x30, 0x38, 0x39, 0x51, 0x62, 0x81, 0xC1, 0xD1, 0xD2, 0xE1, 0xE2, 0xF3, 0xF4, 0xF5, 0xF6);

        d.Reply(T1, 0x10, 0x00, 0x11, 0x00, 70, 0x00)
         .Reply(T1, 0x18, 0x00, 0x19, 0x00, 0x02)
         .Parameter(A1(0x60, 0x02), 0x11, 0x02, 0x02, 0x01, 0x00, 0x00)
         .Parameter(A1(0x50, 0x01), 0x10, 0x06, 10, 10, 10, 10, 10, 10)
         .Parameter(A1(0xE0, 0x02), 0x00, 0x01)
         .Parameter(A1(0xE0, 0x01), 0x00, 0x00)
         .Parameter(A1(0xF0, 0x03), 0x00, 0x01)
         .Parameter(A1(0xF0, 0x04), 0x01, 0x11, 0x00)
         .Parameter(A1(0xF0, 0x05), 0x00, 0x00)
         .Extended(A1(0xF0, 0x05), 0x00, 0x00, 0x01, 0x01)
         .Parameter(A1(0xF0, 0x06), 0x01, 0x00)
         .Reply(T2, 0x46, 0x01, 0x47, 0x01, 0x01, 0x01)
         .Reply(T1, 0x14, 0x00, 0x15, 0x00, 0x02, 0x01)            // upscaling indicator: DSEE Extreme, active
         .Status(A1(0x80, 0x01), 0x00, 0x00)                        // NC optimiser idle
         .Parameter(A1(0x80, 0x01), 0x01, 0x00, 0x01, 0x00);
        // Generation-1 general settings name themselves with identifiers (as a WH-1000XM4 does).
        Gen1GeneralSetting(d, 0xD1, "TOUCH_PANEL_SETTING", "", on: true);
        Gen1GeneralSetting(d, 0xD2, "MULTIPOINT_SETTING", "MULTIPOINT_SETTING_SUMMARY", on: false);
        Hosts(d, withClass: false);
        d.On((device, m) =>
        {
            if (m.Table == T2 && m.Id == 0x48 && m.HasBytes(4))
            {
                device.Reply(T2, 0x46, 0x01, 0x47, 0x01, 0x01, m[3]);
                device.Notify(T2, 0x49, 0x01, 0x01, m[3]);
                return true;
            }
            if (m.Table == T1 && m.Id == 0x22) { device.CloseChannel(); return true; }
            // Speak-to-Chat: the on/off notification is followed by one for the separate preview switch.
            if (m.Table == T1 && m.Id == 0xF8 && m.SubFunction == 0x05 && m.HasBytes(4) && m[2] == 0x01)
            {
                device.Parameter(A1(0xF0, 0x05), 0x00, m[3]);
                device.Notify(T1, 0xF9, 0x05, 0x01, m[3]);
                device.Notify(T1, 0xF9, 0x05, 0x02, 0x00);
                return true;
            }
            // NC optimiser: start is 84 01 00 01; progress runs through the measuring steps.
            if (m.Table == T1 && m.Id == 0x84 && m.SubFunction == 0x01 && m.HasBytes(4))
            {
                if (m[3] == 0x01)
                {
                    foreach (byte step in new byte[] { 0x01, 0x02, 0x10, 0x11 }) device.Notify(T1, 0x85, 0x01, 0x00, step);
                    device.Parameter(A1(0x80, 0x01), 0x01, 0x01, 0x01, 0x09);
                    device.Notify(T1, 0x89, 0x01, 0x01, 0x01, 0x01, 0x09);
                }
                device.Notify(T1, 0x85, 0x01, 0x00, 0x00);
                return true;
            }
            // Multipoint asks for confirmation (generation-1 alerts 0x06 / 0x07) before it changes.
            if (m.Table == T1 && m.Id == 0xD8 && m.SubFunction == 0xD2 && m.HasBytes(4))
            {
                pendingMultipoint = m[3];
                device.Notify(T1, 0x99, 0x01, m[3] == 0x01 ? (byte)0x06 : (byte)0x07, 0x01);
                return true;
            }
            if (m.Table == T1 && m.Id == 0x98 && m.HasBytes(4) && m[2] is 0x06 or 0x07)
            {
                if (m[3] == 0x01 && pendingMultipoint is { } value)
                {
                    device.Parameter(A1(0xD0, 0xD2), 0x01, value);
                    device.Notify(T1, 0xD9, 0xD2, 0x01, value);
                }
                pendingMultipoint = null;
                return true;
            }
            return false;
        });
        return d;
    }

    /// <summary>
    /// A generation-1 general setting: capability <c>[format, title, summary, kind]</c> with format 0x02
    /// (identifiers) and kind 0x01 (on/off); parameter <c>[0x01, value]</c> with 0x01 = on.
    /// </summary>
    private static void Gen1GeneralSetting(SimulatedDevice d, byte sub, string title, string summary, bool on)
    {
        var t = Encoding.ASCII.GetBytes(title);
        var s = Encoding.ASCII.GetBytes(summary);
        d.Capability(A1(0xD0, sub), [0x02, (byte)t.Length, .. t, (byte)s.Length, .. s, 0x01]);
        d.Parameter(A1(0xD0, sub), 0x01, on ? (byte)0x01 : (byte)0x00);
    }

    private static SimulatedDevice Base(ProtocolGeneration generation, string model, string firmware, byte? series)
    {
        var d = new SimulatedDevice(generation).ProtocolInfo().DeviceText(0x01, model).DeviceText(0x02, firmware);
        if (series is { } s) d.Reply(T1, 0x04, 0x03, 0x05, 0x03, s, 0x01);
        EqualizerPresetHandler(d);
        return d;
    }

    private static void GeneralSetting(SimulatedDevice d, byte sub, string title, string? summary, bool on)
    {
        var t = Encoding.UTF8.GetBytes(title);
        var s = Encoding.UTF8.GetBytes(summary ?? "");
        d.Capability(A1(0xD0, sub), [0x00, 0x00, (byte)t.Length, .. t, (byte)s.Length, .. s]);
        d.Parameter(A1(0xD0, sub), 0x00, on ? (byte)0x00 : (byte)0x01);
    }

    /// <summary>Selecting a preset with no bands keeps the stored band values, as a device would report its own curve.</summary>
    private static void EqualizerPresetHandler(SimulatedDevice d) => d.On((device, m) =>
    {
        if (m.Table != T1 || m.Id != 0x58 || m.SubFunction is not (0x00 or 0x01) || !m.HasBytes(4)) return false;
        var stored = device.StoredReply(T1, 0x56, m.SubFunction.Value);
        if (stored is null) return false;
        byte[] updated = m[3] == 0 ? [stored[0], stored[1], m[2], .. stored.Skip(3)] : [stored[0], .. m.Payload.Skip(1)];
        device.Reply(T1, 0x56, m.SubFunction.Value, updated);
        device.Notify(T1, [0x59, .. updated.Skip(1)]);
        return true;
    });

    private static void PowerOff(SimulatedDevice d) => d.On((device, m) =>
    {
        if (m.Table != T1 || m.Id != 0x24 || m.SubFunction != 0x03) return false;
        device.CloseChannel();
        return true;
    });

    private static readonly (string Address, string Name, uint Cod)[] DemoHosts =
    [
        ("A4:C3:F0:85:1D:01", "Pixel 9", 0x5A020C),
        (DemoPcAddress, "OPENSSC-PC", 0x2A010C),
        ("F0:99:B6:12:7A:3E", "iPad", 0x7A010C),
    ];

    /// <summary>Pairing list with slots and connect/disconnect/unpair/play-here handling.</summary>
    private static void Hosts(SimulatedDevice d, bool withClass)
    {
        byte sub = withClass ? (byte)0x02 : (byte)0x00;
        var slots = new Dictionary<string, int> { [DemoHosts[0].Address] = 1, [DemoHosts[1].Address] = 2, [DemoHosts[2].Address] = 0 };
        var hosts = DemoHosts.ToList();
        int playing = 1;

        void Store()
        {
            var bytes = new List<byte> { (byte)hosts.Count };
            foreach (var (address, name, cod) in hosts)
            {
                bytes.AddRange(Encoding.ASCII.GetBytes(address));
                bytes.Add((byte)slots[address]);
                if (withClass) bytes.AddRange([(byte)(cod >> 16), (byte)(cod >> 8), (byte)cod]);
                var n = Encoding.UTF8.GetBytes(name);
                bytes.Add((byte)n.Length);
                bytes.AddRange(n);
            }
            bytes.Add((byte)playing);
            d.Parameter(A2(0x30, sub), bytes.ToArray());
        }

        Store();
        d.Capability(A2(0x30, sub), 8, 2, 0x00);
        d.On((device, m) =>
        {
            if (m.Table != T2 || m.Id != 0x3C || !m.HasBytes(20)) return false;
            if (m.SubFunction == 0x01)
            {
                string target = Encoding.ASCII.GetString(m.Payload, 2, 17);
                playing = slots.GetValueOrDefault(target, playing);
                Store();
                device.Notify(T2, [0x3D, 0x01, 0x00, .. m.Payload.Skip(2).Take(17)]);
                device.Notify(T2, device.StoredReply(T2, 0x36, sub)!.Select((b, i) => i == 0 ? (byte)0x39 : b).ToArray());
                return true;
            }
            string address = Encoding.ASCII.GetString(m.Payload, 3, 17);
            byte action = m[2];
            switch (action)
            {
                case 0x00: slots[address] = 0; break;
                case 0x01: slots[address] = slots.Values.DefaultIfEmpty(0).Max() + 1; break;
                case 0x02: hosts.RemoveAll(h => h.Address == address); slots.Remove(address); break;
            }
            if (!slots.ContainsKey(DemoHosts[0].Address) || slots.GetValueOrDefault(DemoHosts[0].Address) == 0) playing = 0;
            Store();
            device.Notify(T2, [0x3D, m[1], action, (byte)(action << 4), .. m.Payload.Skip(3).Take(17)]);
            device.Notify(T2, device.StoredReply(T2, 0x36, sub)!.Select((b, i) => i == 0 ? (byte)0x39 : b).ToArray());
            return true;
        });
    }
}
