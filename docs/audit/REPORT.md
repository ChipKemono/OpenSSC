# Audit report

What the audit of OpenSSC found, what changed, and what still has to be tried. It covers the commits `afd1d08..HEAD` on branch `audit/refactor`.

**In short:** 118 findings, of which 96 are fixed and 12 partly fixed. None is left open; 6 are deferred, 3 need an answer about the protocol, and 1 was rejected. No message to a device was changed; OpenSSC only sends some of them less often, or asks once more where an answer was missing. **None of the changes has been tried with a real device**, and the last part of the work was done on Linux, where the app itself can't run. The [checklist](#checklist) says what to try before a release.

The details are in [FINDINGS.md](FINDINGS.md), the messages and their tests in [PROTOCOLS.md](PROTOCOLS.md), and the code as it was in [ARCHITECTURE.md](ARCHITECTURE.md).

## Before and after

| | Before (`024e633`) | After |
| --- | --- | --- |
| Tests | 110 | 1,805 (1,148 core, 657 app) |
| Lines covered | 70.8 % | 84.8 % |
| Branches covered | 58.0 % | 80.5 % |
| Build with warnings as errors | no analysers | 0 warnings, with the recommended analysers |
| Vulnerable packages | none | none |
| Size of a fresh build of the app | about 570 MB | 90 MB |
| Start-up, idle CPU, memory | in [PROGRESS.md](PROGRESS.md) | **not measured**, needs Windows |

The numbers after the changes come from a Release build on Linux. **3 of the 657 app tests fail there** and should pass on Windows, because they check how Windows locks and replaces files:

- `AppSettingsTests.A_locked_file_is_not_overwritten`
- `AppSettingsTests.Saving_replaces_the_file_instead_of_writing_into_it`
- `FileLogSinkTests.Logging_goes_on_while_the_old_log_cannot_be_replaced`

To run the app tests on Linux at all, the native Skia libraries and stand-ins for two Windows libraries were put next to them, outside the repository. A run on Windows is still needed.

Coverage per project: core 96.3 %, app 90.6 %, Bluetooth 11.3 %. The Bluetooth project is mostly calls to Windows, which the tests can't make. It was reviewed line by line instead.

## What changed for the user

**Connecting**

- OpenSSC gives way when a phone app keeps taking the settings channel. The wait between attempts grows to a minute, and starts at 3 seconds again only after a session has lasted a minute.
- A device that stops answering is let go after two unanswered messages, and connected again.
- One damaged reply costs one setting instead of the connection.
- Bluetooth adapters may be plugged in, removed or switched off while OpenSSC runs. It says what is wrong when there is none.
- Connection problems are explained in words instead of error codes.

**Settings**

- When a device doesn't confirm a change, the card says so and shows what the device really has.
- A slider being moved, or a text being typed, is no longer replaced by a report from the device.
- Repeated presses don't pile up on a slow link.
- The selected tab comes back after a reconnect.

**The app**

- Windows can sign out and shut down while the window is open, and Quit always ends OpenSSC.
- The settings file is replaced in one step. A file that can't be read is kept as `settings.json.bad`.
- The window opens where it was, and no larger than the screen.
- Bluetooth addresses are masked in the log, and the settings page says what is logged.

**Accessibility**

- Every control has a name for screen readers, and everything can be used with the keyboard, including the DJ pad and the Fast Pair pop-up.
- Flyouts follow Windows' contrast themes.

## What changed in the code

- Every delay and time limit takes its time from a `TimeProvider`, so tests run on a manual clock.
- The settings file, the Run key, Fast Pair and the exit can each be tested without Bluetooth and without touching the user's own settings.
- The alerts, codec and upscaling messages have codecs; `DeviceViewModel` no longer reads bytes.
- The two Music Centre sessions share their request, reply and state code.
- Every push to `main` and every pull request is built and tested on Windows, with coverage.

## Found in the last part of the work

