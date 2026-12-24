# OpenSSC: Open Source Sound Connect

A Windows and Linux app for Sony headphones, earbuds and speakers. OpenSSC talks to your devices over their own settings channel, the same one Sony's Sound Connect app uses on phones, so you can change noise cancelling, the equaliser, buttons, lights and everything else from your PC.

Built with C#, .NET 10, Avalonia 12 and FluentAvalonia (Windows 11 look), using MVVM.

> OpenSSC is an independent interoperability project. It is not made by, endorsed by or affiliated with Sony.

## What it does

- **Your devices, not a catalogue.** The left-hand list shows only the Sony devices paired with this PC's Bluetooth adapter. Pair one in the Bluetooth settings and it appears; unpair it and it goes.
- **Every control the device reports.** When a device connects it lists the features it has. OpenSSC builds the page from that list, so each model gets the controls it actually supports, grouped in tabs: Sound, Noise control, Controls, Lights & party, Connections, Battery & power, and System.
- **Older devices too.** Soundbars, speakers and audio systems that used Sony's Music Center (SongPal) app describe their own settings, and OpenSSC shows them. See [Music Center devices](#music-center-devices).
- **Google Fast Pair.** Put any supported Sony device in pairing mode near the PC and OpenSSC offers to connect it, as an Android phone would.
- **Flyouts.** Small pop-ups at the bottom of the screen when a device connects or disconnects, when the battery runs low or starts charging, and when you change a mode with the device's own buttons. They never take focus.
- **Runs quietly.** Closing the window keeps OpenSSC in the notification area (the system tray on Linux; on a desktop without one it is minimised). **Settings › Start with Windows**, or **Start when you sign in** on Linux, starts it hidden.

### Controls

| Tab | Controls (shown when the device supports them) |
| --- | --- |
| Sound | Equaliser presets and bands (5, 6 or 10 bands, or whatever the device describes), sound mode / ULT mode, custom equaliser, bass level, high-power bass, DSEE upscaling (named for the model: DSEE, DSEE HX, DSEE Extreme), spatial sound, sound-field optimisation, sound-leakage reduction, TV audio clarity and sync, virtual venue and sound position (older models) |
| Noise control | Noise cancelling / ambient sound / off, ambient level, focus on voices, noise-cancelling strength, adapt to surroundings, noise-cancelling optimiser, Speak-to-Chat (sensitivity, voice focus, return time), automatic noise control |
| Controls | Button and touch assignments, volume and media keys, call settings, pause when taken off, automatic playback, voice assistant, wake word, head gestures, automatic volume, vibration, microphone control, ear-tip type |
| Lights & party | Light modes, default light colour, DJ effects with a touch pad |
| Connections | The device's own list of paired phones and PCs (connect, disconnect, unpair, play here), keep sound on the playing device, music hand-over, switch to the playing device, input source (only the inputs the speaker has), multipoint, connection quality (sound vs stability), Classic or LE Audio, LE Audio mode, Bluetooth LE connection, Google Fast Pair |
| Battery & power | Battery per device, earbud and case; automatic power off; battery care; power saving; STAMINA mode / extended battery life; auto standby; connect from standby; touch-panel light; USB-port moisture; turn off; reset |
| System | Voice prompts and language, spoken battery level, power and effect sounds, settings the device describes itself, and an **About this device** panel listing every feature the device reported |

Cards marked **Experimental** follow the published protocol description but haven't been confirmed on hardware yet. A card for a setting appears only after the device has answered with its current value, so you never see a setting the device doesn't report. A few cards for actions, such as turning the device off, have no value to wait for and appear when the device lists the feature.

### Supported devices

Every model on Sony's Sound Connect compatibility list (September 2026):

- **Over-ear:** WH-1000XX, WH-1000XM6, XM5, XM4, XM4C, XM3, XM2; WH-ULT900N (ULT WEAR); WH-XB910N, XB900N, XB700; WH-CH730N, CH720N, CH700N, CH530, CH520; WH-H910N, H900N, H810, H800; MDR-XB950N1, XB950B1; WH-G910N
- **Earbuds:** WF-1000XM6, XM5, XM4, XM3, WF-1000X; LinkBuds S (WF-LS900N), LinkBuds Fit (WF-LS910N), LinkBuds (WF-L900, L900UC), LinkBuds Open (WF-L910), WF-LC900; WF-C710N, C700N, C510, C500; WF-H800; WF-SP900, SP800N, SP700N; INZONE Buds (WF-G700N)
- **Neckbands:** WI-1000XM2, WI-1000X, WI-C600N, WI-C100, WI-H700, WI-SP600N
- **Speakers:** SRS-LS1, SRS-NS7, HT-AN7; SRS-ULT10, ULT30, ULT50, ULT70 (ULT FIELD 7), ULT500, ULT700, ULT900, ULT900AC, ULT1000, ULT3000

#### Music Center devices

OpenSSC also speaks the two protocols of Sony's older Music Center (SongPal) app, for devices such as the HT-MT300 and other HT- soundbars, SRS-X and SRS-XB speakers, GTK, MHC and CMT audio systems, and car stereos. There is no list of supported models: any paired device that offers one of these services over Bluetooth appears. Its page has what the device itself describes: volume, mute, subwoofer and rear level, input source, sound field, equaliser, system settings, battery, and turn off or restart.

