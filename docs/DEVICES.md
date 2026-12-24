# Devices and settings

Tried on real hardware: **WH-1000XM4**, **ULT FIELD 7** (firmware 3000) and **HT-MT300** (partly, see [below](#music-center-devices)). Everything else follows the protocol, but nobody has confirmed it yet.

## Settings

A device lists the features it has, and OpenSSC builds the page from that list.

| Tab | Controls (shown when the device supports them) |
| --- | --- |
| Sound | Equaliser presets and bands (5, 6 or 10 bands, or whatever the device describes), sound mode / ULT mode, custom equaliser, bass level, high-power bass, DSEE upscaling (named for the model: DSEE, DSEE HX, DSEE Extreme), spatial sound, sound-field optimisation, sound-leakage reduction, TV audio clarity and sync, virtual venue and sound position (older models) |
| Noise control | Noise cancelling / ambient sound / off, ambient level, focus on voices, noise-cancelling strength, adapt to surroundings, noise-cancelling optimiser, Speak-to-Chat (sensitivity, voice focus, return time), automatic noise control |
| Controls | Button and touch assignments, volume and media keys, call settings, pause when taken off, automatic playback, voice assistant, wake word, head gestures, automatic volume, vibration, microphone control, ear-tip type |
| Lights & party | Light modes, default light colour, DJ effects with a touch pad |
| Connections | The device's own list of paired phones and PCs (connect, disconnect, unpair, play here), keep sound on the playing device, music hand-over, switch to the playing device, input source (only the inputs the speaker has), multipoint, connection quality (sound vs stability), Classic or LE Audio, LE Audio mode, Bluetooth LE connection |
| Battery & power | Battery per device, earbud and case; automatic power off; battery care; power saving; STAMINA mode / extended battery life; auto standby; connect from standby; touch-panel light; USB-port moisture; turn off; reset |
| System | Voice prompts and language, spoken battery level, power and effect sounds, settings the device describes itself, and an **About this device** panel listing every feature the device reported |

Cards marked **Experimental** follow the published protocol description but haven't been confirmed on hardware yet. A card for a setting appears only after the device has answered with its current value, so you never see a setting the device doesn't report. A few cards for actions, such as turning the device off, have no value to wait for and appear when the device lists the feature.

## Sound Connect devices

Every model on Sony's Sound Connect compatibility list (September 2026):

- **Over-ear:** WH-1000XX, WH-1000XM6, XM5, XM4, XM4C, XM3, XM2; WH-ULT900N (ULT WEAR); WH-XB910N, XB900N, XB700; WH-CH730N, CH720N, CH700N, CH530, CH520; WH-H910N, H900N, H810, H800; MDR-XB950N1, XB950B1; WH-G910N
- **Earbuds:** WF-1000XM6, XM5, XM4, XM3, WF-1000X; LinkBuds S (WF-LS900N), LinkBuds Fit (WF-LS910N), LinkBuds (WF-L900, L900UC), LinkBuds Open (WF-L910), WF-LC900; WF-C710N, C700N, C510, C500; WF-H800; WF-SP900, SP800N, SP700N; INZONE Buds (WF-G700N)
- **Neckbands:** WI-1000XM2, WI-1000X, WI-C600N, WI-C100, WI-H700, WI-SP600N
- **Speakers:** SRS-LS1, SRS-NS7, HT-AN7; SRS-ULT10, ULT30, ULT50, ULT70 (ULT FIELD 7), ULT500, ULT700, ULT900, ULT900AC, ULT1000, ULT3000

## Music Center devices

OpenSSC also speaks the two protocols of Sony's older Music Center (SongPal) app, for devices such as the HT-MT300 and other HT- soundbars, SRS-X and SRS-XB speakers, GTK, MHC and CMT audio systems, and car stereos. There is no list of supported models: any paired device that offers one of these services over Bluetooth appears. Its page has what the device itself describes: volume, mute, subwoofer and rear level, input source, sound field, equaliser, system settings, battery, and turn off or restart.

Of these devices only an **HT-MT300** has been tried (protocol version 5.000, one of the two protocols). Its settings load, and sound field, night mode, voice, mute, Sofa Mode, subwoofer volume and input source could be changed. Its Bluetooth connection ends a few seconds after it switches to another input. Everything else here is untested, so all of these cards are marked Experimental. Playback buttons, music browsing, network set-up and firmware updates are not included. The protocols are described in [MUSIC-CENTRE-PROTOCOL.md](MUSIC-CENTRE-PROTOCOL.md).

Some of these devices connect to a service on the PC instead of offering one. When a paired Sony device may need it, OpenSSC offers that service, and it accepts connections only from paired Sony devices in its list.

## Notes from real hardware

Confirmed on a ULT FIELD 7, where public descriptions were incomplete:

- The speaker exposes RFCOMM service `956C7B26-…` and answers the protocol query with an 8-byte (generation 2) reply.
- Capability lists are (ID, byte) pairs, not single IDs.
- The ULT button is the equaliser's sound-effect selector (sub-function `0x30`): `00` off, `02` ULT 1, `03` ULT 2, `04` custom. It cycles 02 → 03 → 00.
- The custom equaliser (sub-function `0x31`) has 7 bands (63 Hz to 16 kHz) and 21 steps, and is only available while Custom is selected.
- The speaker closes the settings channel when another app (such as Sound Connect on a phone) takes it. OpenSSC reconnects automatically, backing off to once a minute.
