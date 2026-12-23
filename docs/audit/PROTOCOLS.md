# Protocols as implemented

Read from the code at commit `024e633`, not from what the README says. Bytes are hexadecimal. "Inferred" means the code itself says the layout was worked out from the protocol's patterns and not confirmed; the app marks those cards **Experimental**. "Spec" is the clean-room specification the code cites; it isn't in this repository, so references to it could not be followed by other contributors.

The table of tests for each item is at the end, under [Test matrix](#test-matrix).

## Overview

| Protocol | Frame type | Spoken by | Session class |
| --- | --- | --- | --- |
| Sound Connect, generation 2 | `0C` (table 1), `0E` (table 2) | headphones, earbuds and speakers from about 2020 | `DeviceSession` |
| Sound Connect, generation 1 | same | WH-1000XM4 and earlier | `DeviceSession` |
| Music Centre, Tandem | `00` | soundbars, speakers and audio systems from about 2013 | `TandemSession` |
| Music Centre, MC1 | `02` | later Music Centre speakers | `Mc1Session` |
| Google Fast Pair (adverts only) | n/a | any device in pairing mode | `FastPairScanner` |

**Not implemented:** Wi-Fi or LAN control (Sony's Audio Control API, UPnP, mDNS discovery), firmware updates, music browsing, tuner presets, network set-up, Fast Pair's key-based pairing. The README claims none of these.

## Transports

| ID | Transport | How it is found | Status |
| --- | --- | --- | --- |
| X1 | RFCOMM, PC to device | SDP: cached records, then a fresh query; first match in the order below | Confirmed on a ULT FIELD 7 |
| X2 | RFCOMM, device to PC | The PC registers `91819D50-5D72-4478-A001-29EB2C763568`; only sockets from listed, paired Sony devices are kept | HT-MT300 uses this |
| X3 | GATT | One of five Sony services; notifications in, writes without response out, chunks of at least 20 bytes | **Never run on hardware** (the code says so). `GattReadyFlag` is declared but not used |
| X4 | Simulator | `SimulatedDevice` | Tests and `--demo` |

RFCOMM services, in order: `956C7B26-…` (generation 2), `96CC203E-…` (generation 1), byte-reversed forms of both, `764CBF0D-…` (MC1), its reversed form, `B9B213CE-…` (Tandem), its reversed form.

GATT services (base `xxxxxxxx-6BC7-4802-8E9A-723CECA4BD8F`): `5B833E20` headphones, `E21` speaker, `E23` generation 1 speaker, `E24` party speaker, `E25` home theatre.

## Framing (all protocols)

| ID | Rule |
| --- | --- |
| F1 | `3E`, escaped(type, sequence, length as 4 bytes big-endian, payload, checksum), `3C` |
| F2 | Checksum: low byte of the sum from type to the end of the payload |
| F3 | `3C`, `3D`, `3E` inside a frame become `3D 2C`, `3D 2D`, `3D 2E` |
| F4 | A frame may be split across reads, and a read may hold several frames |
| F5 | A bad length or checksum drops the frame without an acknowledgement |
| F6 | Tandem only: a payload one byte shorter than declared is accepted if the checksum holds (seen on an HT-MT300) |
| F7 | Types `00 02 07 09 0A 0C 0D 0E 27 2C 2D` need an acknowledgement; the same type + `10` does not |

Types `07 09 0A 0D 27 2C 2D` are acknowledged and then ignored: no messages are implemented for them.

## Link layer (all protocols)

| ID | Rule |
| --- | --- |
| L1 | An acknowledgement is type `01`, no payload, with the opposite sequence bit |
| L2 | One unacknowledged frame at a time; the next frame uses the bit from the acknowledgement |
| L3 | No acknowledgement in 1.2 s: send again with the same bit. 3 attempts for Sound Connect, 10 for Music Centre |
| L4 | An acknowledgement carrying our own current bit belongs to an earlier frame and is ignored |
| L5 | A received frame equal to the previous one (type, bit, payload) is acknowledged but not delivered again |
| L6 | Exception to L5: the Tandem opening message `00` is always delivered, because the device repeats it to start over |
| L7 | Two messages in a row without any acknowledgement, or a write that hangs, close the channel (OpenSSC's own rule, added in the refactor) |

## Sound Connect

### Session

| ID | Step | Message | Reply |
| --- | --- | --- | --- |
| S1 | Protocol information, asked twice | T1 `00 00` | `01 …`. 8 bytes or more: generation 2, revision at 2 to 5, table flags at 6 and 7 (`00` = available). Shorter: generation 1 |
| S2 | Capability list, table 1 | T1 `06 00` | `07 00 count entries…`. Entries are (ID, detail) pairs or single IDs; the length decides, otherwise the generation |
| S3 | Capability list, table 2 (generation 2 only) | T2 `06 00` | same |
| S4 | Model, firmware | T1 `04 01`, `04 02` | `05 xx length text` |
| S5 | Series and colour | T1 `04 03` | `05 03 series colour` |
| S6 | No capability list: most features are asked for anyway, and a card shows only if the device answers. Not asked for: bass level, noise-cancelling optimiser, playback, power off and reset, USB port, settings the device describes, and on generation 1 the left, right and case batteries. Of several variants of a feature only the first is tried | | |
| S7 | Unanswered requests give up after 2.5 s, series and colour (S5) after 1.5 s, actions on the paired-device list (A23, A24) after 15 s | | |

Declared but unused: identity messages `02`/`03`, groups Firmware `30`, LE Audio `40`, Logging `C0`, HearingSafety T2 `50`, and generation 1 Sensing `70` and Playback `A0`.

### Message pattern

ID = group + operation: `+0/+1` capability, `+2/+3` status, `+6/+7` parameter, `+A/+B` extended (query/reply); `+4` status set, `+8` parameter set, `+C` extended set; `+5`, `+9`, `+D` the matching notifications. Byte 1 is the sub-function. A set is the last message the device sent with the ID changed and only the wanted bytes edited, unless a row says "built".

### Structured features

Tables: T1 unless marked. "Cap" is the capability ID that enables the feature.

| ID | Feature | Gen | Cap | Messages | Inferred |
| --- | --- | --- | --- | --- | --- |
| A1 | Battery, single / left-right / case | 2 | `20 21 22` | `22 00/01/02` → `23`, `25`: level, state (pairs for left-right) | no |
| A2 | Battery with low threshold | 2 | `28 29 2A` | `22 08/09/0A`, threshold after the levels | no |
| A3 | Battery | 1 | `11 15 18` | `10 00/01/02` → `11`, `13` | no |
| A4 | Active codec | 2 / 1 | `12` / `13` | `12 02` → `13`, `15` / `18 00` → `19`, `1B` | no |
| A5 | Upscaling indicator | 2 / 1 | `13` / `12` | `12 03` → `13`, `15` / `14 00` → `15`, `17` | no |
| A6 | Noise control layouts `01 13 14 16 17 18 19 21 22` | 2 | `61 64 65 6A 6B 6C 6D 66 67` | `66 layout` → `67`, `69`; set `68` | layout `17` confirmed on a WH-1000XM5, rest from public descriptions |
| A7 | Noise control layouts `01 02 03` | 1 | `61 62 63` | same IDs, 8-byte layout | no |
| A8 | Noise-cancelling optimiser | 2 | `80 81 82` | `82 sub` → `83`, `85`; start `84 sub 01`, cancel `84 sub 00` (built); result `86` → `87`, `89` | yes |
| A9 | Noise-cancelling optimiser | 1 | `81` | the same with a status byte: `84 01 00 01`, `84 01 00 00` | no |
| A10 | Speak-to-Chat | 2 | `F2`, `FC` | sub `02` or `0C`: `F6` → `F7`, set `F8`; details `FA` → `FB`, set `FC` | no badge |
| A11 | Speak-to-Chat | 1 | `F5` | sub `05`, value at 3; offset 2 = `02` is the preview switch and is ignored | no |
| A12 | Sound mode / ULT button | 2 | `54` | sub `30`: `50` list, `56` → `57`, `59`; set `58 30 code` (built) | no |
| A13 | Equaliser | 2 | `50 52 53 57` | sub `00 02 03 04`: `50`, `52`, `56` → `57`, `59`; preset set `58 sub preset 00`, bands `58 sub preset count bands…` (built). Sub `03` has a bass byte after the preset | no badge |
| A14 | Equaliser | 1 | `51`, `53` | sub `01`, `03`; same layout | no |
| A15 | Custom equaliser | 2 | `55` | sub `31`: `50` size, `5A` → `5B` band names, `52` availability, `56`/`58` steps | no |
| A16 | Bass level | 2 / 1 | `51` / `52` | sub `01` / `02`: signed level; set built | yes / no |
| A17 | Buttons and touch | 2 / 1 | `F3 FE` / `F6` | sub `03 0E` / `06`: count, one code per key | yes |
| A18 | Volume, mute | 2 | `A1`-`A4` | sub `20`, or `30` with mute: `A0`, `A6` → `A7`, `A9`; set `A8` | yes |
| A19 | Play, pause, skip | 2 | `A1`-`A4` | `A2 sub` → `A3`, `A5`; command `A4 sub code` (built) | yes |
| A20 | Call settings | 2 | `F8` | sub `08`: `F0` maximums, `F6`/`F8` values | yes |
| A21 | Lights | 2 | T2 `FC` | T2 sub `0E`: `F0` list, `F2`, `F6`/`F8` mode (built) | no |
| A22 | DJ effects and pad | 2 | T2 `70 73` | T2 `70 00`, `72`, `76`/`78`; pad `7C 00 op x y`: touch then lift, never move | yes |
| A23 | Paired hosts | 2 / 1 | T2 `30 32 33` / T1 `38` | T2 sub `00`, or `02` with class: `30` limits, `36` → `37`, `39` list; action `3C sub action address` → `3D` | no / yes |
| A24 | Play here | 2 | T2 `31` | T2 `3C 01 address` → `3D 01 result address` | no |
| A25 | Automatic power off | 2 / 1 | `24 25` / `F4` | `26 04/05` → `27`, set `28` / `F6 04` → `F7`, set `F8` | no |
| A26 | Turn off | 2 / 1 | `23` / `21` | `24 03 01` / `22 00 01` (built) | no |
| A27 | Reset settings, factory reset | 2 | `F9` | `F4 09 code` (built) | yes |
| A28 | USB port moisture | 2 | T2 `23` | T2 `22 02` → `23`, `25` | yes |
| A29 | Settings the device describes | 2 / 1 | `D1`-`D4` | `D0 sub` → `D1` title and summary; `D6`/`D8` value. Generations differ in where the kind byte is and what it means | list form only |
| A30 | Confirmation questions | both | none | `99 kind type action` → answer `98 kind type answer` | codes without known text show a generic question |

### Simple settings

One value byte in a parameter message, from the table in `SettingDefinitions.cs`. Query replies come as query + 1 and changes as set + 1. All sets edit the device's last message. IDs in the test matrix: `D-<generation>-<query>`.

#### Generation 2

| Setting | Table | Capability | Query | Set | Value at | Coding | Inferred |
| --- | --- | --- | --- | --- | --- | --- | --- |
| DSEE upscaling | 1 | `E2` | `E6 01` | `E8 01` | 2 | 1 = on | no |
| DSEE upscaling | 1 | `ED` | `E6 0B` | `E8 0B` | 2 | 1 = on | yes |
| Spatial sound | 1 | `B0` | `B6 00` | `B8 00` | 2 | 0 = on | yes |
| Sound field optimisation | 1 | `83` | `86 30` | `88 30` | 2 | 0 = on | no |
| Sound leakage reduction | 1 | `E9` | `E6 07` | `E8 07` | 2 | 0 = on | yes |
| TV audio clarity | 1 | `84` | `86 31` | `88 31` | 2 | 0 = on | yes |
| TV audio sync | 1 | `84` | `86 31` | `88 31` | 3 | list | yes |
| Button sound effect | 1 | `58` | `56 40` | `58 40` | 2 | list | yes |
| Adjust noise control by activity | 1 | `70` | `76 00` | `78 00` | 2 | 0 = on | yes |
| Adaptive control | 1 | `71` | `76 01` | `78 01` | 2 | 0 = on | yes |
| Pause when taken off | 1 | `F1` | `F6 01` | `F8 01` | 2 | 0 = on | yes |
| Start playback automatically | 1 | `B1` | `B6 01` | `B8 01` | 2 | 0 = on | yes |
| Start playback automatically | 1 | `B8` | `B6 02` | `B8 02` | 2 | 0 = on | yes |
| Voice assistant | 1 | `F4` | `F6 04` | `F8 04` | 2 | list | yes |
| Wake word | 1 | `F5` | `F6 05` | `F8 05` | 2 | 0 = on | yes |
| Head gestures | 1 | `FF` | `F6 0F` | `F8 0F` | 2 | 0 = on | yes |
| Automatic volume | 1 | `FA` | `F6 0A` | `F8 0A` | 2 | 0 = on | yes |
| Vibration | 1 | `F0` | `F6 00` | `F8 00` | 2 | 0 = on | yes |
| Microphone control | 2 | `F9` | `F6 0B` | `F8 0B` | 2 | 0 = on | yes |
| Ear tip material | 1 | `F7` | `F6 07` | `F8 07` | 2 | list | yes |
| Ear tip size | 1 | `F7` | `F6 07` | `F8 07` | 3 | list | yes |
| Default light colour | 2 | `FE` | `F6 10` | `F8 10` | 2 | list | yes |
| Keep sound on the playing device | 2 | `31` | `36 01` | `38 01` | 2 | 0 = on | no |
| Music hand-over | 2 | `34` | `36 03` | `38 03` | 2 | 0 = on | yes |
| Switch to the playing device | 2 | `F7` | `F6 09` | `F8 09` | 2 | 0 = on | yes |
| Switch to the playing device | 2 | `F8` | `F6 0A` | `F8 0A` | 2 | 0 = on | yes |
| Input | 2 | `FA` | `F6 0C` | `F8 0C` | 2 | list | yes |
| Bluetooth connection quality | 1 | `E1` | `E6 00` | `E8 00` | 2 | list | no |
| Bluetooth connection quality | 1 | `E3` | `E6 02` | `E8 02` | 2 | list | yes |
| Audio connection | 1 | `E7` | `E6 05` | `E8 05` | 2 | list | yes |
| LE Audio mode | 2 | `62` | `66 02` | `68 02` | 2 | list | yes |
| Bluetooth LE connection | 1 | `B2` | `B6 10` | `B8 10` | 2 | 0 = on | yes |
| Battery care | 1 | `2C` | `26 0C` | `28 0C` | 2 | 0 = on | no |
| Battery care | 2 | `22` | `26 01` | `28 01` | 2 | 0 = on | no |
| Power saving | 1 | `26` | `26 06` | `28 06` | 2 | 0 = on | yes |
| Extended battery life | 1 | `2E` | `26 0E` | `28 0E` | 2 | 0 = on | yes |
| Auto standby | 2 | `20` | `26 00` | `28 00` | 2 | 0 = on | yes |
| Connect from standby | 1 | `2D` | `26 0D` | `28 0D` | 2 | 0 = on | yes |
| Touch panel light | 1 | `2F` | `26 0F` | `28 0F` | 2 | 0 = on | yes |
| Voice prompts | 2 | `41` | `46 01` | `48 01` | 2 | 0 = on | yes |
| Voice prompts | 2 | `42` | `46 02` | `48 02` | 2 | 0 = on | yes |
| Voice prompts | 2 | `44` | `46 20` | `48 20` | 2 | 0 = on | yes |
| Voice prompts | 2 | `40` | `46 00` | `48 00` | 2 | 0 = on | yes |
| Voice prompt language | 2 | `41` | `46 01` | `48 01` | 3 | list | yes |
| Voice prompt language | 2 | `42` | `46 02` | `48 02` | 3 | list | yes |
| Voice prompt language | 2 | `44` | `46 20` | `48 20` | 3 | list | yes |
| Spoken battery level | 2 | `46` | `46 30` | `48 30` | 2 | 0 = on | yes |
| Power on and off sound | 2 | `47` | `46 31` | `48 31` | 2 | 0 = on | yes |
| Effect beeps | 2 | `48` | `46 32` | `48 32` | 2 | 0 = on | yes |

#### Generation 1

| Setting | Table | Capability | Query | Set | Value at | Coding | Inferred |
| --- | --- | --- | --- | --- | --- | --- | --- |
| DSEE upscaling | 1 | `E2` | `E6 02` | `E8 02` | 3 | 1 = on | no |
| Virtual venue | 1 | `41` | `46 01` | `48 01` | last | list | yes |
| Sound position | 1 | `42` | `46 02` | `48 02` | last | list | yes |
| Pause when taken off | 1 | `F3` | `F6 03` | `F8 03` | 3 | 1 = on | no |
| Vibration | 1 | `F1` | `F6 01` | `F8 01` | last | 1 = on | yes |
| Bluetooth connection quality | 1 | `E1` | `E6 01` | `E8 01` | last | list | yes |
| Power saving | 1 | `F2` | `F6 02` | `F8 02` | last | 1 = on | yes |
| Voice prompts | 2 | `39` | `46 01 01` | `48 01` | 3 | 1 = on | no |

Where several definitions cover the same setting (voice prompts, upscaling, battery care and others), the first one whose capability the device declares is used.

## Music Centre: Tandem

The device speaks first. Layouts: [../MUSIC-CENTRE-PROTOCOL.md](../MUSIC-CENTRE-PROTOCOL.md).

| ID | Item | To the device | From the device |
| --- | --- | --- | --- |
| T1 | Opening message | `04`, then `04 00`, if nothing arrives in 2 s | `00 version(2) kind count sources…` |
| T2 | Set-up, version `5000` and up | `0F 01`, `01 hh mm ss`, `05 00 00 01`, `0F 02`, and `0F 00` at the end | description messages, then `03` |
| T3 | Set-up, older versions | `10 02 01`, clock, host settings | same |
| T4 | Model, firmware, colour | | `07 00`, `07 01`, `07 03` |
| T5 | Volume, subwoofer, rear | `91 type`; set `93 type 02 level`, or `93 type 01/00 00` for up/down | `06 type direct steps`; `92`, `94` |
| T6 | Mute | `91 03`; set `93 03 direct on` | `06 03 direct`; `92 03`, `94 03` |
| T7 | Sound settings tree | `91 type (control) item option`; set `93 type (control) item vtype length value` | `06 10/11/12/20 class…`; `92`; `94` lists what changed |
| T8 | System settings tree | `F2 …`; set `F4 …` | `0C 10 11 12 13 20 31 33 class…`; `F3`; `F5` |
| T9 | Tree classes `00 01 02 20 21 22` | | |
| T10 | Editors by select type: list `00 06 07 08 22`, on/off `01`, number `02`, slider `03 04 32`, up/down `05`, equaliser `10`, high/medium/low `12`, action `20`, text `21 31` | value types `00 01 02 03 04 05 10 12 20 22 32` | value types also `11`, `21`, `31` |
| T11 | Source | `30 00 01 code 00` (+ `number 00` from `5000`); `35 00` asks (from `5000`) | `31 code …`, `36 code …` |
| T12 | Source names given by the owner | | `0E 00 count …` |
| T13 | Leaving Bluetooth: ask `35 00` after 6 s; close the channel if nothing answers in 4 s | | |
| T14 | Battery | `66` | `1E 00`/`1E 03` presence; `67`, `68` levels |
| T15 | Device starts over | repeats T2/T3 | `00` again |
| T16 | Device ends the session | | `1F` |

Hardware: an HT-MT300 (version 5.000) was used by the project's owner. The repo's documents still said "not tested".

## Music Centre: MC1

The host asks for everything. **No device has been tried.**

| ID | Item | Messages |
| --- | --- | --- |
| M1 | Protocol version, asked twice | `00 00` → `01 00 version(4)` |
| M2 | Host information the device wants | `02 00` → `03 00 … text, count, kinds` |
| M3 | Model, firmware, colour | `04 00`, `04 01`, `04 03` → `05 …` |
| M4 | Function list | `06 00` → `07 00 count functions…` |
| M5 | Clock, language | `08 00 hh mm ss`, `08 01 01` → `09` |
| M6 | Volumes (`D0 D1 D2`) | `D0 fn` → `D1 fn min max`; `D6`/`D7`, set `D8 fn level`, `D9` |
| M7 | Volumes by steps (`D3 D4 D5`) | `D8 fn 00` up, `D8 fn 01` down |
| M8 | Mute (`D6`), mute cycle (`D7`) | `D8 D6 on`, `D8 D7` |
| M9 | Source (`20`) | `20 20` list, `26`/`27`, set `28`, `29` |
| M10 | Settings tree (`30`) | `30 30` → `31 30 length(2) zip` with `settings_tree.json` |
| M11 | Setting status | `32 fn id` → `33`, `35`: name, availability, range or choices |
| M12 | Setting values `b s es ei ef ri rf xc` (`32 31 33 34 35 36 37 39`) | `36`/`37`, set `38`, `39`. On/off is `00` = on |
| M13 | Turn off, restart | `C8 C0`, `C8 C1` |
| M14 | Battery | `C2 C2` → `C3`, `C5`: level, charging |

## Fast Pair and pairing

| ID | Item | Status |
| --- | --- | --- |
| P1 | Advert: 16-bit service data `FE2C`, exactly 3 bytes = model ID = pairing mode; ignored below -85 dBm | Implemented, tested by hand only |
| P2 | Finding the device: by public address, otherwise a short Bluetooth search | same |
| P3 | Pairing through Windows' custom pairing (confirm only, PIN `0000`, confirm match) | same. No key-based pairing |
| P4 | Learned model names, kept in settings | Implemented |

## Devices

`ModelCatalog.All` holds 117 models: 62 from the Sound Connect list and 55 from the Music Center era. The catalogue gives a name, an icon and, for 19 of them, the expected generation. **What a device can do is never taken from the model**, except the DSEE name and the ULT FIELD 7's input list; it comes from the capabilities or the description the device sends.

| Hardware use recorded in the repo | Devices |
| --- | --- |
| Used by the owner | ULT FIELD 7 (firmware 3000), HT-MT300 |
| Layouts from public traffic | WH-1000XM4, WH-1000XM5 |
| Everything else | Listed, not tried |

## README claims checked against the code

| Claim | Finding when the audit started |
| --- | --- |
| "OpenSSC reconnects automatically, backing off to once a minute" | **Not when another app keeps taking the channel.** Each short success resets the back-off, so it retries every 3 s |
| Music Center support "has not been tested on hardware yet" | Out of date: HT-MT300 has been used |
| Playback buttons in "Controls" | Generation 2 only, inferred |
| All other listed controls | Present in code; "Experimental" where inferred |

## Test matrix

Every item above, and what tests it. **Source** says where the expected bytes come from. "Code only" marks characterisation tests: they show that the bytes don't change, not that a device understands them. All tests use fake devices.

| Item | Tests | Source |
| --- | --- | --- |
| X1 | `BluetoothTests.RfcommServices_AreTriedInThisOrder`, `ReversedServices_AreTheSameBytesBackwards`. Finding and opening the service: Windows API, manual check | repository notes |
| X2 | `BluetoothTests.ServiceForDevicesThatConnectThemselves`, `DeviceConnectionTests` (a channel the device opens). Accepting the socket: Windows API, manual check | repository notes |
| X3 | `BluetoothTests.GattServices`. Everything else is Windows API; never used with a device | code only |
| X4 | Used by the tests themselves |  |
| F1, F2, F3 | `FrameDecoderTests.Encode_ProducesTheseBytes`, `EncodeAck_ProducesTheseBytes`, `FramingTests.Encode_ProducesMarkersLengthAndChecksum`, `Encode_EscapesMarkerBytes` | specification |
| F4 | `FrameDecoderTests.Decoder_FindsTheWholeFramesAndNothingElse`, `RandomFrames_SurviveRandomSplitting`, `DeviceSessionTests.WholeSession_WorksWhateverTheReadsLookLike` | specification |
| F5 | `FrameDecoderTests.Decoder_AfterADamagedFrame_ReadsTheNextOne`, `FrameThatNeverEnds_IsDroppedAndTheNextOneRead`, `OneDamagedByte_NeverChangesWhatAFrameSays`, `RandomBytes_NeverThrow`, `FramingTests.Decoder_DropsFramesWithBadChecksum` | specification |
| F6 | `TandemFramingTests` (2) | recorded traffic |
| F7 | `FramingTests.NeedsAck_FollowsFrameTypeTable`, `PayloadTable_MapsUnacknowledgedVariants`, `FrameLinkTests.UnacknowledgedType_ReturnsAtOnce` | specification |
| L1 | `FrameLinkTests.ReceivedFrame_IsAcknowledgedWithTheOppositeBit` | specification |
| L2 | `FrameLinkTests.SequenceBit_AlternatesWithEachAcknowledgement`, `ConcurrentSends_WaitForEachOther`, `Cancelling_StopsTheWaitButKeepsTheOrder` | specification |
| L3 | `FrameLinkTests.LostAcknowledgement_SendsTheSameFrameAgain`, `NoAcknowledgement_GivesUpAfterTheLastAttempt`, `TandemLinkTests.UnansweredFrame_IsResent` | specification |
| L4 | `FrameLinkTests.AcknowledgementOfAnEarlierFrame_IsIgnored`, `TandemLinkTests.LateAcknowledgementOfTheLastFrame_DoesNotAnswerTheNextOne` | recorded traffic |
| L5 | `FrameLinkTests.RepeatedFrame_IsAcknowledgedButDeliveredOnce` | specification |
| L6 | `FrameLinkTests.RepeatedFrame_ThatStartsOver_IsDeliveredAgain` | repository notes |
| L7 | `FrameLinkTests.DeviceThatStopsAnswering_IsLetGoAfterTwoFrames`, `DeviceThatOnlyIgnoresSomeFrames_StaysConnected`, `WriteThatHangs_ClosesTheLink` | OpenSSC's own rule |
| S1 | `CapabilityTests.ProtocolInfo_ReadsRevisionAndTables`, `ProtocolInfo_AnythingShorterThanEightBytesIsGeneration1`, `HandshakeTests.Gen2_AsksInOrderAndKeepsTheAnswers`, `Gen1_IsRecognisedByAShortReplyAndHasOneList`, `ProtocolQuery_IsRepeatedOnceAfterTheTimeOut`, `ProtocolQuery_GivesUpAfterTheSecondTimeOut` | specification. The repeat (asked twice) comes from PROTOCOLS.md. |
| S2 | `CapabilityTests.CapabilityList_TakesTheEntryWidthFromTheLength`, `HandshakeTests.Gen2_AsksInOrderAndKeepsTheAnswers`, `Gen1_IsRecognisedByAShortReplyAndHasOneList` | repository notes. |
| S3 | `CapabilityTests.CapabilityList_KeepsTheTableItCameFrom`, `HandshakeTests.Gen2_AsksInOrderAndKeepsTheAnswers`, `Gen2_WithoutTable2DoesNotAskForItsList` | specification. |
| S4 | `HandshakeTests.Gen2_AsksInOrderAndKeepsTheAnswers`, `Gen1_IsRecognisedByAShortReplyAndHasOneList`, `MessageTests.PrefixedString_ReadsTheTextAndWhereItEnds`, `DevicePageTests.FirstQueries` | specification. |
| S5 | `HandshakeTests.Gen2_AsksInOrderAndKeepsTheAnswers`, `SeriesAndColour_GiveUpAfterOneAndAHalfSeconds` | specification. The 1.5 s wait is a characterisation. |
| S6 | `HandshakeTests.CapabilityList_UnansweredLeavesTheSetUnknown`, `FeatureCatalogTests.WithoutAListMostFeaturesAreTried`, `Battery_AsksForTheDeclaredKinds` | code only. |
| S7 | `HandshakeTests.Request_ReturnsNothingAfterTheTimeOut`, `ProtocolQuery_GivesUpAfterTheSecondTimeOut` | repository notes. |
| Message pattern | `MessageTests.Build_AddsTheOperationToTheGroup`, `ToSet_ChangesOnlyTheId`, `Matches_NeedsTheSameTableGroupAndSubFunction`, `FromFrame_TakesTheTableFromTheFrameType`, `FromFrame_IgnoresEveryOtherType`, `OnOff_UsesTheCodingBothWays` | specification. MessageTests also covers PayloadReader. |
| A1 | `BatteryCodecTests.Query`, `Decode`, `Decode_IgnoresOtherMessages`, `Decode_CutShortIsRefusedAtEveryLength`, `FeatureCatalogTests.Battery_AsksForTheDeclaredKinds`, `DevicePageTests.Battery_IsReadAgainEveryMinute` | specification. Clamping of out-of-range values is in BatteryCodecTests.Characterisation. |
| A2 | `BatteryCodecTests.Query`, `Decode`, `FeatureCatalogTests.Battery_AsksForTheDeclaredKinds`, `DevicePageTests.Header_ShowsEveryBattery` | specification. The right earbud's own threshold is not read; nothing uses the thresholds. |
| A3 | `BatteryCodecTests.Query`, `Decode`, `Characterisation.Generation1_LeftAndRightUseTheGeneration2Order`, `FeatureCatalogTests.Battery_AsksForTheDeclaredKinds` | specification. The order of left and right in generation 1 is not confirmed. |
| A4 | `DevicePageTests.FirstQueries`, `Header_ShowsCodecAndUpscaling` | specification. |
| A5 | `DevicePageTests.FirstQueries`, `Header_ShowsCodecAndUpscaling`, `SettingDefinitionTests.Upscaling_IsNamedAfterItsEngine` | specification. |
| A6 | `NoiseControlCodecTests` (8 tests), `NoiseControlCardTests` (7 tests) | specification. |
| A7 | `NoiseControlCodecTests.Gen1_Decode`, `Gen1_Encode`, `Characterisation.Gen1_LevelIsClampedToOneToTwenty`, `Characterisation.Gen1_ShortReportsAreFilledUp`, `NoiseControlCardTests.NoiseControl_AsksForItsLayout`, `NoiseControl_Generation1` | recorded traffic. Layout 02 from WH-1000XM4 traffic, as recorded in the repo; layouts 01 and 03 from the spec. |
| A8 | `NoiseControlCardTests.Optimiser`, `Optimiser_ShowsAMeasuredPressure` | code only. Progress codes and pressure values are in the spec; the offsets are inferred. |
| A9 | `NoiseControlCardTests.Optimiser`, `Optimiser_ShowsAMeasuredPressure` | repository notes. |
| A10 | `NoiseControlCardTests.SpeakToChat_Asks`, `SpeakToChat_Switch`, `SpeakToChat_Details`, `SpeakToChat_ShowsTheDurationsTheDeviceGives` | specification. |
| A11 | `NoiseControlCardTests.SpeakToChat_Asks`, `SpeakToChat_Switch`, `SpeakToChat_IgnoresThePreviewSwitchOfGeneration1`, `SpeakToChat_Details` | specification. The preview message comes from the repo's record of WH-1000XM4 traffic. |
| A12 | `SoundCardTests.SoundMode_IsNamedAfterTheDevice`, `SoundMode_SendsTheChosenCode`, `SoundMode_OffersWhatTheDeviceLists` | repository notes. The layout of the capability list is a characterisation. |
| A13 | `EqualizerCodecTests` (5 tests), `SoundCardTests` (9 tests) | specification. The preset list in the capability reply is a characterisation (EqualizerCodecTests.PresetListCharacterisation). |
| A14 | `EqualizerCodecTests.SelectPreset`, `SetBands`, `Decode`, `SoundCardTests.Equaliser_AsksForItsVariant`, `Equaliser_ShowsTheCurveAndSelectsPresets` | specification. |
| A15 | `EqualizerCodecTests` (5 tests), `SoundCardTests` (2 tests) | repository notes. The size reply and label types are in the spec; the rest is recorded as confirmed on a ULT FIELD 7. |
| A16 | `SoundCardTests.BassLevel` | specification. |
| A17 | `ControlCardTests.Keys`, `Keys_AddAnUnlistedPresetToTheChoices`, `Keys_IgnoreImplausibleMessages`, `Keys_FollowTheirAvailability` | specification. |
| A18 | `ControlCardTests.Playback` | specification. |
| A19 | `ControlCardTests.Playback` | code only. State and command codes are in the spec; the sub-function is inferred by the code. |
| A20 | `ControlCardTests.Calls`, `Calls_WithoutACallVolume` | code only. |
| A21 | `ControlCardTests.Lights` | repository notes. |
| A22 | `ControlCardTests.DjEffects_Ask`, `DjEffects`, `DjEffects_SayWhatBlocksThem` | code only. Effect and reason codes are in the spec; the layouts are not. |
| A23 | `HostListCodecTests` (9 tests), `ConnectionAndPowerCardTests` (5 tests) | specification. The spec covers generation 2; the generation 1 form follows PROTOCOLS.md, which calls it inferred. |
| A24 | `HostListCodecTests.PlayHere`, `Result`, `ConnectionAndPowerCardTests.Hosts_PlayHere` | repository notes. Result codes are in spec 5.8. |
| A25 | `ConnectionAndPowerCardTests.AutomaticPowerOff`, `AutomaticPowerOff_ShowsAnUnknownCode` | specification. |
| A26 | `ConnectionAndPowerCardTests.PowerActions_AskFirst` | specification. |
| A27 | `ConnectionAndPowerCardTests.PowerActions_AskFirst` | code only. The reset codes are in the spec; sending them as a status set is inferred. |
| A28 | `ConnectionAndPowerCardTests.UsbPort` | code only. The two states are in the spec; the message is inferred. |
| A29 | `ConnectionAndPowerCardTests.DescribedSwitch`, `DescribedList`, `DescribedByAKey_GetsReadableWords`, `GeneralSettingCodecTests.Capability`, `Capability_CutShortNeverInventsText`, `Identifiers_BecomeWords` | specification. Only the on/off value messages have a source. The capability layout, lists and key names are characterisations. |
| A30 | `DevicePageTests.Question_IsAskedAndAnswered`, `Question_OfAnUnusualKindIsAnswered`, `Question_CutShortIsIgnored`, `Question_AfterANoTheSettingIsReadAgain`, `Question_Generation1ReadsTheSettingAgain`, `Question_AboutAnOlderChangeReadsNothingAgain` | specification. Generation 2 from the spec, generation 1 from PROTOCOLS.md. Unknown codes, notices and a missing action byte are characterisations. |
| D-2-E601, D-2-8630, D-2-3601, D-2-E600, D-2-260C, D-2-2601, D-1-E602, D-1-F603, D-1-460101 | `SettingDefinitionTests.EveryDefinitionHasARow`, `AsksThenShowsTheReply`, `AChangeSendsTheLastReportWithOneByteEdited`, `ANotificationUpdatesTheCard`, `AnUnavailableStatusTurnsTheCardOff` | repository notes. |
| The other D items (inferred settings) | `SettingDefinitionTests.EveryDefinitionHasARow`, `AsksThenShowsTheReply`, `AChangeSendsTheLastReportWithOneByteEdited`, `ANotificationUpdatesTheCard`, `AnUnavailableStatusTurnsTheCardOff` | code only. |
| Simple settings: choice between variants, titles, input list | `SettingDefinitionTests` (7 tests) | repository notes. |
| Capability detection | `FeatureCatalogTests.EachKindOfDeviceGetsItsCards`, `ADeviceWithoutKnownCapabilitiesGetsNoControls`, `IsHandled_AgreesWithTheCardsForEveryCapability`, `Support_TellsWhyACapabilityHasNoControl` | specification. |
| Model catalogue | `ModelCatalogTests.Match_FindsEveryEntryByItsNamesAndAliases`, `Names_AreUnique`, `Match_FindsNothingInOtherNames`, `GuessFamily_AgreesWithTheCatalogueWhereItKnowsThePrefix` | repository notes. All 117 entries, plain and with an LE_ prefix. |
| Fuzzing, all decoders and cards | `DecoderFuzzTests.RandomPayloads_NeverThrow`, `CardFuzzTests.RandomMessages_NeitherFailNorSendAnything` | code only. Fixed seeds: 2 x 4,000 payloads for the decoders, 4 x 3,000 messages for the cards of both generations. |
| T1 | `TandemHandshakeTests.ADeviceThatNeverSpeaks_IsGivenUpAfterTwelveSeconds`, `AQuietDevice_IsAskedToIntroduceItself`, `ADeviceThatDoesNotEvenAcknowledge_GetsTwoRequestsTenTimesAndIsLetGo` | repository notes |
| T2 | `TandemHandshakeTests.FromVersion5000_EveryStepIsAnnounced`, `TheTime_IsTheClocksInBcd`, `ADescriptionWithoutAnEnd_IsUsedAfterThirtySeconds` | repository notes |
| T3 | `TandemHandshakeTests.BeforeVersion5000_TheHostSaysItIsInFront` | repository notes |
| T4 | `TandemHandshakeTests`, `TandemSettingsTests` | repository notes |
| T5 | `TandemPlaybackTests.ADirectLevel_IsAskedSetAndFollowed`, `ALevelInSteps_GoesUpAndDown` | repository notes |
| T6 | `TandemPlaybackTests.Mute_RepeatsWhetherItIsDirect` | repository notes |
| T7, T8, T9 | `TandemSettingsTests.ATree_BecomesTheseControls`, `EveryTypeOfSetting_HasItsArea`, `ALongList_IsPutTogetherFromItsParts`, `ChangedSettings_AreReadAgain`, `ManyChangesDuringAQuery_AreReadWithOneMore` | repository notes |
| T10 | `TandemSettingsTests.AList_IsAddressedByItsChoice`, `AnOnOffSetting_IsOneByte`, `ANumber_IsTwoBytesWithItsDecimals`, `ASlider_IsOneSignedByte`, `AText_IsShownAndCannotBeWritten`, `TheEqualiser_HasPresetsBandsAndLevels` | repository notes. High/medium/low, up/down, actions and lists with a caution are code only (`TandemCharacterisationTests`) |
| T11 | `TandemPlaybackTests.NumberedSources_AreAskedPickedAndFollowed`, `UnnumberedSources_ArePickedAndFollowed`, `ASourceTheDeviceDoesNotSwitchTo_IsReportedAfterFiveSeconds` | repository notes |
| T12 | `TandemPlaybackTests.NamesGivenByTheOwner_ReplaceTheUsualOnes` | repository notes |
| T13 | `TandemPlaybackTests.ADeviceThatStaysAfterLeavingBluetooth_NeedsNoMoreWarnings`, `ADeviceThatIsGoneAfterLeavingBluetooth_LosesItsChannel`, `BeforeVersion5000_LeavingBluetoothIsNotChecked` | repository notes |
| T14 | `TandemPlaybackTests.TheBattery_IsAskedForIfThereIsOne`, `ABatteryLevel_IsRead` | repository notes |
| T15 | `TandemHandshakeTests.ADeviceThatStartsOverAtAnyStep_IsSetUpAgain`, `ADeviceThatStartsOverLater_IsSetUpAgain`, `ADeviceThatAlwaysStartsOver_IsGivenUpAfterThreeTries` | repository notes |
| T16 | `TandemHandshakeTests.AGoodbyeDuringSetUp_IsASessionException`, `AGoodbyeAfterSetUp_ClosesTheChannel` | repository notes |
| M1 | `Mc1HandshakeTests.TheProtocolVersion_IsAskedForTwice`, `ADeviceThatNeverAnswers_IsGivenUp` | repository notes |
| M2, M5 | `Mc1HandshakeTests.HostInformation_IsSentIfWanted`, `TheTime_IsTheClocksInBcd` | repository notes |
| M3, M4 | `Mc1HandshakeTests.TheHost_AsksForEverythingInThisOrder`, `AMissingReply_CostsOnlyWhatItWasAbout`, `WithoutAListOfFunctions_NothingIsAskedAbout` | repository notes |
| M6 | `Mc1PlaybackTests.ALevel_IsAskedSetAndFollowed`, `ALevelWithoutARange_IsLeftOut` | repository notes |
| M7 | `Mc1PlaybackTests.ALevelInSteps_GoesUpAndDown` | repository notes |
| M8 | `Mc1PlaybackTests.Mute_IsAskedAndSet` | repository notes |
| M9 | `Mc1PlaybackTests.Sources_AreAskedPickedAndFollowed`, `AListOfSources_IsReadAsFarAsItGoes` | repository notes |
| M10 | `Mc1SettingTreeTests` (4 tests), `Mc1SettingsTests.Settings_AreAskedForInTheTreesOrder`, `ABadArchive_CostsOnlyTheSettings` | repository notes |
| M11 | `Mc1SettingsTests.AStatus_SaysWhetherASettingCanBeUsed`, `ANewStatus_ChangesTheNameAndAvailability`, `ANewStatus_ChangesTheRangeAndKeepsTheValue`, `ANewStatus_ChangesTheChoices` | repository notes. The bytes between the name and the values are code only (`Mc1CharacterisationTests`) |
| M12 | `Mc1SettingsTests.AValue_IsAskedSetAndFollowed`, `AText_IsWrittenAsUtf8`, `AnAction_IsConfirmedAndSentWithoutAValue` | repository notes |
| M13 | `Mc1PlaybackTests.TurningOffAndRestarting_IsConfirmedAndSentOnce` | repository notes |
| M14 | `Mc1PlaybackTests.TheBattery_IsAskedForIfThereIsOne`, `ABatteryLevel_IsRead` | repository notes |
| Tandem and MC1 over a poor link, cut short and at random | `MusicCentreLinkTests`, `TandemRobustnessTests`, `Mc1RobustnessTests`, `MusicCentrePayloadTests` | code only |
| P1 | `BluetoothTests.FastPairAdvert`, `FastPairTests`. Receiving adverts: Windows API, manual check | Google's public specification |
| P2, P3 | `FastPairTests` with a fake radio: finding, comparing a number, failing, cancelling. The search and the pairing itself: Windows API, manual check |  |
| P4 | `FastPairTests` | code only |

### Not covered

| Item | Reason |
| --- | --- |
| A6 layouts 11, 12, 15, 30, 40 | The spec gives no usable layout for 11, 12 and 15, and 30 and 40 are other functions. Tests only check that all five are refused. |
| S4, S5 malformed or truncated replies in the handshake | Only a missing series reply and the string reader's truncation are tested, not each identity reply cut short inside a session. |
| Declared but unused groups (identity 02/03, firmware, LE Audio, logging, hearing safety, generation 1 sensing and playback) | PROTOCOLS.md lists them as unused; no code sends or reads them. |
| Real hardware | Not allowed for this task. Everything marked characterisation still needs a device to confirm it. |