Of these devices only an **HT-MT300** has been tried (protocol version 5.000, one of the two protocols). Its settings load, and sound field, night mode, voice, mute, Sofa Mode, subwoofer volume and input source could be changed. Its Bluetooth connection ends a few seconds after it switches to another input. Everything else here is untested, so all of these cards are marked Experimental. Playback buttons, music browsing, network set-up and firmware updates are not included. The protocols are described in [docs/MUSIC-CENTRE-PROTOCOL.md](docs/MUSIC-CENTRE-PROTOCOL.md).

While one of these devices is connected, OpenSSC pauses its scan for Fast Pair devices: an HT-MT300 kept losing its connection with the scan running.

Some of these devices connect to a service on the PC instead of offering one. When a paired Sony device may need it, OpenSSC offers that service, and it accepts connections only from paired Sony devices in its list.

Hardware-tested so far: **ULT FIELD 7** (firmware 3000), and the HT-MT300 as described above. The WH-1000XM4 layouts come from public work. Reports from other models are very welcome; see [Diagnostics](#diagnostics).

## Build and run

Requires the .NET 10 SDK, and either:

- Windows 10 2004 or later (Windows 11 recommended), or
- Linux with BlueZ 5 (the Bluetooth service of every common distribution) and X11 or XWayland.

```
dotnet run --project src/OpenSSC
```

Try it without hardware. Demo mode shows seven simulated devices and never touches Bluetooth, your saved settings or the log. It can run next to the real app:

```
dotnet run --project src/OpenSSC -- --demo
```

Run the tests (protocol, simulator-driven view-models, and a headless render of every page):

```
dotnet test --solution OpenSSC.sln
```

Publish a standalone build:

```
dotnet publish src/OpenSSC -c Release -r win-x64 --self-contained -o publish
dotnet publish src/OpenSSC -c Release -r linux-x64 --self-contained -o publish
```

Each command works on its own system. To check on one system that the code still builds for the other, add `-p:AppPlatform=windows` or `-p:AppPlatform=linux` to `dotnet build`.

### Linux

- The settings channel has not been tried with a real Sony device on Linux yet. It is tested against a stand-in for BlueZ and simulated devices. Reports are very welcome; see [Diagnostics](#diagnostics).
- Fast Pair searches in short bursts, and waits while a Bluetooth audio device is connected, because searching can make its sound stutter.
- On Wayland the desktop doesn't tell OpenSSC which screen you are working on unless the active window is an X11 one, so with several screens a flyout can appear on another one.

## How Fast Pair works here

A device in pairing mode advertises Google's Fast Pair service (0xFE2C) with its model ID. OpenSSC listens for those adverts, and when one comes from close by it looks for the unpaired Sony device (at the advertised address when the device uses its public address, otherwise with a short Bluetooth search) and offers it in a pop-up. If no pop-up appears, the log (Settings › Diagnostics) has a line for every Fast Pair advert the PC heard, saying whether the device was in pairing mode and close enough. **Connect** pairs it through Windows or BlueZ, and it then appears in the device list.

Full Fast Pair also verifies the device using keys that only Google holds, so OpenSSC uses the system's standard pairing for the last step, as Windows' own Swift Pair does. OpenSSC remembers which Fast Pair model ID belonged to which model after a successful pairing, so the next pop-up for that model can name it straight away. That mapping is stored locally and never sent anywhere.

## Diagnostics

Logs, including every message exchanged with your devices, go to `%LocalAppData%\OpenSSC\logs\openssc.log`, or `~/.local/share/OpenSSC/logs/openssc.log` on Linux (**Settings › Diagnostics › Open log folder**). Each device's **System › About this device** panel lists the features it reported and which of them OpenSSC supports.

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

## Notes from real hardware

Confirmed on a ULT FIELD 7, where public descriptions were incomplete:

- The speaker exposes RFCOMM service `956C7B26-…` and answers the protocol query with an 8-byte (generation 2) reply.
- Capability lists are (ID, byte) pairs, not single IDs.
- The ULT button is the equaliser's sound-effect selector (sub-function `0x30`): `00` off, `02` ULT 1, `03` ULT 2, `04` custom. It cycles 02 → 03 → 00.
- The custom equaliser (sub-function `0x31`) has 7 bands (63 Hz to 16 kHz) and 21 steps, and is only available while Custom is selected.
- The speaker closes the settings channel when another app (such as Sound Connect on a phone) takes it. OpenSSC reconnects automatically, backing off to once a minute.

OpenSSC is in English only. Its text is in the code, not in resource files.

## Project layout

```
src/OpenSSC.Core        Protocol, sessions, value tables, model catalogue, simulator (no platform APIs)
src/OpenSSC.Bluetooth   RFCOMM and GATT transports, paired-device watcher, Fast Pair
src/OpenSSC             The Avalonia app: ViewModels, Views, Services
tests/                  Core tests, and app tests with headless UI snapshots
tools/Probe             Raw protocol probe for developers
docs/ARCHITECTURE.md    How the pieces fit, and how to add a control
docs/MUSIC-CENTRE-PROTOCOL.md   The protocols of older devices
```

## License

Copyright (C) 2026 OpenSSC contributors.

OpenSSC is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. It is distributed in the hope that it will be useful, but WITHOUT ANY WARRANTY; without even the implied warranty of MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See [LICENSE](LICENSE) for details.

Sony, WH-1000X, WF-1000X, LinkBuds, ULT, INZONE, DSEE, STAMINA and Speak-to-Chat are trademarks of Sony Group Corporation. Google Fast Pair is a trademark of Google LLC. Other names are trademarks of their owners.
