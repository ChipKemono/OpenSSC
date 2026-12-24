# OpenSSC architecture

This guide explains how OpenSSC is put together and how to add a control. Code comments refer to sections of the clean-room protocol specification as "spec §x.y".

## Three projects, three layers

```
OpenSSC (app)            Avalonia views, view-models, app services
   │
   ├── OpenSSC.Bluetooth  Bluetooth on Windows and Linux: transports, paired devices
   │       │
   └───────┴── OpenSSC.Core   The protocol and everything that doesn't need the system
```

**OpenSSC.Core** (`net10.0`, no platform APIs, fully unit-tested)

| Folder | What's in it |
| --- | --- |
| `Framing/` | Frame encoding, escaping, checksums and the streaming decoder (spec §4.1, §4.2) |
| `Link/FrameLink.cs` | The acknowledgement and sequence-bit layer over any byte stream (spec §4.1, §6.3) |
| `Messages/` | `ProtocolMessage`, operation offsets (spec §4.3), function-group IDs, and `SettingAddress`, which builds and recognises every message for one setting |
| `Capabilities/` | Parsing capability lists and naming every capability ID (spec §5.1) |
| `Values/` | Codes and their labels: codecs, presets, key functions, languages and so on (spec §5.2 to §5.11) |
| `Codecs/` | Encoders and decoders for structured messages: battery, noise control, equaliser, host list, general settings, codec and upscaling status, and the questions a device asks |
| `Sessions/DeviceSession.cs` | One protocol session: the handshake from "bearer open" to "operational" (spec §6.1) |
| `MusicCentre/` | The two protocols of older devices, Tandem and MC1, behind one `MusicCentreSession` (see below) |
| `Devices/DeviceConnection.cs` | Keeps a session open while the Bluetooth link is up, with retries and back-off |
| `Catalog/ModelCatalog.cs` | Supported models (spec §2.2) and name matching |
| `Simulation/` | A scripted device that speaks the protocol, used by tests and demo mode |

**OpenSSC.Bluetooth** (`net10.0-windows` through WinRT, `net10.0` on Linux through BlueZ)

| Folder | What's in it |
| --- | --- |
| `Transports/` | `RfcommTransport` (Bluetooth Classic), `GattTransport` (Bluetooth LE, spec §6.2) and `MusicCentreListener` (channels opened by the device) |
| `Discovery/` | `PairedDeviceWatcher` (paired Sony devices only, Classic and LE merged), `PairedSonyDevice`, `BluetoothAdapterMonitor` |
| `BlueZ/` | Linux only: the D-Bus connection to BlueZ, a mirror of its objects, and the profiles that open RFCOMM channels |

**OpenSSC** (the app)

| Folder | What's in it |
| --- | --- |
| `Services/` | Settings, logging, the device registry, dialogs |
| `ViewModels/` | Main window, device pages, battery, settings |
| `ViewModels/Features/` | One view-model per card, grouped by tab, plus `FeatureCatalog` and the generic settings |
| `Views/` and `Views/Features/` | One view per page and per card |
| `Flyouts/` | The flyout window (Windows only) |

## Windows and Linux

A type that differs per system is split over files: `X.cs` has the shared part, `X.Windows.cs` and `X.Linux.cs` the rest. `Directory.Build.targets` leaves the other system's files out, so the rest of the code needs no conditions. The `AppPlatform` property chooses the system; by default it is the one you build on. Before you push, build for the other one as well, for example `dotnet build -p:AppPlatform=windows -warnaserror` on Linux.

- **Texts** that name something of the system are in `PlatformText`.
- **Icons** come from Segoe Fluent Icons on Windows and from FluentAvalonia's font elsewhere, which lacks some. `Glyphs.Pick` names a stand-in. Check a new icon on both.
- **Notices** about devices go through `NoticeDisplay`: a flyout window on Windows, a desktop notification on Linux, where Wayland lets a program neither place a window nor keep it on top.
- **RFCOMM on Linux** goes through BlueZ profiles: OpenSSC registers the service, calls `ConnectProfile`, and BlueZ hands over a socket. BlueZ keeps a copy, so `RfcommTransport` shuts the socket down instead of only closing it.
- **Windows without Mica** need a solid background: anything transparent shows the desktop.
- `tests/OpenSSC.App.Tests/BlueZ` runs the Linux code against `FakeBlueZ` on a private `dbus-daemon`. To run the app itself against another bus, set `DBUS_SYSTEM_BUS_ADDRESS`.

