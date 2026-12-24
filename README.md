# OpenSSC

Change the settings of your Sony headphones, earbuds and speakers from a Windows or Linux PC: noise cancelling, equaliser, buttons, lights and more. OpenSSC talks to them over Bluetooth, the way Sony's Sound Connect app does on a phone.

![The page of a pair of headphones, with the equaliser and a tab for each group of settings](docs/images/openssc.png)

> OpenSSC is an independent project. It is not made by, endorsed by or affiliated with Sony.

## Install

Download the file for your system from the [latest release](https://github.com/ChipKemono/OpenSSC/releases/latest).

| System | File |
| --- | --- |
| Windows 10 (version 2004 or later) or 11 | `…-windows-x64-setup.exe`, or the `.zip` to run without installing |
| Fedora | `…-linux-x64.rpm`: `sudo dnf install ./OpenSSC-*.rpm` |
| Debian or Ubuntu | `…-linux-x64.deb`: `sudo apt install ./OpenSSC-*.deb` |
| Other Linux | `…-linux-x64.tar.gz`: unpack it and run `OpenSSC`. Needs BlueZ 5, and X11 or XWayland. |

The Windows files aren't signed, so SmartScreen may warn you. Choose **More info › Run anyway**.

## Use

1. Pair your device in the system's Bluetooth settings. It then appears in OpenSSC.
2. Connect it, and change what you like. You see only the settings your device reports.

- **Closing the window** keeps OpenSSC running in the notification area or system tray. Quit from its menu there.
- **Notices** tell you when a device connects, runs low, or changes mode with its own buttons: as flyouts on Windows, as desktop notifications on Linux. Turn them off in **Settings**.
- **One app at a time.** A device accepts one settings app. If Sound Connect on your phone takes over, OpenSSC reconnects when it can.
- **Experimental** marks settings that haven't been confirmed on real hardware.

## Supported devices

- Headphones, earbuds and speakers that work with **Sony Sound Connect**, such as the WH-1000X, WF-1000X, LinkBuds and ULT series.
- Older soundbars, speakers and audio systems that used **Sony Music Center** (SongPal). This part is experimental.

Tried on real hardware: **WH-1000XM4**, **ULT FIELD 7** and **HT-MT300**. [All models and settings](docs/DEVICES.md)

## Something not working?

[Open an issue](https://github.com/ChipKemono/OpenSSC/issues) with your model and the log (**Settings › Diagnostics › Open log folder**). Reports about models that aren't in the tried list are welcome too, also when everything works.

The log contains the messages exchanged with your devices, which can include their names and Bluetooth addresses.

## Build it yourself

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```
dotnet run --project src/OpenSSC              # run it
dotnet run --project src/OpenSSC -- --demo    # try it with simulated devices, no Bluetooth needed
dotnet test --solution OpenSSC.sln            # run the tests
```

- [Architecture](docs/ARCHITECTURE.md): how it works, how to add a setting, and how to look at a device's messages
- [Releasing](docs/RELEASING.md): how the packages are made
- [Music Center protocols](docs/MUSIC-CENTRE-PROTOCOL.md): how older devices talk

## License

Copyright (C) 2026 OpenSSC contributors. Free software under the [GNU General Public License](LICENSE), version 3 or later, with no warranty.

Sony, WH-1000X, WF-1000X, LinkBuds, ULT, INZONE, DSEE, STAMINA and Speak-to-Chat are trademarks of Sony Group Corporation. Other names are trademarks of their owners.
