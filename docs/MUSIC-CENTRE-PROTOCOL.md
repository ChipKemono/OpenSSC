# The Music Centre protocols

Sony devices from before Sound Connect were controlled by an app called SongPal, later Music Center. They speak one of two protocols over Bluetooth, **Tandem** or **MC1**. This page describes what OpenSSC uses of each.

**Where this comes from.** No public description of these Bluetooth protocols was found. (The public [python-songpal](https://github.com/rytilahti/python-songpal) project covers a different interface, JSON over Wi-Fi.) The facts here, such as identifiers, message layouts and the order of steps, were read from the Music Center app for Android 7.7.0. No code or text from the app is included in OpenSSC.

**What is confirmed.** The Tandem service UUID is advertised by a real ULT FIELD 7 and WH-1000XM4, which OpenSSC controls through Sound Connect instead. An HT-MT300 has been used with OpenSSC over Tandem 5.000. It offers no service of its own and opens the channel to the PC. The opening messages, the setting tree, reading values, and changing sound settings, mute and the source work as described below. **MC1 has never been tried on a device**, and neither have the parts of Tandem that an HT-MT300 doesn't have.

All numbers are hexadecimal unless noted, and big-endian. "Text" means a length byte followed by UTF-8.

## Services

| UUID | Who offers it | Protocol |
| --- | --- | --- |
| `B9B213CE-EEAB-49E4-8FD9-AA478ED1B26B` | the device | Tandem |
| `764CBF0D-BBCB-438F-A8BB-6B92759D6053` | the device | MC1 |
| `91819D50-5D72-4478-A001-29EB2C763568` | the phone or PC; the device connects to it | Tandem |

Some host stacks report UUIDs byte-reversed. The app tries MC1 before Tandem. A device can offer these next to a Sound Connect service.

## Framing

The same as Sound Connect: start and end markers, escaping, checksum, sequence bit and acknowledgements. Only the frame type differs: `00` for Tandem, `02` for MC1. Types `10` higher need no acknowledgement. An HT-MT300 declares a payload length one byte longer than what it sends in its opening message, with a correct checksum. An acknowledgement carrying the same sequence bit as the frame just sent is a late one and must be ignored. Music Center resends up to ten times.

## Tandem

Byte 0 is the message, byte 1 usually a type.

### Opening a session

1. The device sends `00, version (2), model kind, count, sources…`. From version `5000` each source is a code and a number; before that, only a code. If nothing arrives, the host asks with `04`.
2. Version `5000` and up: the host sends `0F 01`, the time `01 hh mm ss` (BCD), its settings `05 00 00 01` (don't read messages aloud, don't read content aloud, English), then `0F 02`. Older versions: `10 02 01`, the time and the settings.
3. The device describes itself and ends with `03`. On version `5000` and up the host then sends `0F 00`.

The device can send message `00` again at any time. It has started over, and the host repeats steps 2 and 3. This message can be identical to the one before it, sequence bit included, so it must not be dropped as a resend.

### Description messages

| Message | Content |
| --- | --- |
| `07 00` / `07 01` + text | model / firmware |
| `06 01`, `02`, `04` + direct?, steps | volume, subwoofer, rear level. The range is 0 to steps − 1. If not direct, only up and down work |
| `06 03` + direct? | mute |
| `06 10`, `11`, `12`, `20` + class… | equaliser, sound mode, sound field, other sound settings |
| `0C 10` … `33` + class… | system settings: `10` speakers, `11` display, `12` power, `13` clock, `20` other, `31` system, `33` lighting |
| `0E 00` + count, (code, number, text)… | names the owner gave to sources |
| `1E 00` + count, categories… | `03` means there is a battery |

Type `20` always has a control number after it, in every message.

**Classes** describe a tree of settings. The top item of each type is `FFFF`.

| Class | Content |
| --- | --- |
| `00` | text: the menu's name |
| `01` | parent (2), count, (item (2), text)… |
| `02` | item (2), select type, detail length, detail, count, (kind, option (2), text)… |
| `20`, `21`, `22` | as above, with a name type before each text and a description code after it |

**Select types:** `00`, `06`, `07`, `08` list; `01` on/off; `02` number (minimum, maximum and interval of 2 bytes each, decimals, unit); `03`, `04`, `32` slider (signed minimum, maximum, interval); `05` up/down; `10` equaliser (bands, levels); `12` high/medium/low; `20` action; `21`, `31` text to show; `22` list with a caution.

### Values

| | Sound | System |
| --- | --- | --- |
| Ask | `91 type [control] item option` | `F2 type [control] item` |
| Reply | `92 type [control] item option … enable vtype length value` | `F3 type [control] item description enable vtype length value` |
| Set | `93 type [control] item vtype length value` | `F4 type [control] item vtype length value` |
| Changed | `94 type [control] count (item, enable)…` | `F5 type [control] count (item, enable)…` |

- Enable is `00` when the setting can be used.
- For a list, the item in a reply or a set is the **option**, with value type `00` and no value.
- "Changed" has no values. Ask again for each item it names.
- Volume, subwoofer, rear and mute are shorter: `91 type`, `92 type value`, `94 type value`. Set is `93 type 02 value`, or `00 00` for down and `01 00` for up. Mute is `93 03 direct? on?`.
- Equaliser: asking with option `01` adds `count, (band, frequency (2))…` to the reply. The value is `(band, level)…` for all bands, value type `10`. **Levels count from 1**, so the middle of 11 levels is 6.

### Source and battery

Select a source with `30 00 01 code 00`, plus `number 00` from version `5000`. The device answers `31 code [number zone]` when it has switched, and sends the same when the source changes by itself. `35 00` asks, `36` replies. An HT-MT300 drops the Bluetooth link a few seconds after it leaves its Bluetooth input.

`66` asks for the battery. `67` and `68` are `kind, …, level %, charging`. Kind `01` holds two such blocks of ten bytes, for a pair of speakers.

## MC1

Byte 0 is the message and byte 1 the function. The host asks for everything, and a reply is the query plus one.

### Opening a session

`00 00` protocol version; `02 00` what the device wants to know about the host; `04 00` to `04 03` model, firmware, name, colour; `06 00` the list of functions; then `08 00` with the time and `08 01` with the language if asked for.

### Functions

| Function | Messages |
| --- | --- |
| `D0`, `D1`, `D2` volume, subwoofer, rear | `D0` range → `D1 fn min max`; `D6` ask, `D7` reply, `D8` set, `D9` changed |
| `D3`, `D4`, `D5` the same by steps | `D8 fn 00` up, `D8 fn 01` down |
| `D6`, `D7` mute | `D8 D6 on?`; `D8 D7` switches over |
| `20` source | `20 20` list; `26` ask, `27` reply, `28` set, `29` changed |
| `C0`, `C1` turn off, restart | `C8 fn` |
| `C2` battery | `C2 C2` → `C3 C2 level charging connecting` |
| `30` settings | below |

### Settings

`30 30` returns `31 30 length (2)` and a ZIP archive with `settings_tree.json`. Each node has `id`, `type`, `txt` (`r:` and the text, or `e:` and a text ID), `get`, `set` and children in `c`. Children are shown in ID order.

| Type | Function | Value |
| --- | --- | --- |
| `b` on/off | `32` | **`00` on, `01` off** |
| `es`, `ei`, `ef` list of texts, integers, floats | `33`, `34`, `35` | index |
| `ri`, `rf` integer or float range | `36`, `37` | 4 bytes |
| `s` text | `31` | text type, text |
| `xc` action | `39` | none |

`32 fn id` asks for a status: `text type, name, available (00 = yes), question first?, …` followed by the range or the choices. `36`, `37`, `38` and `39` ask for, return, set and announce the value.

## What OpenSSC leaves out

Playback buttons (the key codes could not be confirmed), browsing music on USB and CD, tuner presets, Wi-Fi and network set-up, firmware updates, the party plug-ins (Fiestable and DJ control), clock and time-zone editing, and the buttons on wireless surround speakers.