## From a paired device to a card

1. `PairedDeviceWatcher` reports a Sony device paired with this PC's adapter.
2. `DeviceRegistry` creates a `DeviceViewModel` for it; the device appears in the sidebar.
3. When the device's Bluetooth link is up, `DeviceConnection` opens the control channel (`IDeviceEndpoint.OpenControlTransportAsync`) and runs `DeviceSession.InitializeAsync`: protocol information, capability lists, model and firmware.
4. `DeviceViewModel` asks `FeatureCatalog` which cards this device gets, based on its capabilities, and sends each card's initial queries.
5. Every message from the device is routed to the header (battery, codec) and then to every card. A card shows itself (`IsAvailable`) once it has a value.
6. When you change a control, the card sends a set message. The device answers with a notification, and the card updates from that, so the screen always shows what the device reports. If the device doesn't confirm the change, the card says so and asks for the current value (`FeatureViewModel.SendAsync`).

### When the connection fails

- `FrameLink` sends a message again until the device acknowledges it. Two messages in a row without an answer, or a write that hangs, close the channel.
- `DeviceConnection` then connects again after 3 seconds, and waits longer each time. The delay starts afresh only when a session has lasted a minute, when the user presses **Try again**, or when Bluetooth reconnects. So OpenSSC gives way to an app on the phone that wants the channel.
- What the user reads comes from `SessionException` and `ControlChannelException`. The text of any other exception goes to the log only.
- `FeatureContext.SessionEnded` is cancelled when the session ends. Pass it to every dialog a card opens, so that no question stays open for a device that has gone.

## Music Centre devices

Older devices don't have capability lists. They describe their settings: names, types, choices and ranges ([MUSIC-CENTRE-PROTOCOL.md](MUSIC-CENTRE-PROTOCOL.md)). So there is no table of features for them, and nothing to add when a new model turns up.

1. The Bluetooth service that was found sets `OpenedTransport.Protocol`, and `DeviceConnection` creates a `TandemSession` or an `Mc1Session` instead of a `DeviceSession`. All three are `IDeviceSession`.
2. The session turns the description into `DeviceControl` records (kind, title, group, choices, range) and reports a `ControlState` for each one. Nothing above this level knows which protocol is in use.
3. `DeviceViewModel` makes one `DeviceControlGroupViewModel` card per group, with a row for each control. `DeviceControlEditorView` has the editor for each kind.
4. `WriteAsync` changes a setting and reads it back, so the card ends up showing what the device kept.

To support a new kind of setting, add a `ControlKind`, map to it in `TandemSettingTree.Describe` or `Mc1Session.Describe`, and give it an editor.

## Threading

Everything in the app runs on the UI thread. Transports and the frame link raise events on background threads; `DeviceConnection` posts them to the `SynchronizationContext` it was created on, so view-models never need locks. `TandemSession` and `Mc1Session` keep state that the read loop and the UI both use, so they guard it with a lock and hand out copies. Sliders write through a `Debouncer` so dragging sends one message when you stop, and a report from the device doesn't move a slider that still has something to send.

Every wait and time limit uses `SessionOptions.Time` (a `TimeProvider`), never `Task.Delay` on its own, so tests can move the clock.

## Two rules every card follows

**Show only what the device reports.** A card stays hidden until the device has answered its query. If OpenSSC guesses a layout wrong, the card simply doesn't appear, instead of showing a control that does nothing.

**Write back what the device sent.** To change a setting, take the last reply or notification for it, turn it into a set (`SettingAddress.ToSet`) and edit only the bytes you mean to change. Fields whose meaning is undocumented go back to the device untouched.

## Adding a control

**A simple on/off or list setting** needs no new class. Add a `SettingDefinition` to `ViewModels/Features/Generic/SettingDefinitions.cs`, and a row with its literal bytes to `SettingDefinitionTests`, which fails without one:

```csharp
new()
{
    Title = "Wake word", Description = "Start the voice assistant by speaking its wake word",
    Glyph = Glyphs.Microphone, Section = FeatureSection.Controls, Generation = G2,
    Address = T1(Gen2Table1.System, 0x05),   // table, function group, sub-function
    Capabilities = [0xF5],                    // capability IDs that enable it
},
```