| Finding | Effect |
| --- | --- |
| [M07](FINDINGS.md#m07) | A damaged settings tree could use up all memory |
| [M08](FINDINGS.md#m08) | A damaged opening message changed how later messages were built |
| [M09](FINDINGS.md#m09) | A device could stay missing from the list until a restart |
| [M10](FINDINGS.md#m10) | A forgotten Bluetooth LE channel kept the link up |
| [M11](FINDINGS.md#m11) | One hanging device kept the others from being let go at exit |
| [M12](FINDINGS.md#m12) | A dismissed pairing blocked other offers for a while |

M09 and M10 are in code that only runs with Windows and a device. They were found by reading, and the fixes have no tests.

## Checklist

Nothing here has been done yet. Close Sound Connect and Music Center on your phone first, except where they are mentioned.

### On Windows, without a device

- [ ] `dotnet test --solution OpenSSC.sln`: every test passes, also the three above.
- [ ] `tools\Measure-App.ps1` on a Release build: start-up, CPU and memory are no worse than the baseline in [PROGRESS.md](PROGRESS.md).
- [ ] Sign out with the window open. Windows doesn't say that OpenSSC is holding it up.
- [ ] Turn Bluetooth off and on, and unplug a USB adapter if you have one. The message appears and goes away.
- [ ] Turn on a contrast theme and press **Show a test flyout** in the settings. The text is readable.
- [ ] Turn "Start with Windows" on, sign in again, and find OpenSSC in the notification area.
- [ ] Walk through one device page with Tab and with Narrator.

### With any Sound Connect device (used before: ULT FIELD 7)

- [ ] It connects, and every card shows the same values as the phone app.
- [ ] Change one setting on each card, then check it in the phone app.
- [ ] Open the phone app while OpenSSC is connected. OpenSSC says that another app has the channel, and tries less and less often.
- [ ] Turn the device off and on. "Disconnected" and "Connected" each appear once, and the tab you chose is still open.
- [ ] Move a slider while pressing the volume buttons on the device.
- [ ] Quit OpenSSC. The phone app can connect at once.
- [ ] ULT FIELD 7 only: the ULT mode, the custom bands, the lights and the DJ pad.

### With a Tandem device (used before: HT-MT300)

- [ ] It connects, also right after it was turned on.
- [ ] Volume, mute, source and one sound setting work from OpenSSC, and changes on the remote control show up.
- [ ] Switch from Bluetooth to TV and back. If the device goes, OpenSSC notices within about ten seconds, and finds it again afterwards.
- [ ] Leave it connected for ten minutes with the Fast Pair pop-ups turned on. The link stays up.

### Never tried on a device

- [ ] Anything that speaks MC1.
- [ ] A device without a Bluetooth Classic settings service, which uses Bluetooth LE.
- [ ] Two paired devices with the same name.
- [ ] Fast Pair: put a device in pairing mode, compare the number if one is shown, and connect. Then once more, pressing Escape during the pairing.
- [ ] Cards marked "Experimental".

If something fails, the log is in `%LocalAppData%\OpenSSC\logs`.

## Left for you to decide

- **Protocol questions.** [Seven questions](FINDINGS.md#protocol-questions) can only be answered with a device. Each could change what is sent, so the code was left as it was.
- **Deferred:** connecting to devices that are paired over Bluetooth LE only (C15), the type of LE addresses (C16), the check after leaving Bluetooth (C39), asking for the battery each minute while hidden (U39), one shared card control (U52), and translation (U53).
- **Partly fixed:** the largest remainders are that log lines are written on the thread that logs them (U26), and that there are no access keys (U47).
- **Updates:** Avalonia 12.2.2 and xunit.v3 4.0.4 were out during the audit. They were not installed.
- **Old branches:** `audit/fix-shell`, `audit/fix-views`, `audit/tests-mc`, `audit/tests-sc` and `audit/wip` are all merged and can be deleted, along with their work trees.
