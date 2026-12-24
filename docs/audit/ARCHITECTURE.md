# Architecture as audited

What the code did when the audit started (commit `7c351e8`), read from the source. Where the refactor changed something, [REPORT.md](REPORT.md) says so. The guide for contributors is [../ARCHITECTURE.md](../ARCHITECTURE.md).

## Projects

| Project | Target | Depends on | Holds |
| --- | --- | --- | --- |
| `src/OpenSSC.Core` | `net10.0` | nothing | Framing, link layer, sessions, codecs, model catalogue, connection state machine, simulator, logging |
| `src/OpenSSC.Bluetooth` | `net10.0-windows10.0.22621.0` | Core | RFCOMM, GATT and listener transports, paired-device watcher, adapter monitor, Fast Pair |
| `src/OpenSSC` | same | Core, Bluetooth, Avalonia 12.1.6, FluentAvaloniaUI 3.1.0, CommunityToolkit.Mvvm 8.4.2 | The app |
| `tools/Probe` | same | Core, Bluetooth | Console tool that sends raw messages to a device |
| `tests/OpenSSC.Core.Tests` | `net10.0` | Core, xunit.v3 | Protocol tests against the simulator |
| `tests/OpenSSC.App.Tests` | as the app | App, Avalonia.Headless, xunit.v3 | View-model tests and a headless render of every page |

**Target OS: Windows 10 2004 (build 19041) and later.** The app and the Bluetooth project use Windows Runtime APIs and can't run elsewhere. Core has no platform dependency.

## Layers

```
View (XAML)  ->  ViewModel  ->  IDeviceChannel / MusicCentreSession  ->  FrameLink  ->  IByteTransport  ->  Windows
                     ^                        |
                     +---- DeviceConnection <-+   (state machine; marshals to the UI thread)
```

| Seam | Type | Real | Test |
| --- | --- | --- | --- |
| A paired device | `IDeviceEndpoint` | `PairedSonyDevice` | `SimulatedEndpoint` |
| Byte stream | `IByteTransport` | `RfcommTransport`, `GattTransport` | `SimulatedDevice.SimulatedTransport` |
| Session | `IDeviceSession`, `IDeviceChannel` | `DeviceSession`, `TandemSession`, `Mc1Session` | the same classes on the simulator |
| Dialogs | `IDialogService` | `DialogService` | `FakeDialogs` |
| UI thread | `SynchronizationContext` | Avalonia's dispatcher | `SingleThreadContext` |
| Clock | none | `Task.Delay`, `DateTime.Now`, `Timer` used directly | none (tests waited in real time) |
| File system, registry | none | `File`, `Registry` used directly | none |
| Pairing | none | static `BluetoothPairing` | none |

`App.axaml.cs` is the composition root. There is no dependency-injection container; objects are created there, in `DeviceRegistry` and in `FeatureCatalog`.

## Threads

| Runs on | What |
| --- | --- |
| UI thread | All view-models, `DeviceConnection`, `DeviceRegistry`, `AppSettings` |
| Thread pool | `FrameLink`'s read loop, one per open channel. `FrameReceived` and everything it calls runs here: acknowledgements, reply matching, all of `TandemSession`/`Mc1Session.OnMessage` |
| Windows callback threads | Watchers, adverts, connection-status changes, incoming sockets |
| `OpenSSC single instance` thread | Waits for a second launch and posts to the UI thread |

Crossing to the UI thread: `DeviceConnection.Post` (Sound Connect messages, channel closed, Bluetooth link changes), `DeviceViewModel` (Music Centre events) and `DeviceRegistry` (device list, radio state), all through the `SynchronizationContext` captured in the constructor.

Locks: `FrameLink._sendGate` allows one unacknowledged frame at a time; `_writeGate` keeps data frames and acknowledgements from mixing on the stream. `MusicCentreSession._gate` guards controls and their states, but not the fields of its subclasses (see FINDINGS).

## From a click to the device

Example: ambient level slider on Sound Connect headphones.

1. The binding sets `NoiseControlViewModel.AmbientLevel`. The generated `OnAmbientLevelChanged` checks `IsApplyingDeviceState`, so values that came from the device aren't echoed, then triggers a `Debouncer` (200 to 300 ms).
2. `NoiseControlCodec.Encode` clones the last payload the device sent and edits only the bytes that change.
3. `FeatureViewModel.Send` calls `IDeviceChannel.SendAsync(table, payload)` without waiting for it.
4. `FrameLink.SendAsync` waits its turn, wraps the payload in a frame, writes it and waits up to 1.2 s for the acknowledgement. It sends the frame at most 3 times (10 for Music Centre).
5. The device applies the change and sends a notification.

Music Centre devices: `DeviceControlViewModel` calls `MusicCentreSession.WriteAsync(control, value)`, which builds the message, sends it and reads the setting back.

## From the device to the screen

1. `FrameLink.ReadLoopAsync` reads bytes, `FrameDecoder` returns whole frames, duplicates are dropped and an acknowledgement is written.
2. `DeviceSession.OnFrame` completes any `RequestAsync` that was waiting for this message, then raises `MessageReceived`.
3. `DeviceConnection` posts it to the UI thread, if the session is still the current one.
4. `DeviceViewModel` offers it to the header (battery, codec), answers questions the device asks (alerts), then to every `FeatureViewModel.Handle`.
5. The card sets its properties with `IsApplyingDeviceState` on, sets `IsAvailable` and the bindings update.

## Connection states

`DeviceConnection`: `Disconnected -> Connecting -> Connected`, and `Failed` while the Bluetooth link is up but the channel is not.

| From | Event | To |
| --- | --- | --- |
| Disconnected, Failed | Bluetooth link comes up | Connecting |
| Connecting | 4 attempts, 0.8/2/2/2 s apart, each limited to 20 s, all fail | Failed, retry after 3, 10, 30, then every 60 s |
| Connecting | session handshake fails | Failed, same retries |
| Connecting | handshake done | Connected (retry counter reset) |
| Connected | device closes the channel, link still up | Failed, same retries |
| any | Bluetooth link goes down | Disconnected |

`DeviceSession`: `NoLink -> BearerOpen -> Synchronised -> ProtocolIdentified -> CapabilitiesKnown -> Operational`.

## Files the app writes

| File | Content |
| --- | --- |
| `%AppData%\OpenSSC\settings.json` | Preferences and learned Fast Pair model names |
| `%LocalAppData%\OpenSSC\logs\openssc.log`, `.log.1` | Log, 2 MB each, with all protocol traffic by default |
| `HKCU\...\CurrentVersion\Run\OpenSSC` | Only when "Start with Windows" is on |