Set `Options` for a list, `ValueOffset` if the value isn't at offset 2, `Coding` for generation-1 on/off, and `Experimental = false` once the layout is confirmed on hardware. `SpeakerTitle` renames a feature on speakers (STAMINA mode), `TitleFor` and `TitleFromMessage` name it from the model or the device (DSEE versions), and `OptionsFromCapability` / `ModelOptions` limit a list to what the device has (speaker inputs).

**Questions the device asks.** Some settings make the device ask for confirmation first (alert notification 0x99). `DeviceViewModel` answers them; `AlertValues` in OpenSSC.Core turns known message codes into a title and explanation. If the user says no, the card that made the change reads its setting again.

**A richer control** gets its own view-model and view:

1. Add `ViewModels/Features/<Tab>/<Name>ViewModel.cs`, deriving from `FeatureViewModel`. Implement `InitialQueries()` and `OnMessage()`, set `IsAvailable = true` when the device answers, and guard writes with `IsApplyingDeviceState`.
2. If the message has structure, put the parsing in a codec in `OpenSSC.Core/Codecs` and unit-test it.
3. Add `Views/Features/<Name>View.axaml` with an `FASettingsExpander` as its content, and a code-behind deriving from `FeatureView`.
4. Map the view-model to the view in `Views/DevicePageView.axaml`.
5. Register it in `FeatureCatalog.Create`, and list its capability IDs in `FeatureCatalog.IsHandled`.
6. Add a test with the literal bytes in `tests/OpenSSC.App.Tests/SoundConnect`, and the setting to a profile in `SimulatedProfiles`.

The [protocol list](audit/PROTOCOLS.md) shows every message and the tests that cover it.

## Testing without hardware

No test uses Bluetooth. There are two kinds of fake device.

`SimulatedDevice` answers queries from a reply table and turns any set into a stored value plus a notification, like a real device. `SimulatedProfiles` has the demo devices: generation-2 over-ear headphones, earbuds and a ULT speaker, generation-1 headphones, and three Music Centre devices from `SimulatedMusicCentre` (two Tandem versions and MC1). Those write their messages byte by byte instead of using the session's code, so the tests compare two readings of the protocol.

`ScriptedTransport` in `tests/Shared` does exactly what one test tells it: answer, stay silent, split or damage a message, hang, close. With `ManualClock`, which moves only when the test says so, time limits and retries are tested in no time at all. `CardBench` does the same for a single card, and compares every message it sends with literal bytes.

- `tests/OpenSSC.Core.Tests` covers framing, codecs, capability parsing, the session handshake, retransmission and reconnection.
- `tests/OpenSSC.App.Tests` drives the real view-models against the simulator, and renders every page of the demo devices headlessly. That test fails on any XAML binding error and writes PNG snapshots to `tests/OpenSSC.App.Tests/snapshots/`.
- `OpenSSC --demo` runs the full app with the simulated devices.
- `tools/Test-Coverage.ps1` prints the coverage of both projects together, and `tools/Measure-App.ps1` measures start-up, memory and idle CPU in demo mode.
- `.github/workflows/build.yml` builds with warnings as errors and runs the tests. `release.yml` makes a release ([RELEASING.md](RELEASING.md)). The analyser rules that are off, and why, are in `.editorconfig`.

## Looking at a device's messages

The log has every message exchanged with your devices: `%LocalAppData%\OpenSSC\logs\openssc.log`, or `~/.local/share/OpenSSC/logs/openssc.log` on Linux. **System › About this device** in the app lists the features a device reported, and which of them OpenSSC supports.

`tools/Probe` sends raw messages on a device's settings channel and prints every reply. Close OpenSSC first, because a device accepts one settings client at a time.

```
dotnet run --project tools/Probe -- "WH-1000XM5" 0C:0000 0C:0600 0E:0600 wait5
```

Arguments are `<frame type>:<hex payload>` (0C for table 1, 0E for table 2, 00 or 02 for Music Center devices); `waitN` listens for N seconds.

To see which services a device offers, and so which protocol it speaks:

```
dotnet run --project tools/Probe -- "HT-MT300" services
```

If the list has no service that OpenSSC knows, check whether the device opens the channel itself:

```
dotnet run --project tools/Probe -- "HT-MT300" listen wait10
```

## Language

OpenSSC is in English only. Its text is in the code, not in resource files.
