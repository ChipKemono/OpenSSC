# OpenSSC architecture

This guide explains how OpenSSC is put together and how to add a control. Code comments refer to sections of the clean-room protocol specification as "spec §x.y".

## Three projects, three layers

```
OpenSSC (app)            Avalonia views, view-models, app services
   │
   ├── OpenSSC.Bluetooth  Windows Bluetooth: transports, paired devices, Fast Pair
   │       │
   └───────┴── OpenSSC.Core   The protocol and everything that doesn't need Windows
```

**OpenSSC.Core** (`net10.0`, no platform APIs, fully unit-tested)

| Folder | What's in it |
| --- | --- |
| `Framing/` | Frame encoding, escaping, checksums and the streaming decoder (spec §4.1, §4.2) |
| `Link/FrameLink.cs` | The acknowledgement and sequence-bit layer over any byte stream (spec §4.1, §6.3) |
| `Messages/` | `ProtocolMessage`, operation offsets (spec §4.3), function-group IDs, and `SettingAddress`, which builds and recognises every message for one setting |
| `Capabilities/` | Parsing capability lists and naming every capability ID (spec §5.1) |
| `Values/` | Codes and their labels: codecs, presets, key functions, languages and so on (spec §5.2 to §5.11) |
| `Codecs/` | Encoders and decoders for structured messages: battery, noise control, equaliser, host list, general settings |
| `Sessions/DeviceSession.cs` | One protocol session: the handshake from "bearer open" to "operational" (spec §6.1) |
| `MusicCentre/` | The two protocols of older devices, Tandem and MC1, behind one `MusicCentreSession` (see below) |
| `Devices/DeviceConnection.cs` | Keeps a session open while the Bluetooth link is up, with retries and back-off |
| `Catalog/ModelCatalog.cs` | Supported models (spec §2.2) and name matching |
| `Simulation/` | A scripted device that speaks the protocol, used by tests and demo mode |

**OpenSSC.Bluetooth** (`net10.0-windows`)

| Folder | What's in it |
| --- | --- |
| `Transports/` | `RfcommTransport` (Bluetooth Classic), `GattTransport` (Bluetooth LE, spec §6.2) and `MusicCentreListener` (channels opened by the device) |
| `Discovery/` | `PairedDeviceWatcher` (paired Sony devices only, Classic and LE merged), `PairedSonyDevice`, `BluetoothAdapterMonitor` |
| `FastPair/` | Fast Pair advert scanning, finding the advertised device, and Windows pairing |

**OpenSSC** (the app)

| Folder | What's in it |
| --- | --- |
| `Services/` | Settings, logging, the device registry, Fast Pair coordination, dialogs |
| `ViewModels/` | Main window, device pages, battery, settings, the Fast Pair pop-up |
| `ViewModels/Features/` | One view-model per card, grouped by tab, plus `FeatureCatalog` and the generic settings |
| `Views/` and `Views/Features/` | One view per page and per card |
| `Flyouts/` | The taskbar flyout and the Fast Pair pop-up windows |

## From a paired device to a card

1. `PairedDeviceWatcher` reports a Sony device paired with this PC's adapter.
2. `DeviceRegistry` creates a `DeviceViewModel` for it; the device appears in the sidebar.
3. When the device's Bluetooth link is up, `DeviceConnection` opens the control channel (`IDeviceEndpoint.OpenControlTransportAsync`) and runs `DeviceSession.InitializeAsync`: protocol information, capability lists, model and firmware.
4. `DeviceViewModel` asks `FeatureCatalog` which cards this device gets, based on its capabilities, and sends each card's initial queries.
5. Every message from the device is routed to the header (battery, codec) and then to every card. A card shows itself (`IsAvailable`) once it has a value.
6. When you change a control, the card sends a set message. The device answers with a notification, and the card updates from that, so the screen always shows what the device reports.

## Music Centre devices

Older devices don't have capability lists. They describe their settings: names, types, choices and ranges ([MUSIC-CENTRE-PROTOCOL.md](MUSIC-CENTRE-PROTOCOL.md)). So there is no table of features for them, and nothing to add when a new model turns up.

1. The Bluetooth service that was found sets `OpenedTransport.Protocol`, and `DeviceConnection` creates a `TandemSession` or an `Mc1Session` instead of a `DeviceSession`. All three are `IDeviceSession`.
2. The session turns the description into `DeviceControl` records (kind, title, group, choices, range) and reports a `ControlState` for each one. Nothing above this level knows which protocol is in use.
3. `DeviceViewModel` makes one `DeviceControlGroupViewModel` card per group, with a row for each control. `DeviceControlEditorView` has the editor for each kind.
4. `WriteAsync` changes a setting and reads it back, so the card ends up showing what the device kept.

To support a new kind of setting, add a `ControlKind`, map to it in `TandemSettingTree.Describe` or `Mc1Session.Describe`, and give it an editor.

## Threading

Everything in the app runs on the UI thread. Transports and the frame link raise events on background threads; `DeviceConnection` posts them to the `SynchronizationContext` it was created on, so view-models never need locks. Sliders write through a `Debouncer` so dragging sends one message when you stop.

## Two rules every card follows

**Show only what the device reports.** A card stays hidden until the device has answered its query. If OpenSSC guesses a layout wrong, the card simply doesn't appear, instead of showing a control that does nothing.

**Write back what the device sent.** To change a setting, take the last reply or notification for it, turn it into a set (`SettingAddress.ToSet`) and edit only the bytes you mean to change. Fields whose meaning is undocumented go back to the device untouched.

## Adding a control

**A simple on/off or list setting** needs no code. Add a `SettingDefinition` to `ViewModels/Features/Generic/SettingDefinitions.cs`:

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
6. Add the setting to a profile in `SimulatedProfiles` and a test in `tests/OpenSSC.App.Tests/FeatureTests.cs`.

## Testing without hardware

`SimulatedDevice` answers queries from a reply table and turns any set into a stored value plus a notification, like a real device. `SimulatedProfiles` has the demo devices: generation-2 over-ear headphones, earbuds and a ULT speaker, generation-1 headphones, and three Music Centre devices from `SimulatedMusicCentre` (two Tandem versions and MC1). Those write their messages byte by byte instead of using the session's code, so the tests compare two readings of the protocol.

- `tests/OpenSSC.Core.Tests` covers framing, codecs, capability parsing, the session handshake, retransmission and reconnection.
- `tests/OpenSSC.App.Tests` drives the real view-models against the simulator, and renders every page of the demo devices headlessly. That test fails on any XAML binding error and writes PNG snapshots to `tests/OpenSSC.App.Tests/snapshots/`.
- `OpenSSC --demo` runs the full app with the simulated devices.
