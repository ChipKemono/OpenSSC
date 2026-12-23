# Findings

118 findings. Two reviewers read the code; two others then tried to refute every finding, and the severity here is the one after that check. File and line refer to commit `afd1d08`, before any change. C is the core and Bluetooth code, U the app, M what the second pair of reviewers or the work itself turned up.

"Suspected" means that the code shows the fault but whether it happens depends on Windows or a device, which couldn't be tried. No finding was Critical.

| Severity | Fixed | Partly fixed | Deferred | Question | Rejected | Open | Total |
| --- | --- | --- | --- | --- | --- | --- | --- |
| High | 3 | 0 | 0 | 0 | 0 | 0 | 3 |
| Medium | 20 | 1 | 0 | 0 | 0 | 0 | 21 |
| Low | 73 | 11 | 6 | 3 | 1 | 0 | 94 |
| **Total** | 96 | 12 | 6 | 3 | 1 | 0 | 118 |

## Overview

| ID | Severity | Finding | Status | Commit |
| --- | --- | --- | --- | --- |
| [C01](#c01) | High | Reconnect back-off resets on every successful handshake, so OpenSSC fights the phone app every 3 seconds | Fixed | `a399a82` |
| [C03](#c03) | High | One short or unexpected MC1 reply fails the whole connection | Fixed | `9b336c3` |
| [U02](#u02) | High | OpenSSC blocks Windows sign-out and shutdown once its window has been opened | Fixed | `7ac4c27` |
| [C02](#c02) | Medium | A link that stops answering is never treated as dead | Fixed | `a386a20` |
| [C04](#c04) | Medium | Bluetooth adapter is checked only once at start | Fixed | `a3a0218` |
| [C05](#c05) | Medium | GattTransport.ConnectAsync leaks the GattSession and GattDeviceService | Fixed | `a399a82` |
| [C06](#c06) | Medium | Raw exception text is shown to the user | Fixed | `a399a82` |
| [C08](#c08) | Medium | A missed table 2 capability list hides features until the next connection | Fixed | `8f83f91`, `a386a20` |
| [C09](#c09) | Medium | Tandem and MC1 session state is shared between threads without synchronisation | Fixed | `dc1edca` |
| [C10](#c10) | Medium | A Tandem re-introduction at the wrong moment causes a 30 s stall or is missed | Fixed | `dc1edca` |
| [C11](#c11) | Medium | A permanent 'no control service' failure is retried forever | Fixed | `a399a82` |
| [C12](#c12) | Medium | SDP lookup errors are reported as 'service not found' | Fixed | `a399a82` |
| [C13](#c13) | Medium (suspected) | LE link events can bypass the reconnect back-off | Fixed | `a399a82` |
| [C20](#c20) | Medium (suspected) | The Music Centre service is not offered again after a failed start | Fixed | `a3a0218` |
| [U01](#u01) | Medium | A setting the device never acknowledged stays on screen as if it had been applied | Fixed | `273d041`, `53b5624` |
| [U03](#u03) | Medium | Controls have no accessible names | Fixed | `7d2334d`, `48fd28a` |
| [U05](#u05) | Medium | A device notification during a slider drag throws away the user's edit | Fixed | `273d041` |
| [U16](#u16) | Medium | Raw .NET and Windows error text is shown to the user | Fixed | `a399a82` |
| [U18](#u18) | Medium | Equaliser bands are cut off at the minimum window width | Fixed | `467d59a` |
| [U19](#u19) | Medium | Tests don't cover settings, start-up, exit, dialogs, pop-ups or failed writes | Partly fixed |  |
| [U20](#u20) | Medium (suspected) | "Disconnected" flyout is missed when the control channel closes before the Bluetooth link | Fixed | `6daaba9` |
| [M01](#m01) | Medium | A channel the device opens is ignored until the lookups have ended | Fixed | `a399a82` |
| [M04](#m04) | Medium | A session waited out every time limit in turn when the device had stopped answering during set-up | Fixed | `8f83f91` |
| [M05](#m05) | Medium | Each build output held 535 MB of other platforms' native files and debug symbols | Fixed | `555cf56` |
| [C07](#c07) | Low | Pending requests are not completed when the channel closes | Fixed | `9b336c3`, `8f83f91` |
| [C14](#c14) | Low (suspected) | One 20 s limit covers SDP, GATT and the wait for an incoming channel | Partly fixed | `a399a82` |
| [C15](#c15) | Low (suspected) | LE-only devices are never connected | Deferred | `480aacc` |
| [C16](#c16) | Low (suspected) | GATT is opened by address without the address type | Deferred |  |
| [C17](#c17) | Low | Two devices with the same name are merged | Fixed | `a3a0218` |
| [C18](#c18) | Low | Paired-device events can run out of order, Dispose races with them, and a stopped watcher is not restarted | Partly fixed | `a3a0218` |
| [C19](#c19) | Low | A device Windows does not hand over is skipped silently and for good | Fixed | `a3a0218` |
| [C21](#c21) | Low | Pairing accepts a number comparison without showing it | Fixed | `44c8ca8` |
| [C22](#c22) | Low | Fast Pair scanner logs other people's devices and its set grows without limit | Fixed | `44c8ca8` |
| [C23](#c23) | Low (suspected) | Fast Pair scanner restarts every 10 s while the radio is off | Fixed | `44c8ca8` |
| [C24](#c24) | Low | Payloads and addresses are logged even when traffic logging is off | Fixed | `588e267` |
| [C25](#c25) | Low (suspected) | Transport writes have no time limit | Fixed | `a386a20` |
| [C26](#c26) | Low (suspected) | A quick reconnect can be lost while the old channel is closing | Fixed | `a399a82` |
| [C27](#c27) | Low | The classic device search continues after Fast Pair is paused | Fixed | `44c8ca8` |
| [C28](#c28) | Low (suspected) | A late acknowledgement can be credited to the next frame | Partly fixed | `a386a20` |
| [C29](#c29) | Low | The frame decoder has no size limit | Fixed | `8f83f91` |
| [C30](#c30) | Low | Adding a protocol means editing many unrelated files | Rejected |  |
| [C31](#c31) | Low | Some short messages are not caught by the 'too short' guard | Fixed | `9b336c3` |
| [C32](#c32) | Low | Cancellation is turned into 'no answer' | Fixed | `8f83f91` |
| [C33](#c33) | Low | Timeout timers keep running after the answer arrived | Fixed | `8f83f91` |
| [C34](#c34) | Low | Model matching by substring picks the wrong model for longer names | Fixed | `998395e` |
| [C35](#c35) | Low | Replaced LE twin keeps its event handler and its ID mapping | Fixed | `a3a0218` |
| [C36](#c36) | Low | RFCOMM service objects are never disposed and the paging comment is wrong | Partly fixed | `a399a82` |
| [C37](#c37) | Low | A waiting incoming channel can already be closed | Partly fixed | `a399a82` |
| [C38](#c38) | Low (suspected) | GATT write size is not limited to the negotiated MTU | Question |  |
| [C39](#c39) | Low (suspected) | The 'still there' check also counts time spent waiting to send | Deferred |  |
| [C40](#c40) | Low | Tandem number values are not checked against the item's range | Fixed | `dc1edca` |
| [C41](#c41) | Low (suspected) | Commands that must not repeat are resent like settings | Partly fixed | `dc1edca` |
| [C42](#c42) | Low | Change messages start untracked, unmerged query tasks | Fixed | `dc1edca`, `aa89da0` |
| [C43](#c43) | Low | Malformed frames are counted but never logged | Fixed | `8f83f91` |
| [C44](#c44) | Low | Exceptions are logged without stack trace, and trace strings are always built | Fixed | `588e267` |
| [C45](#c45) | Low | Old attempt is not cancelled, and background connection tasks have no error handler | Fixed | `a399a82` |
| [C46](#c46) | Low | Session State can become Operational after the link closed, and only tests read it | Fixed | `dc1edca`, `998395e` |
| [C47](#c47) | Low | Key presets 0x42 to 0x44 get the LE Audio note twice | Fixed | `dc1edca` |
| [C48](#c48) | Low | Unused members | Fixed | `998395e` |
| [C49](#c49) | Low | Comments and documentation that do not match the code | Fixed | `998395e`, `7a1cbc4` |
| [C50](#c50) | Low | TandemSession does too much and shares copied code with Mc1Session | Partly fixed | `dc1edca`, `480aacc` |
| [C51](#c51) | Low | Probe tool does not handle a missing device or bad arguments | Fixed | `998395e` |
| [C52](#c52) | Low | The simulated device does not check host acknowledgements | Fixed | `7c8ee64` |
| [U04](#u04) | Low | Settings file is written in place, and a damaged file is silently reset and then overwritten | Fixed | `7023b68` |
| [U06](#u06) | Low | Two quick changes to settings that share one message undo each other | Question |  |
| [U07](#u07) | Low | Buttons the device reports as unavailable can look enabled | Fixed | `273d041` |
| [U08](#u08) | Low | Start-up queries enumerate the live card list across awaits, and a failure skips the rest of the set-up | Fixed | `6daaba9` |
| [U09](#u09) | Low | Closing the window with a dialog open blocks every later device question | Fixed | `6bdcafe` |
| [U10](#u10) | Low (suspected) | Exit can get stuck with no way to retry | Fixed | `fea65c6` |
| [U11](#u11) | Low | Demo mode shares the "show window" signal with the real app | Fixed | `6934524` |
| [U12](#u12) | Low | Demo mode can change the real start-up entry and writes to the real log | Fixed | `6934524` |
| [U13](#u13) | Low | "Start with Windows" fails silently and doesn't notice a stale path | Fixed | `bdc2d16` |
| [U14](#u14) | Low | A new Fast Pair offer can be hidden by the previous one's closing animation | Fixed | `44c8ca8` |
| [U15](#u15) | Low | Nothing warns the user before they disconnect or unpair this PC | Fixed | `6bdcafe` |
| [U17](#u17) | Low | The DJ effect pad only works with a mouse or touch | Fixed | `032bd92` |
| [U21](#u21) | Low | Every automatic reconnect shows another "Connected" flyout | Fixed | `6daaba9` |
| [U22](#u22) | Low | Flyouts don't say which device they are about | Fixed | `6daaba9` |
| [U23](#u23) | Low | "Bluetooth is off" is also shown when the PC has no adapter or its state can't be read | Fixed | `a3a0218` |
| [U24](#u24) | Low | A running Fast Pair search ignores pause and the user's setting | Fixed | `44c8ca8` |
| [U25](#u25) | Low | Settings missing from the file are read as Off instead of the default On | Fixed | `7023b68` |
| [U26](#u26) | Low | Each log line does blocking file work on the caller's thread, and a failed rotation stops logging | Partly fixed | `66d6d21` |
| [U27](#u27) | Low | Alert dialogs stay open after the device has gone | Fixed | `6bdcafe` |
| [U28](#u28) | Low | Unknown device questions are shown with internal codes | Fixed | `6bdcafe` |
| [U29](#u29) | Low | No CI, and analysers and warnings-as-errors are off | Fixed | `2383328`, `6c1febb` |
| [U30](#u30) | Low | Window size and position aren't remembered | Fixed | `b4a96ef`, `9dbe1eb` |
| [U31](#u31) | Low | Selected tab is lost after every reconnect | Fixed | `6daaba9` |
| [U32](#u32) | Low | Equaliser controls can be used while the equaliser is unavailable | Fixed | `65509b6` |
| [U33](#u33) | Low | A new Fast Pair offer replaces one that is still pairing | Fixed | `44c8ca8` |
| [U34](#u34) | Low | "Couldn't pair" message can disappear immediately | Fixed | `44c8ca8` |
| [U35](#u35) | Low | Pairing accepts a PIN comparison without showing it to the user | Fixed | `44c8ca8` |
| [U36](#u36) | Low | Fast Pair pop-up can't be reached by keyboard and closes after 20 seconds | Fixed | `572468d` |
| [U37](#u37) | Low | No handling for exceptions on the UI thread, and "Open log folder" can throw | Fixed | `91fe354` |
| [U38](#u38) | Low | Rapid clicks queue an unlimited number of writes | Fixed | `53b5624` |
| [U39](#u39) | Low (suspected) | Hidden app keeps asking every device for its battery level each minute | Deferred |  |
| [U40](#u40) | Low | Session tokens and event handlers aren't cleaned up | Fixed | `6daaba9` |
| [U41](#u41) | Low | Primary battery level isn't cleared when both earbuds report unknown | Fixed | `6daaba9` |
| [U42](#u42) | Low (suspected) | DeviceRegistry start-up errors are discarded | Fixed | `a3a0218` |
| [U43](#u43) | Low | DJ effect text tells the user to drag, but dragging is ignored on purpose | Fixed | `f5290c4` |
| [U44](#u44) | Low | Inconsistent or vague labels | Fixed | `53b5624` |
| [U45](#u45) | Low (suspected) | General setting list always offers at least four choices | Question |  |
| [U46](#u46) | Low | The log records device names, addresses and all traffic by default, and the app doesn't say so | Fixed | `588e267`, `53b5624` |
| [U47](#u47) | Low | No access keys, shortcuts or expected Enter/Escape behaviour | Partly fixed | `53b5624` |
| [U48](#u48) | Low | Flyout colours are fixed and ignore high contrast themes | Fixed | `5911219` |
| [U49](#u49) | Low | DeviceViewModel has too many responsibilities, including reading and building protocol bytes | Fixed | `d6ea52d` |
| [U50](#u50) | Low | Adding a card means editing several lists that must agree | Partly fixed | `273d041` |
| [U51](#u51) | Low | Services are created or called statically, so parts of the UI can't be tested | Partly fixed | `44c8ca8`, `2ebd852` |
| [U52](#u52) | Low | Card header markup is copied across the views, and the badge is explained only by a tooltip | Deferred |  |
| [U53](#u53) | Low | All user-visible text is hard-coded in English | Deferred | `480aacc` |
| [U54](#u54) | Low | Documentation disagrees about Music Centre hardware testing and when cards appear | Fixed | `7a1cbc4` |
| [M02](#m02) | Low | Fast Pair scanning runs while a Music Centre session is being set up or retried | Fixed | `6daaba9` |
| [M03](#m03) | Low | The device page opens on the Connections tab instead of the first | Fixed | `6daaba9` |
| [M06](#m06) | Low | A question the device asks at the end of set-up was never answered | Fixed | `b2c6166` |
| [M07](#m07) | Low | Items of a Tandem settings tree that list each other are built again for every path | Fixed | `aa89da0` |
| [M08](#m08) | Low | An opening message that is cut short still changes the protocol version | Fixed | `aa89da0` |
| [M09](#m09) | Low (suspected) | A device isn't listed when Windows can't open its Bluetooth LE side | Fixed | `3343952` |
| [M10](#m10) | Low (suspected) | A Bluetooth LE channel that opens as the attempt runs out of time is never closed | Fixed | `3343952` |
| [M11](#m11) | Low | A device that hangs while OpenSSC exits takes up the time for the others | Fixed | `3343952` |
| [M12](#m12) | Low | A pairing waits for an answer about its number after the pop-up was dismissed | Fixed | `3343952` |

## Details

### High

<a id="c01"></a>
**C01. Reconnect back-off resets on every successful handshake, so OpenSSC fights the phone app every 3 seconds**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:163`

- Problem: _reconnectAttempt is set to 0 as soon as the session is operational. If another app then takes the channel, OnSessionClosed calls ScheduleReconnect (lines 231-241), which always picks the first delay (3 s) because the counter was just reset. README.md:117 and docs/ARCHITECTURE.md:27 both promise back-off.
- Effect: While Sound Connect or Music Center is open on a phone, OpenSSC reopens the channel every few seconds without limit. The two apps can keep disconnecting each other and the page flips between Connected, Failed and Connecting.
- Proposed: Reset the counter when a session has lasted a set time, in RetryNowAsync, and in DisconnectAsync when the Bluetooth link really dropped (today DisconnectAsync does not reset it, so an old 60 s step survives a reconnect). Do not reset it on every ConnectionChanged event: MusicCentreListener arrivals and LE twin events raise the same event (PairedSonyDevice.cs:46, 90, 156) and would undo the back-off.
- **Fixed** in `a399a82`. The delay starts again at 3 seconds only after a session has lasted a minute, after "Try again" or after a new Bluetooth connection.

<a id="c03"></a>
**C03. One short or unexpected MC1 reply fails the whole connection**  
`src/OpenSSC.Core/MusicCentre/Mc1/Mc1Session.cs:198`

- Problem: Describe(setting, status) parses with PayloadCursor, which throws IndexOutOfRangeException on a short payload. Nothing catches it in the set-up path, so it leaves InitializeAsync. The same applies at line 52 (UInt32 read from a protocol reply accepted at length 2 or more) and at lines 85 and 100. The read-loop path has a guard, the set-up path does not.
- Effect: A device that answers one setting in an unexpected shape cannot be used at all. DeviceConnection 152-158 shows 'The device didn't respond to OpenSSC.', which is wrong, and retries forever with the same result.
- Proposed: Wrap only the Describe call per setting and the optional identity/host-info parsing in a catch for IndexOutOfRangeException: log the message ID and leave that item out. Turn a short protocol reply at line 52 into a SessionException with a clear text. No bytes sent change.
- **Fixed** in `9b336c3`. A reply that can't be read is logged and only that item is left out.

<a id="u02"></a>
**U02. OpenSSC blocks Windows sign-out and shutdown once its window has been opened**  
`src/OpenSSC/App.axaml.cs:106`

- Problem: The Closing handler (106-112) sets e.Cancel = true for every close unless _exiting is set, without looking at e.CloseReason. I read the IL of the installed Avalonia 12.1.6 assemblies: WM_QUERYENDSESSION raises ShutdownRequested, ClassicDesktopStyleApplicationLifetime.DoShutdown calls CloseCore on every tracked window, and if any window is left it sets Cancel, so WndProc returns 0. Hide() doesn't raise the closed event, so a main window hidden in the notification area still counts. Not reproduced by running the app.
- Effect: Returning 0 to WM_QUERYENDSESSION tells Windows that the app refuses to end the session, so the user gets the "this app is preventing shutdown" screen. ExitAsync is not run either. DoShutdown also closes the other windows (flyout, Fast Pair pop-up) before the cancel, so if the user stays signed in, later flyouts try to show a window that is already closed.
- Proposed: Cancel and hide only when e.CloseReason is WindowClosing. ExitAsync is unaffected because _exiting is already set. Keep any clean-up in ShutdownRequested short, or leave it out, since process exit drops the channels. Also recreate a flyout or pop-up window that has been closed.
- **Fixed** in `7ac4c27`. Only the user's own close button hides the window. Not tried with a real sign-out.

### Medium

<a id="c02"></a>
**C02. A link that stops answering is never treated as dead**  
`src/OpenSSC.Core/Link/FrameLink.cs:119`

- Problem: After the last unanswered attempt SendAsync only returns false and leaves the link open. Callers do not act on it: DeviceViewModel ignores the result, TandemSession 86-101 ignores its set-up sends, and Mc1Session 187-202 leaves the setting out and moves on after about 12 s per setting. DeviceSession can become operational with nothing answered. There is no overall set-up deadline and no suspend/resume handling anywhere in src.
- Effect: After a stall, sleep or loss of range the page stays Connected with controls that do nothing until Windows reports a disconnect. An MC1 set-up can sit in Connecting for minutes. How quickly Windows reports the loss was not verified.
- Proposed: Do not close on the first given-up frame. DeviceSession.cs:53-57 relies on the link staying open so the protocol query can be asked a second time ('the first frame after opening is sometimes ignored'). Close after two or more consecutive given-up frames with nothing received in between, set a CloseReason, and leave the MC1 settings loop when IsOpen is false. A set-up deadline in DeviceConnection is a reasonable addition; it must exceed the 30 s Tandem description timeout.
- **Fixed** in `a386a20`. Two messages in a row without an acknowledgement close the link, and OpenSSC connects again.

<a id="c04"></a>
**C04. Bluetooth adapter is checked only once at start**  
`src/OpenSSC.Bluetooth/Discovery/BluetoothAdapterMonitor.cs:27`

- Problem: If GetDefaultAsync returns null the method returns and never looks again. A replaced adapter keeps the subscription on the old Radio. A null result from GetRadioAsync is treated as 'radio off'. A state change between reading State (34) and subscribing (35), or before DeviceRegistry subscribes to Changed, is lost.
- Effect: Plugging in a dongle after start leaves the 'Bluetooth is off' warning up until the app is restarted, and the state can stay wrong after an adapter change.
- Proposed: A DeviceWatcher on BluetoothAdapter.GetDeviceSelector() that re-runs the existing StartAsync logic on Added/Removed is enough. Re-read the state after subscribing and raise Changed. Show the banner only when the radio is known to be off or there is no adapter, with a separate text for 'no adapter'.
- **Fixed** in `a3a0218`. OpenSSC follows adapters that appear, disappear or are switched on or off, and says so when there is none. Reading this PC's adapter was checked; unplugging one was not.

<a id="c05"></a>
**C05. GattTransport.ConnectAsync leaks the GattSession and GattDeviceService**  
`src/OpenSSC.Bluetooth/Transports/GattTransport.cs:101`

- Problem: The catch block disposes only the BluetoothLEDevice. The GattSession has MaintainConnection = true and is not disposed when a later step throws or is cancelled: missing characteristic, MTU error, or a CCCD write that throws after the transport was built at line 89, which also leaves its handlers attached. The GattDeviceService (59) and the other enumerated services are never disposed, even on success.
- Effect: Every failed attempt leaves a session and service object alive until garbage collection. With automatic retries they add up and may hold the LE link or the service open; that Windows side effect was not verified.
- Proposed: Own service and session in the transport and dispose both. When the CCCD write itself failed, detach the handlers and dispose the objects without DisposeAsync's extra 'notifications off' write, so the failure path sends nothing new to the device.
- **Fixed** in `a399a82`. A failed attempt releases its session and service. Not run on hardware.

<a id="c06"></a>
**C06. Raw exception text is shown to the user**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:139`

- Problem: Fail(lastError?.Message ...) passes any exception text to ErrorMessage, which DeviceHeaderView.axaml:58 shows. The 20 s open timeout does not match the 'when (ct.IsCancellationRequested)' filter at 121, so it lands in the general catch.
- Effect: Users see 'A task was canceled. Retrying automatically.' or a Windows HRESULT text instead of what went wrong and what to do.
- Proposed: Map in one small function in DeviceConnection: OperationCanceledException to 'took too long to answer', and let the Bluetooth layer throw exceptions with written messages for known cases (see #11). Use a generic sentence for everything else and log the exception type and HRESULT.
- **Fixed** in `a399a82`. Problems are explained in words; the exception text goes to the log.

<a id="c08"></a>
**C08. A missed table 2 capability list hides features until the next connection**  
`src/OpenSSC.Core/Sessions/DeviceSession.cs:81`

- Problem: When table 1 answers and table 2 times out, the capability set is still marked as known. FeatureContext.Supports then returns false for every table 2 feature. There is no retry and no log line for this case.
- Effect: One lost reply makes lighting, paired hosts, voice prompts and input selection disappear with no explanation until the device reconnects.
- Proposed: Repeat the same table 2 query once, as already done for the protocol query, and log a warning if it stays unanswered. Tracking 'known' per table would then probe every table 2 feature on real devices, which is a bigger behaviour change than needed.
- **Fixed** in `8f83f91`, `a386a20`. The second list is asked for twice. If it still doesn't come, the log says which features stay hidden.

<a id="c09"></a>
**C09. Tandem and MC1 session state is shared between threads without synchronisation**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:187`

- Problem: _items is cleared and refilled on the set-up/restart task while the read loop enumerates it (FindItem 530-531) and the UI thread reads it (QueryFor 233, WriteAsync 257). The description tree is still changed by the read loop while BuildItems walks it when the description timed out (99). _sources, _version and _operational are also unguarded. In MC1, _settings and _editors are written at Mc1Session.cs:189, 199 and 427 while the read loop reads them (425, 446). The 'one at a time' statement in MusicCentreSession.cs:17 is not true for these paths.
- Effect: A device message during set-up or a restart can cause 'Collection was modified', a lost update or a damaged dictionary, seen as a random failed set-up or a control that stops updating.
- Proposed: Build a new Dictionary in ApplyDescription and assign it to a volatile field; do the same for the MC1 maps. In DescribeOnceAsync take _description out and put a fresh one in its place before building items. No extra lock is needed.
- **Fixed** in `dc1edca`. A lock guards the state that both threads use, and views get copies.

<a id="c10"></a>
**C10. A Tandem re-introduction at the wrong moment causes a 30 s stall or is missed**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:94`

- Problem: _described is read only after the requests were sent. If a new introduction replaced it (129) in between, the wait is on a new signal that may never be completed. Separately, an introduction that arrives between the _introductions check (78) and _operational = true (65/144) sees _operational == false (133), so no new set-up starts.
- Effect: Set-up can stall for the full description timeout, or the session can go on with a description the device has already replaced.
- Proposed: Capture the signal together with _introductions before the first send, and set _operational under the same lock that OnIntroduction uses. Capturing early makes the 'complete because it restarted' case more common, so return from DescribeOnceAsync before ApplyDescription when _introductions changed. Whether 0F 00 should also be skipped then is a protocol question to check against a capture, not something to change blindly.
- **Fixed** in `dc1edca`. An introduction that arrives during set-up is noticed, and set-up starts again.

<a id="c11"></a>
**C11. A permanent 'no control service' failure is retried forever**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:125`

- Problem: ControlServiceNotFoundException is handled like a passing failure. Each round makes 4 attempts, each with cached and uncached lookups for every known service, a GATT attempt and up to 6 s of waiting for an incoming channel, and rounds repeat every 60 s.
- Effect: Any paired device that matches by name but has no supported service causes constant Bluetooth traffic and log lines, and the page keeps saying it is retrying.
- Proposed: Fix #11 first, otherwise a passing SDP error becomes a permanent stop. Then stop the automatic rounds after one round that really found no service. Do not call it permanent in the text for devices with a listener: they may still open the channel themselves, and that arrival already raises ConnectionChanged and starts a new attempt from Failed.
- **Fixed** in `a399a82`. A device without a control service is tried twice, then only after "Try again", a new connection or an incoming channel.

<a id="c12"></a>
**C12. SDP lookup errors are reported as 'service not found'**  
`src/OpenSSC.Bluetooth/Transports/RfcommTransport.cs:95`

- Problem: Only BluetoothError.Success is used. Any other result.Error (radio off, not connected, disabled by user or policy, consent required) is ignored, the method returns null and the caller raises ControlServiceNotFoundException.
- Effect: The user gets the wrong reason, the real error is not logged, and an unnecessary GATT attempt follows.
- Proposed: Remember the last non-Success error of the uncached pass. If no lookup in that pass succeeded, throw an ordinary exception (not ControlServiceNotFoundException) that names the error, so the GATT fallback is skipped and the retry logic treats it as passing.
- **Fixed** in `a399a82`. A failed lookup is reported as such and tried again.

<a id="c13"></a>
**C13. LE link events can bypass the reconnect back-off** (suspected)  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs:156`

- Problem: The status handler is also attached to the LE twin (90) and always raises ConnectionChanged, even when the combined IsConnected value did not change. DeviceConnection 257-263 then connects at once if the state is Failed or Disconnected.
- Effect: The app's own failed GATT attempt can bring the LE link up and down, and each event can start another attempt without delay. This depends on how Windows raises LE events.
- Proposed: Keep the last reported IsConnected value and raise only on a change. Keep the listener arrival working, since it relies on this event to leave Failed early; give it its own event or a flag.
- **Fixed** in `a399a82`. Only a real change of the connection starts a new attempt. A channel opened by the device has its own event.

<a id="c20"></a>
**C20. The Music Centre service is not offered again after a failed start** (suspected)  
`src/OpenSSC.Bluetooth/Transports/MusicCentreListener.cs:93`

- Problem: StartAsync runs only from Accept, which is called only when a PairedSonyDevice is created. A failure is logged and nothing tries again, and nothing checks whether advertising stopped later. The service is also not withdrawn after the last Forget.
- Effect: If Bluetooth is off at start, or is switched off and on, devices that open the channel themselves cannot connect until the app restarts. It is an assumption that creating the service fails with the radio off.
- Proposed: Handle AdvertisementStatusChanged, clear _provider/_listener when advertising stops, and call StartAsync again when BluetoothAdapterMonitor reports the radio on and _accepted is not empty.
- **Fixed** in `a3a0218`. The service is offered again when the adapter comes back.

<a id="u01"></a>
**U01. A setting the device never acknowledged stays on screen as if it had been applied**  
`src/OpenSSC/ViewModels/Features/FeatureViewModel.cs:86`

- Problem: Send() (86-90) is fire-and-forget, and SendAndLogAsync (98-103) only writes Log.Warn when the device doesn't acknowledge. Almost every Sound Connect card uses it: toggles and lists (Generic/GenericSettingViewModel.cs:102-105), power actions including factory reset (Power/PowerActionsViewModel.cs:47,56,66), lighting, equaliser and noise control. Nothing restores the last reported value or tells the user. The Music Centre path (MusicCentre/DeviceControlViewModel.cs:170-181) does roll back, but silently.
- Effect: When a write is lost, the switch shows On while the device is still Off, and a factory reset or power-off that did nothing looks like it worked. This contradicts docs/ARCHITECTURE.md:56, which says the screen always shows what the device reports.
- Proposed: If the session is still open, re-send the card's own InitialQueries (the pattern already used at DeviceViewModel.cs:422-425) and show a short message on the card. Exempt power-off and factory reset when the session closes, because the device may switch off before acknowledging.
- **Fixed** in `273d041`, `53b5624`. The card says that the device didn't confirm the change and reads the setting again. So do the cards of Music Centre devices.

<a id="u03"></a>
**U03. Controls have no accessible names**  
`src/OpenSSC/Views/MainWindow.axaml:50`

- Problem: There is no AutomationProperties use in any .axaml or .cs file. Affected: glyph-only buttons (Views/Features/PlaybackView.axaml:13-21,29-31; Flyouts/NearbyDevicePopup.axaml:50-54; the minus/plus buttons in Views/Features/DeviceControlEditorView.axaml:26-27); toggles, sliders and combo boxes placed in card footers (Views/SettingsView.axaml:23,28,33,45,56,70; ToggleSettingView.axaml:12; ChoiceSettingView.axaml:12; BassLevelView.axaml:12; CallSettingsView.axaml:16,26; NoiseControlView.axaml:34,43,54,63,65; EqBandsView.axaml:16); and the repeated Connect/Unpair buttons in PairedHostsView.axaml:32-38, which don't name the host. Avalonia's ContentControlAutomationPeer.GetNameCore (read from the 12.1.6 IL) falls back to Content.ToString() for templated items, which for the device list is the class name OpenSSC.ViewModels.DeviceViewModel, and for noise-mode tiles the record's ToString().
- Effect: A screen reader user hears unnamed switches and sliders, private-use icon characters for buttons, and class names for devices, so the app is close to unusable without sight.
- Proposed: Bind AutomationProperties.Name to the existing Title, Name or Label properties in the views, and use an ItemContainer style for the device list and noise tiles. No new abstraction is needed.
- **Fixed** in `7d2334d`, `48fd28a`. Every control has a name, and Tab skips controls that do nothing.

<a id="u05"></a>
**U05. A device notification during a slider drag throws away the user's edit**  
`src/OpenSSC/ViewModels/Features/Controls/PlaybackViewModel.cs:60`

- Problem: Debounced cards apply incoming parameter messages without checking whether a write is pending: PlaybackViewModel.cs:60-67 and 86-93, Controls/CallSettingsViewModel.cs:45-52 and 65-72, Sound/BassLevelViewModel.cs:47-51, Sound/CustomEqViewModel.cs:58-63 and 86-90, Sound/EqualizerViewModel.cs:134 and 167-173, NoiseControl/NoiseControlViewModel.cs:95-104. The delayed write then reads the property, which now holds the device's old value. MusicCentre/DeviceControlViewModel.cs:71 has the right guard (Debouncer.IsPending).
- Effect: If the device reports a value within the 200-300 ms debounce window (for example the echo of the previous step), the slider jumps back and the old value is sent again, so the user's change is lost.
- Proposed: Use the DeviceControlViewModel guard, but still store the incoming message as the last one so the bytes OpenSSC doesn't understand stay current. Skip only the UI value of the field being edited.
- **Fixed** in `273d041`. A report doesn't move a slider that still has a change to send.

<a id="u16"></a>
**U16. Raw .NET and Windows error text is shown to the user**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:224`

- Problem: Fail() receives exception messages (127, 139, 224-226), and Views/DeviceHeaderView.axaml:57-58 shows them unchanged. When the open timeout expires, the text is "A task was canceled. Retrying automatically."
- Effect: The user sees internal wording, partly in the Windows display language, that doesn't say what is wrong or what to do.
- Proposed: Map by exception type or HResult in Fail(), keep the app's own messages as they are, and write the original detail to the log.
- **Fixed** in `a399a82`. As C06.

<a id="u18"></a>
**U18. Equaliser bands are cut off at the minimum window width**  
`src/OpenSSC/Views/Features/EqBandsView.axaml:9`

- Problem: Bands are laid out in a horizontal StackPanel with 64-unit columns and 4-unit gaps (9, 14) and no horizontal scrolling or shrinking. Ten bands need 676 units and seven need 472. By my calculation from MainWindow.axaml:12 and 40 and DevicePageView.axaml:62, about 448 units are left at MinWidth 820.
- Effect: At small window sizes the right-hand bands, and the "Reset to flat" column beside them (EqualizerView.axaml:27-32), can't be seen or reached with the mouse.
- Proposed: Use equal star-sized columns with a sensible minimum, plus a horizontal ScrollViewer as the fallback, and place the text column below the bands.
- **Fixed** in `467d59a`. Every band stays in reach.

<a id="u19"></a>
**U19. Tests don't cover settings, start-up, exit, dialogs, pop-ups or failed writes**  
`tests/OpenSSC.App.Tests/UiSnapshotTests.cs:40`

- Problem: Searching tests/ finds no use of FileLogSink, StartupRegistration, FastPairService, NearbyDeviceViewModel, BatteryViewModel, PlaybackViewModel, CallSettingsViewModel, PowerActionsViewModel, BassLevelViewModel or Debouncer. Nothing tests loading or saving AppSettings, exit, second launch, DialogService, unacknowledged writes, or notifications that arrive during a drag. Snapshots are written but never compared, in the Light theme (40) and one size (48-49). Several tests wait with fixed Task.Delay (FeatureTests.cs:284,289,332; MusicCentreFeatureTests.cs:57,64,84,88,132).
- Effect: The faults in this report could be introduced or come back without a failing test, and layout regressions are only found if someone looks at the images. The fixed delays make the suite slower and can fail on a busy machine.
- Proposed: Start with tests for the faults that get fixed (#1, #4, #6, #19, #24), using a fake channel that can refuse, delay and echo. Image comparison is optional and brittle across machines; an assertion that nothing is clipped is cheaper.
- **Partly fixed**. Each fix came with tests. Images are still written for people to look at, not compared; tests now fail when something is cut off.

<a id="u20"></a>
**U20. "Disconnected" flyout is missed when the control channel closes before the Bluetooth link** (suspected)  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:137`

- Problem: The notice is raised only for a direct Connected to Disconnected change (137-138). When the control channel closes first, DeviceConnection.cs:207-217 moves Connected to Failed, and the later link drop moves Failed to Disconnected (187-196, 257-268), which raises nothing. How often the channel closes first depends on Windows and the device.
- Effect: Switching the headphones off may show no "Disconnected" flyout even though the setting for it is on.
- Proposed: Keep one 'announced as connected' flag on the device. Set it when the Connected flyout is raised and clear it when the Disconnected one is. This also fixes #20.
- **Fixed** in `6daaba9`. Every connection is announced once and so is its end.

<a id="m01"></a>
**M01. A channel the device opens is ignored until the lookups have ended**  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs`

- **Fixed** in `a399a82`. It is taken as soon as it arrives.

<a id="m04"></a>
**M04. A session waited out every time limit in turn when the device had stopped answering during set-up**  
`src/OpenSSC.Core/Link/FrameLink.cs`

- **Fixed** in `8f83f91`. Set-up ends as soon as the link is known to be dead.

<a id="m05"></a>
**M05. Each build output held 535 MB of other platforms' native files and debug symbols**  
`Directory.Build.targets`

- **Fixed** in `555cf56`. A build of the app takes 90 MB instead of about 570 MB.

### Low

<a id="c07"></a>
**C07. Pending requests are not completed when the channel closes**  
`src/OpenSSC.Core/Sessions/DeviceSession.cs:126`

- Problem: The Closed handlers (DeviceSession:29, MusicCentreSession:35) do not complete the waiting requests, so each one runs to its full timeout. The Tandem waits at TandemSession.cs:53, 60 and 94 (30 s) behave the same. The doc comment at MusicCentreSession.cs:181 says WaitAsync returns null when 'the channel closes', which the code does not do.
- Effect: Set-up and write tasks stay alive for up to 30 s on a dead link and then log misleading 'did not answer' lines. DeviceConnection itself recovers through OnSessionClosed.
- Proposed: In both Closed handlers complete all pending requests with null, and expose one session-closed token that the direct Tandem waits (lines 53, 60, 94) also use. Correct the comment.
- **Fixed** in `9b336c3`, `8f83f91`. Waiting requests end as soon as the channel closes.

<a id="c14"></a>
**C14. One 20 s limit covers SDP, GATT and the wait for an incoming channel** (suspected)  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs:134`

- Problem: All steps share DeviceConnection's OpenTimeout. If GATT uses it up, the OperationCanceledException filter on this line skips WaitForIncomingAsync and the cancellation goes to the caller.
- Effect: A device that opens the channel itself may never get its waiting period, and the user sees 'A task was canceled.' Depends on how long SDP and GATT take on real hardware.
- Proposed: Check _listener.Take again after the RFCOMM lookup fails and poll it while GATT is being tried, instead of giving each step its own limit. See the first item under missed.
- **Partly fixed** in `a399a82`. A channel that the device opened is now taken at any point of the lookups. The steps still share one time limit; the retry covers what is left.

<a id="c15"></a>
**C15. LE-only devices are never connected** (suspected)  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs:64`

- Problem: DeviceConnection connects only when IsConnected is true. For a device with only an LE entry that needs an existing LE link, and nothing in the app opens one before IsConnected is true.
- Effect: A device paired only over LE is expected to stay 'Not connected' unless Windows or another program opens the link. Not checked on hardware.
- Proposed: Correct the class comment and documentation first. Do not poll with GATT attempts for an absent device. If support is wanted, one GattSession with MaintainConnection lets Windows connect when the device appears.
- **Deferred** in `480aacc`. The description now says so. Opening the link would need a change that can only be judged on hardware, and the listed models pair over Classic.

<a id="c16"></a>
**C16. GATT is opened by address without the address type** (suspected)  
`src/OpenSSC.Bluetooth/Transports/GattTransport.cs:47`

- Problem: FromBluetoothAddressAsync(address) is called without an address type, although the paired LE twin and its device ID are known (PairedSonyDevice.cs:129-132). An LE entry may have a random address.
- Effect: The GATT fallback can fail or find no device for models that use a random LE address. Depends on Windows behaviour.
- Proposed: Use BluetoothLEDevice.FromIdAsync(LeDeviceId) when there is a twin, and keep the address call for dual-mode devices without one.
- **Deferred**. Needs a device with a random LE address to judge. It affects only the GATT fallback, which has never run on hardware.

<a id="c17"></a>
**C17. Two devices with the same name are merged**  
`src/OpenSSC.Bluetooth/Discovery/PairedDeviceWatcher.cs:133`

- Problem: IsSameDevice accepts equal names as well as equal addresses. With two units of the same model, the LE entry of the second is attached to the first and replaces its own twin (121/96).
- Effect: With a stereo pair or two identical headphones, the first device's LE state and GATT fallback can point at the second unit, so settings can go to the wrong device.
- Proposed: Look for an address match first. Fall back to the name only when exactly one device has it and that device has no twin yet.
- **Fixed** in `a3a0218`. The address decides. The name is used only when exactly one device has it.

<a id="c18"></a>
**C18. Paired-device events can run out of order, Dispose races with them, and a stopped watcher is not restarted**  
`src/OpenSSC.Bluetooth/Discovery/PairedDeviceWatcher.cs:50`

- Problem: Each event starts its own Task.Run and then waits on a SemaphoreSlim, which does not guarantee order. Removed followed by Added can be handled as Added (ignored at 60 because the device is still known) and then Removed. Dispose (168-182) walks the dictionaries without the gate, and queued work can add devices afterwards. The watcher's Stopped event is not handled.
- Effect: A device that is re-paired can vanish from the list until the app restarts. Shutdown can throw or leave devices undisposed. How often Windows stops the watcher was not verified.
- Proposed: A single-reader Channel is a small and correct change. If it is made, stop accepting work and wait briefly for the reader in Dispose; do not block the UI thread on a running WinRT call without a limit.
- **Partly fixed** in `a3a0218`. Events are handled one at a time, in order, and end with the watcher. If Windows stops the watcher, the log says so; it isn't started again.

<a id="c19"></a>
**C19. A device Windows does not hand over is skipped silently and for good**  
`src/OpenSSC.Bluetooth/Discovery/PairedDeviceWatcher.cs:62`

- Problem: When FromIdAsync returns null the method returns with no log line and no retry. LE entries whose name is empty at first are not checked again either (143, '!isLe').
- Effect: If access is denied or the name arrives late, a paired device never appears and the log gives no reason.
- Proposed: Log a warning and add the ID to the existing 'look again on update' set for null results, exceptions and empty LE names, with one set per watcher.
- **Fixed** in `a3a0218`. The log says so, and the entry is looked at again when it changes.

<a id="c21"></a>
**C21. Pairing accepts a number comparison without showing it**  
`src/OpenSSC.Bluetooth/FastPair/BluetoothPairing.cs:21`

- Problem: ConfirmPinMatch is requested (28) and every kind other than ProvidePin is accepted at once, so the number is never shown. There is no cancellation, and all failure reasons become false.
- Effect: The check against a man-in-the-middle is removed, and the user cannot tell why pairing failed.
- Proposed: Show the number in the pop-up when Windows supplies one. Do not simply drop ConfirmPinMatch, as that could stop devices with a display (car stereos, hi-fis) from pairing. Return the DevicePairingResultStatus so the pop-up can say why it failed.
- **Fixed** in `44c8ca8`. The number is shown and the user has to confirm it. Not run on hardware.

<a id="c22"></a>
**C22. Fast Pair scanner logs other people's devices and its set grows without limit**  
`src/OpenSSC.Bluetooth/FastPair/FastPairScanner.cs:133`

- Problem: The log line at 137 writes the full address and name of any Fast Pair advertiser before the range and pairing filters. _logged.Add runs before the 200 check, so changing random addresses keep being added after logging has stopped.
- Effect: Log files that users attach to bug reports contain strangers' device addresses. Memory grows slowly in busy places, and after 200 addresses nothing is logged, although README.md:81 promises a line per advert.
- Proposed: Do not log only after the filters: README.md:81 promises these lines so a user can see why no pop-up appeared. Keep the line but drop the address and name (kind, signal and model ID are enough), and test the count before adding.
- **Fixed** in `44c8ca8`. Names and addresses of nearby devices are no longer logged, and the set has a limit.

<a id="c23"></a>
**C23. Fast Pair scanner restarts every 10 s while the radio is off** (suspected)  
`src/OpenSSC.Bluetooth/FastPair/FastPairScanner.cs:97`

- Problem: Every Stopped event or failed Start schedules another attempt after 10 s with no radio check and no back-off. Several restarts can be pending at the same time.
- Effect: With Bluetooth off the app keeps waking up and writing log lines, which pushes useful lines out of the size-limited log.
- Proposed: Increase the delay up to a few minutes and log only the first failure in a row. Restart on the radio-on event if BluetoothAdapterMonitor is made available to the scanner.
- **Fixed** in `44c8ca8`. It tries again less and less often, up to every 5 minutes, and logs it once.

<a id="c24"></a>
**C24. Payloads and addresses are logged even when traffic logging is off**  
`src/OpenSSC.Core/Link/FrameLink.cs:117`

- Problem: Warning and error lines contain the full payload as hex (also FrameLink.cs:204 and MusicCentreSession.cs:198). Payloads can hold paired hosts' addresses. BluetoothAdapterMonitor.cs:36 logs the PC's own Bluetooth address at Info level.
- Effect: Turning traffic logging off does not keep device addresses and message contents out of the log.
- Proposed: Outside trace, log the table, the first two bytes and the length, and mask the middle of addresses. Cover the additional places listed here.
- **Fixed** in `588e267`. With traffic logging off a message is named, not shown. Addresses are masked in every line.

<a id="c25"></a>
**C25. Transport writes have no time limit** (suspected)  
`src/OpenSSC.Core/Link/FrameLink.cs:107`

- Problem: The acknowledgement timer starts only after WriteRawAsync has finished. A write that stalls holds both the send gate and the write gate, which also blocks the acknowledgements sent by the read loop (190). Writes from the app pass no token.
- Effect: One stalled RFCOMM or GATT write blocks all further traffic with no error shown. Whether Windows writes stall like this was not verified.
- Proposed: Handle it together with #1: limit WriteRawAsync with a timeout and always close the link when it expires, because a cancelled write may have sent part of a frame.
- **Fixed** in `a386a20`. A write that hangs closes the channel.

<a id="c26"></a>
**C26. A quick reconnect can be lost while the old channel is closing** (suspected)  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:194`

- Problem: DisconnectAsync waits for CloseAsync before it sets the state to Disconnected. For GATT that includes a descriptor write without a time limit (GattTransport.cs:195-201). A connect event in that time sees the state still Connected and is ignored (263). After the wait neither the generation nor Endpoint.IsConnected is checked again.
- Effect: A device that drops and returns quickly can stay 'Not connected' although Windows shows it connected. How long the close takes was not measured.
- Proposed: Call SetState(Disconnected) before awaiting CloseAsync. Then the existing handler starts a new attempt by itself and no second check is needed. After the await, do not set the state again if the generation has changed.
- **Fixed** in `a399a82`. The page shows the end of the connection before it waits for the channel to close, so a device that comes back is noticed.

<a id="c27"></a>
**C27. The classic device search continues after Fast Pair is paused**  
`src/OpenSSC.Bluetooth/FastPair/NearbyDeviceFinder.cs:23`

- Problem: FindAsync takes a timeout but no CancellationToken. FastPairService.SetPaused and Dispose stop only the scanner, so a search that is already running goes on for up to 20 s.
- Effect: A Bluetooth inquiry can run while a Music Centre device is connected, which the project's own notes say can drop an HT-MT300.
- Proposed: Pass a CancellationToken that SetPaused(true), turning the setting off and Dispose cancel. After the await, also check _paused before raising DeviceOffered.
- **Fixed** in `44c8ca8`. Pausing also stops the search.

<a id="c28"></a>
**C28. A late acknowledgement can be credited to the next frame** (suspected)  
`src/OpenSSC.Core/Link/FrameLink.cs:183`

- Problem: When a frame is given up or cancelled, _txSequence does not change. If its acknowledgement arrives late, it carries the bit the next frame is waiting for, so that frame is reported as acknowledged. The next frame also reuses a sequence bit the device may already have seen. Acknowledgement sequence values other than 0 and 1 are used as they are (113).
- Effect: A write could be reported as delivered although the device dropped it as a duplicate. This depends on how devices treat repeated sequence bits.
- Proposed: Once a frame is written, keep holding the send gate until its acknowledgement or the attempts run out, and let cancellation affect only the wait for the gate. That avoids the cancel case without changing any bytes. Closing the link after repeated given-up frames (#1) covers most of the rest. Report the sequence rule as a protocol question.
- **Partly fixed** in `a386a20`. A cancelled change waits for its acknowledgement before the next message goes out. How devices expect the sequence bit to go on after a message was given up is protocol question 2.

<a id="c29"></a>
**C29. The frame decoder has no size limit**  
`src/OpenSSC.Core/Framing/FrameDecoder.cs:43`

- Problem: After a start marker every byte is added to _body until an end marker arrives. The declared length is checked only when the frame ends.
- Effect: If an end marker is lost or the peer sends unframed data without one, memory grows and no message is handled until an end marker arrives.
- Proposed: Use one generous fixed limit (for example 256 KB) rather than the declared length. The Tandem length can be overstated by one (54-57), and the MC1 settings tree arrives as a large frame.
- **Fixed** in `8f83f91`. A frame over the largest allowed size is dropped and logged.

<a id="c30"></a>
**C30. Adding a protocol means editing many unrelated files**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:168`

- Problem: Protocol knowledge is spread over the ControlProtocol enum, CreateSession here, ControlServiceIds, MusicCentreListener.Take (Tandem is hard-coded at 62), FrameLink's retry count by frame type (100-101) and its FrameTypeName, ProtocolMessage.FromFrame, and the session switch in DeviceViewModel.
- Effect: It is easy to miss a place when adding or changing a protocol, and the shared link layer depends on details of single protocols.
- Proposed: Skip the descriptor type; it adds an abstraction with no fourth protocol in sight. Only take the protocol knowledge out of the shared link: pass the number of attempts to FrameLink's constructor from each session, keeping today's 3 and 10, and log frame types as hex.
- **Rejected**. There are three fixed protocols and no fourth in sight. A descriptor type would add a layer without a use. [docs/ARCHITECTURE.md](../ARCHITECTURE.md) lists the places.

<a id="c31"></a>
**C31. Some short messages are not caught by the 'too short' guard**  
`src/OpenSSC.Core/MusicCentre/MusicCentreSession.cs:198`

- Problem: Only IndexOutOfRangeException is caught. p.AsSpan(2) and ReadUInt16BigEndian at Mc1Session.cs:414 and 417, and p.AsSpan(3) at TandemSession.cs:605, throw ArgumentOutOfRangeException instead.
- Effect: A short message of these types skips reply matching and is logged as a handler error by FrameLink instead of 'message too short'.
- Proposed: Read these fields through PayloadCursor, as the rest of the code does. Also move the reply matching so that it runs whatever OnMessage throws.
- **Fixed** in `9b336c3`. Every read goes through a cursor that knows where the message ends.

<a id="c32"></a>
**C32. Cancellation is turned into 'no answer'**  
`src/OpenSSC.Core/Sessions/DeviceSession.cs:129`

- Problem: A cancelled request returns null, and FrameLink.SendAsync returns false on cancellation. InitializeAsync therefore goes on after cancellation and logs or throws 'did not answer' messages.
- Effect: Misleading log lines after a normal disconnect. The generation check in DeviceConnection limits the effect.
- Proposed: Call cancellationToken.ThrowIfCancellationRequested() in InitializeAsync after each step. Leave RequestAsync's null result as it is, because view-models rely on it.
- **Fixed** in `8f83f91`. Cancelling is passed on as cancelling.

<a id="c33"></a>
**C33. Timeout timers keep running after the answer arrived**  
`src/OpenSSC.Core/Link/FrameLink.cs:109`

- Problem: Task.WhenAny with Task.Delay leaves the delay running after every acknowledgement. DeviceSession.cs:126 and NearbyDeviceFinder.cs:86 use the same pattern.
- Effect: Unneeded timers during bursts of traffic. No visible fault.
- Proposed: Use WaitAsync(timeout, token) or cancel the delay with a linked token.
- **Fixed** in `8f83f91`. Timers stop when the answer arrives.

<a id="c34"></a>
**C34. Model matching by substring picks the wrong model for longer names**  
`src/OpenSSC.Core/Catalog/ModelCatalog.cs:189`

- Problem: A catalogue name matches when it occurs anywhere in the device name. A model that is not in the catalogue but starts with a known name gets that entry, for example 'WF-1000XM7' gives WF-1000X and 'LinkBuds S2' gives LinkBuds S.
- Effect: New models can get the wrong generation, icon, upscaling name or input list. When a generation is set, the Music Centre listener is not used either.
- Proposed: Compare against the original text, since normalising removes the separators the proposed rule needs. Allow known regional suffixes: a strict end-of-name rule would lose variants such as SRS-XB402G. A smaller step is to add test names and require that the character after the match is not a digit when the match ends in a digit, plus a boundary for aliases.
- **Fixed** in `998395e`. A name has to end where the model name ends, apart from one or two letters for a region or colour.

<a id="c35"></a>
**C35. Replaced LE twin keeps its event handler and its ID mapping**  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs:86`

- Problem: AttachLe disposes the old LE device without unsubscribing its status handler, and PairedDeviceWatcher keeps the old ID in _byLeId.
- Effect: When Windows later removes the old LE entry, the new twin is detached and the GATT fallback is lost.
- Proposed: In AttachLe call DetachLe first. In the watcher, remove classic.LeDeviceId from _byLeId before attaching. In OnRemovedAsync detach only when the removed ID equals the current LeDeviceId.
- **Fixed** in `a3a0218`. The old twin is let go completely.

<a id="c36"></a>
**C36. RFCOMM service objects are never disposed and the paging comment is wrong**  
`src/OpenSSC.Bluetooth/Transports/RfcommTransport.cs:92`

- Problem: The RfcommDeviceService objects returned by the lookups are not disposed. The comment at 28 says a switched-off device is never paged, but the code goes on to an uncached lookup. The connect blocks at 37-47 and 61-71 are duplicates.
- Effect: Native handles stay until garbage collection on every attempt, and the comment misleads readers.
- Proposed: Dispose unused services and those from DetectCachedServiceAsync at once, but let the transport own the service it connected through and dispose it together with the socket. Whether disposing it earlier affects an open socket is not verified.
- **Partly fixed** in `a399a82`. The comment is correct and the connect code is shared. When a service object may be disposed next to its open socket isn't documented and couldn't be tried, so that is left.

<a id="c37"></a>
**C37. A waiting incoming channel can already be closed**  
`src/OpenSSC.Bluetooth/Transports/MusicCentreListener.cs:115`

- Problem: A socket the device opened is kept in _waiting until Take is called. Nothing notices if the device closes it in the meantime. The arrival also raises the general connection event, which logs 'Bluetooth connected'.
- Effect: The next connection attempt can use a dead socket and lose one set-up attempt, and the log line is misleading.
- Proposed: Store the arrival time and drop sockets older than a short limit in Take. Correct the log line; a separate event is only needed if #12 is fixed by raising on changes only.
- **Partly fixed** in `a399a82`. The log says that the device opened a channel. An age limit for waiting channels was not added: the cost is one failed attempt.

<a id="c38"></a>
**C38. GATT write size is not limited to the negotiated MTU** (suspected)  
`src/OpenSSC.Bluetooth/Transports/GattTransport.cs:86`

- Problem: The length read from the device replaces the MTU-based size instead of being capped at MaxPduSize - 3, and its byte order is guessed by PlausibleLength.
- Effect: Long frames may fail to write when the device reports more than the MTU allows. Depends on Windows and device behaviour.
- Proposed: This changes how frames are split into writes, so treat it as a protocol question. Log both values now, and use Math.Min once a device has confirmed the meaning.
- **Question**. See protocol question 4.

<a id="c39"></a>
**C39. The 'still there' check also counts time spent waiting to send** (suspected)  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:287`

- Problem: The time limit starts before the request gets the send gate. Another frame that is being resent can hold the gate for up to about 12 s.
- Effect: A busy but working link could be closed with the wrong reason after a source change.
- Proposed: Leave the timing alone. If it is ever seen, repeat the check once when any frame arrived since the request, instead of measuring gate time.
- **Deferred**. It needs another message without an answer for 4 seconds at that moment, which itself means the device is gone.

<a id="c40"></a>
**C40. Tandem number values are not checked against the item's range**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:350`

- Problem: Number and slider values are cast to short or sbyte without limiting them to the item's minimum and maximum. The Tandem level and MC1 writes do limit them.
- Effect: A value outside the range would wrap around and be sent as a different number. The UI controls normally keep values in range.
- Proposed: Clamp write.Value once to control.Minimum/Maximum at the start of the number cases, before scaling by the decimals.
- **Fixed** in `dc1edca`. Values are kept within the range the device describes.

<a id="c41"></a>
**C41. Commands that must not repeat are resent like settings** (suspected)  
`src/OpenSSC.Core/Link/FrameLink.cs:102`

- Problem: Resends (up to 10 for Music Centre frames) also apply to volume steps, execute, power and mute-cycle commands, and rely on the device recognising a repeated sequence bit. The mute write at Mc1Session.cs:359 cycles the state and ignores the wanted value.
- Effect: If a device does not drop repeats, one press could act several times. Mute can end up opposite to what was asked when the known state is old.
- Proposed: Leave the resending as it is. For MuteCycle, return true without sending when the last reported state already equals the wanted one. That only leaves out a message and changes no bytes.
- **Partly fixed** in `dc1edca`. Mute is not sent when the device already reports the wanted state. Resending follows the protocol and stays.

<a id="c42"></a>
**C42. Change messages start untracked, unmerged query tasks**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:513`

- Problem: Every 'changed' message starts a new Task.Run that queries the affected items with CancellationToken.None. Several in a row are not merged.
- Effect: A burst of changes queues repeated queries on a link that allows one frame at a time, and the tasks outlive the session.
- Proposed: Keep a small set of queries that are already queued and skip items in it. A dedicated worker is more than this needs.
- **Fixed** in `dc1edca`, `aa89da0`. Several changes of one setting lead to one query, also when they arrive while the setting is being read.

<a id="c43"></a>
**C43. Malformed frames are counted but never logged**  
`src/OpenSSC.Core/Framing/FrameDecoder.cs:34`

- Problem: MalformedFrames is increased but only a test reads it.
- Effect: Checksum or length errors on real hardware leave no trace, which makes protocol problems hard to find.
- Proposed: In ReadLoopAsync compare the counter after Feed and log one warning with the new total. The decoder does not need a logger.
- **Fixed** in `8f83f91`. The log says why a frame was dropped.

<a id="c44"></a>
**C44. Exceptions are logged without stack trace, and trace strings are always built**  
`src/OpenSSC.Core/Diagnostics/Log.cs:42`

- Problem: Log.Error writes only the exception type and message. Trace calls build hex strings even when tracing is off (FrameLink 106, 163, 182, 201).
- Effect: Handler errors in user logs cannot be traced to a place in the code, and each frame costs unneeded allocations.
- Proposed: Write ex.ToString() in Log.Error, and give Log.Trace an interpolated string handler or put the check at these four places.
- **Fixed** in `588e267`. Errors keep their stack trace, and traffic text is built only when it is wanted.

<a id="c45"></a>
**C45. Old attempt is not cancelled, and background connection tasks have no error handler**  
`src/OpenSSC.Core/Devices/DeviceConnection.cs:99`

- Problem: _attemptCts is disposed without being cancelled when a new attempt starts. ConnectAsync, DisconnectAsync and ReconnectLaterAsync are started without waiting (88, 240, 263, 267) and have no outer catch.
- Effect: An exception from a StateChanged or SessionReady subscriber is lost, and the device can stay in Connecting with no log line.
- Proposed: Cancel in OnSessionClosed and before disposing. Use one small RunAsync helper that logs and calls Fail.
- **Fixed** in `a399a82`. A new attempt cancels the old one, and errors in background work are logged.

<a id="c46"></a>
**C46. Session State can become Operational after the link closed, and only tests read it**  
`src/OpenSSC.Core/Sessions/DeviceSession.cs:98`

- Problem: InitializeAsync sets State to Operational without checking that the link is still open, so it can overwrite the NoLink set by the Closed handler. The Synchronised value (61) is replaced straight away. No production code reads State.
- Effect: No user effect today, but the value is wrong for anyone who starts using it.
- Proposed: Remove State from IDeviceSession and both sessions, and let the two tests assert IsOpen and the identity instead.
- **Fixed** in `dc1edca`, `998395e`. A closed session always reports that it has no link.

<a id="c47"></a>
**C47. Key presets 0x42 to 0x44 get the LE Audio note twice**  
`src/OpenSSC.Core/Values/ControlValues.cs:22`

- Problem: The range 0x39-0x44 has 12 codes, but subtracting 9 maps only 0x39-0x41 onto the base names 0x30-0x38. 0x42-0x44 map to 0x39-0x3B, which are in the same range, so the method calls itself again. Spec 5.7 says only that 0x39-0x44 are 'the same with an LE-limitation caution' and gives no one-to-one mapping. CommonKeyPresets (34-36) also has two identical branches.
- Effect: A device that reports 0x42 shows 'Phone's voice assistant (limited on LE Audio) (limited on LE Audio)', and the function name is a guess.
- Proposed: Limit the arm to 0x39-0x41 and let 0x42-0x44 fall through to 'Preset 0x..'. The mapping of 0x39-0x41 is also inferred, so say that in a comment.
- **Fixed** in `dc1edca`. The note appears once.

<a id="c48"></a>
**C48. Unused members**  
`src/OpenSSC.Bluetooth/ControlServiceIds.cs:71`

- Problem: A text search over src, tools and tests found no use outside the declaration for: GattReadyFlag, FastPairScanner.IsRunning, PayloadReader.ReadUInt16BigEndian and ReadSByte, MessageGroups.Connection.IdentityQuery and IdentityReply, OnOff.IsAvailable, SpeakerValues.MicPluggedIn, Log.RemoveSink, SystemType.SupportedCategories, CommonValues.UpscalingState, NoiseControlValues.AdaptationPaused and EqualizerValues.PresetOff. BatteryReading.LowThreshold is filled in but never read.
- Effect: Extra code to read, and it suggests features that do not exist, such as the device's own low-battery threshold.
- Proposed: Remove the helpers (IsRunning, ReadSByte, ReadUInt16BigEndian, RemoveSink, UpscalingState). Keep protocol facts such as GattReadyFlag, the identity messages and AdaptationPaused with a short 'not used' note, since they document the protocol.
- **Fixed** in `998395e`. Removed, except the facts about the protocol, which are marked as not used.

<a id="c49"></a>
**C49. Comments and documentation that do not match the code**  
`src/OpenSSC.Core/Messages/PayloadReader.cs:7`

- Problem: The summary says the methods return false or null instead of throwing, but EncodeAddress (42) throws ArgumentException. docs/MUSIC-CENTRE-PROTOCOL.md says nothing else has been checked against a device, while the same file describes HT-MT300 observations.
- Effect: Readers may leave out error handling or misjudge what has been verified.
- Proposed: Limit the PayloadReader summary to the reading methods. Update README.md:45 together with the protocol document.
- **Fixed** in `998395e`, `7a1cbc4`. Corrected.

<a id="c50"></a>
**C50. TandemSession does too much and shares copied code with Mc1Session**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs:15`

- Problem: The 622-line class handles set-up, the description model, reading, writing and parsing. RefreshAsync, source handling, read-back and Split are repeated in Mc1Session (294-352). Several sub-function bytes are unnamed numbers (TandemSession 86-101 and 605-606, Mc1Session 54-60, DeviceSession 90-92).
- Effect: Fixes must be made twice, and the threading problems above are hard to see.
- Proposed: Move RefreshAsync (with an abstract QueryFor) and Split to MusicCentreSession, and name the sub-function bytes. Do not split out an item codec for its own sake; do the threading fix (#8) first, as it decides where the description lives.
- **Partly fixed** in `dc1edca`, `480aacc`. The shared parts are in the base class and the codes have names. The class was not split further.

<a id="c51"></a>
**C51. Probe tool does not handle a missing device or bad arguments**  
`tools/Probe/Program.cs:45`

- Problem: A null result from FromIdAsync is not handled. Message arguments are parsed only after the channel is open, and a missing ':' throws (90-92). The 'try=' option is missing from the usage text, connecting has no time limit, and the FrameLink is created without the never-duplicate rule the app uses for Tandem.
- Effect: The tool ends with an unhandled exception after it has taken the device's channel, and a repeated Tandem introduction is hidden from its output.
- Proposed: For the link rule, set NeverDuplicate directly for frame type 00 with first byte 00; the app's version is private to MusicCentreSession and does not need to be exposed for this.
- **Fixed** in `998395e`. Arguments are read before connecting, a missing device is reported, and connecting has a time limit. Not run.

<a id="c52"></a>
**C52. The simulated device does not check host acknowledgements**  
`src/OpenSSC.Core/Simulation/SimulatedDevice.cs:208`

- Problem: Acknowledgement frames from the host are skipped, and the simulator never waits for one before sending its next frame.
- Effect: Session tests against the simulator would still pass if the host stopped acknowledging device frames or used the wrong sequence bit.
- Proposed: A direct FrameLink test is cheaper than a strict simulator mode: feed one data frame through the hand-driven Wire transport in TandemLinkTests and assert the bytes of the acknowledgement written.
- **Fixed** in `7c8ee64`. The new link tests check every acknowledgement OpenSSC sends.

<a id="u04"></a>
**U04. Settings file is written in place, and a damaged file is silently reset and then overwritten**  
`src/OpenSSC/Services/AppSettings.cs:90`

- Problem: Save() uses File.WriteAllText directly on settings.json (90). Load() (50-75) catches any read or parse error, only logs it (66-69), and returns defaults. The next change of any setting saves those defaults over the damaged file. A failed save (disk full, read-only) is also only logged (92-95).
- Effect: A crash or power loss during a save loses all settings and the learned Fast Pair names, with no copy to recover and no message to the user. A failed save looks successful until the next start.
- Proposed: Write a temporary file and use File.Move with overwrite, and rename an unreadable file before continuing with defaults. A log line is enough; a message to the user isn't needed.
- **Fixed** in `7023b68`. A new file is written and swapped in. A file that can't be read is kept as settings.json.bad.

<a id="u06"></a>
**U06. Two quick changes to settings that share one message undo each other**  
`src/OpenSSC/ViewModels/Features/Generic/GenericSettingViewModel.cs:82`

- Problem: Writes are built by changing one field of the last message received (_last, 82-88), and _last is not updated when a write is sent. SettingDefinitions.cs has pairs of cards that share one address: TV audio clarity/sync (91-103), ear tip material/size (207-220), voice prompts/language (353-404). NoiseControl/ConversationDetectionViewModel.cs:115-123 has the same problem with _lastExtended.
- Effect: If the second setting is changed before the device has reported the first, the second write carries the old value of the first and reverts it. The window is short on a good link but lasts seconds while frames are being resent.
- Proposed: Treat this as a protocol question first: the fix changes field values sent to the device and departs from the documented rule of writing back what the device last sent (docs/ARCHITECTURE.md:77). If accepted, keep the last sent payload per address only until the next report or a failed write, and pin the bytes with tests.
- **Question**. See protocol question 3.

<a id="u07"></a>
**U07. Buttons the device reports as unavailable can look enabled**  
`src/OpenSSC/ViewModels/Features/Controls/KeyAssignmentViewModel.cs:71`

- Problem: InitialQueries (61-65) asks for status before parameters. The status handler (69-73) loops over Keys, but Keys is only filled by the parameter reply (79-83), so the first status reply is applied to an empty list and dropped. The new KeyViewModels keep their default enabled state.
- Effect: After connecting, controls that can't be reassigned at the moment are shown as usable until the device happens to send another status notification. Changing them does nothing.
- Proposed: Store the last status message and apply it after Keys is rebuilt. Don't reorder the queries, since that changes device traffic.
- **Fixed** in `273d041`. A button the device calls unavailable stays disabled.

<a id="u08"></a>
**U08. Start-up queries enumerate the live card list across awaits, and a failure skips the rest of the set-up**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:159`

- Problem: queries is a lazy Concat/SelectMany over _features (159), enumerated with an await per item (160-164). TearDownFeatures clears _features (289) if the session ends meanwhile. SendAsync returns false on cancel instead of throwing, so the loop goes on to MoveNext before it reaches the ct check on line 162; if it has to move to the next card, that throws InvalidOperationException (collection modified). The task was discarded at line 49, so this appears only as an "Unobserved task exception". In LoadAsync, Battery.FirstReading is subscribed at 231 but unsubscribed at 244, outside the finally block.
- Effect: Disconnecting while cards load can leave a stray exception and a leaked FirstReading handler. Any exception in this path also skips battery polling and the "connected" flyout for that session.
- Proposed: Add ToArray() to the query list and move the unsubscribe into finally. That is enough.
- **Fixed** in `6daaba9`. The list is copied first, and one failure doesn't stop the rest.

<a id="u09"></a>
**U09. Closing the window with a dialog open blocks every later device question**  
`src/OpenSSC/Services/DialogService.cs:60`

- Problem: ShowAsync waits for _oneAtATime (60) before it calls showMainWindow() (63). Closing the main window hides it (App.axaml.cs:106-112) but leaves the open FAContentDialog and its semaphore in place.
- Effect: The next confirmation a device asks for (for example "Turn off multipoint?") waits behind an invisible dialog. No window appears, the device gets no answer, and the setting the user changed seems stuck until they open the window themselves.
- Proposed: Call showMainWindow() before waiting on the semaphore. Do it together with #26, which adds the CancellationToken.
- **Fixed** in `6bdcafe`. The window is shown for the question, and a question no longer blocks the next one.

<a id="u10"></a>
**U10. Exit can get stuck with no way to retry** (suspected)  
`src/OpenSSC/App.axaml.cs:155`

- Problem: ExitAsync (155-164) sets _exiting first and then awaits _registry.DisposeAsync() with no try/finally and no time limit; it is called from an async void lambda (128). If disposal throws or hangs, TrayIcon removal and Shutdown() never run, and every later Exit returns at line 157. One possible source: src/OpenSSC.Bluetooth/Discovery/PairedDeviceWatcher.cs:168-182 enumerates its dictionaries in Dispose without taking _gate while queued tasks may still change them.
- Effect: The app stays in the notification area, ignores Exit, no longer shows its window (App.axaml.cs:114 and 148) and has to be ended from Task Manager. A new launch exits at once because the mutex is still held.
- Proposed: Wrap the disposal in try/catch with a timeout of a few seconds and call Shutdown() in finally. Copy the dictionaries under the gate in PairedDeviceWatcher.Dispose.
- **Fixed** in `fea65c6`. The clean-up gets five seconds, and the process ends after ten.

<a id="u11"></a>
**U11. Demo mode shares the "show window" signal with the real app**  
`src/OpenSSC/App.axaml.cs:143`

- Problem: ListenForSecondInstance opens Program.ShowEventName (143) in demo mode too, although the mutex has a separate .Demo name (Program.cs:30). The event is auto-reset, so one Set() wakes only one of the two waiting processes.
- Effect: With the demo running, starting OpenSSC again may bring up the demo window instead of the real one. A second demo launch exits without showing anything (Program.cs:34 skips the signal for demo).
- Proposed: Use a separate event name for demo mode, and let a second demo launch signal the first demo window.
- **Fixed** in `6934524`. Demo mode has its own signal.

<a id="u12"></a>
**U12. Demo mode can change the real start-up entry and writes to the real log**  
`src/OpenSSC/App.axaml.cs:51`

- Problem: The comment on line 51 says demo mode never changes the real settings, but AppSettings.StartWithWindows (Services/AppSettings.cs:33-42) reads and writes the HKCU Run key regardless of the in-memory settings. Program.cs:38 also adds the normal FileLogSink in demo mode, so two processes append to the same openssc.log. File.AppendAllText doesn't share write access, so concurrent lines fail and are dropped.
- Effect: Trying the "Start with Windows" switch in the demo changes the user's PC, contrary to README.md:61. Log lines from the real app can be lost while the demo runs.
- Proposed: In demo mode, disable the start-up switch, skip the file sink or use another file name, and don't create FastPairService. An interface with an in-memory version isn't needed.
- **Fixed** in `6934524`. Demo mode writes no log and can't change the start-up entry.

<a id="u13"></a>
**U13. "Start with Windows" fails silently and doesn't notice a stale path**  
`src/OpenSSC/Services/StartupRegistration.cs:16`

- Problem: IsEnabled (11-18) is true for any string value under the Run key, without comparing it with the current exe path. Set (20-25) can throw when registry access is blocked; the exception leaves the property setter (AppSettings.cs:36-41) before OnPropertyChanged. Avalonia's BindingExpression.WriteValueToSource catches setter exceptions and returns false (read from the 12.1.6 IL), so nothing is shown or logged by the app.
- Effect: After the exe is moved, the switch shows On but Windows starts nothing, and turning it on again isn't possible without turning it off first. When the write fails, the switch shows the state the user wanted, not the real one.
- Proposed: Compare the stored path in the getter, so a stale entry shows as Off and one click repairs it. Catch and log errors in Set, then raise PropertyChanged. Don't repair automatically at start-up: a development build, demo or second copy would take over the entry.
- **Fixed** in `bdc2d16`. The switch is on only when Windows starts this copy, and a refused change is reported.

<a id="u14"></a>
**U14. A new Fast Pair offer can be hidden by the previous one's closing animation**  
`src/OpenSSC/Flyouts/NearbyDevicePopup.axaml.cs:72`

- Problem: Dismiss() schedules Hide with DispatcherTimer.RunOnce after 300 ms (72) and keeps no handle to cancel it. Offer() (30-52) checks IsVisible, which is still true during the fade, so it reuses the window, and then the old timer hides it.
- Effect: A device offered within 300 ms of dismissing another one flashes and disappears. It isn't offered again until the cooldown in FastPairService has passed.
- Proposed: Keep the IDisposable from RunOnce and dispose it in Offer().
- **Fixed** in `44c8ca8`. A new offer ends the closing animation.

<a id="u15"></a>
**U15. Nothing warns the user before they disconnect or unpair this PC**  
`src/OpenSSC/ViewModels/Features/Connections/PairedHostsViewModel.cs:96`

- Problem: The unpair confirmation (96-100) uses the same text for every host and tells the user to "pair from the other device", even when host.IsThisPc is true (known from line 82). Disconnect has no confirmation at all, also for this PC.
- Effect: Choosing Disconnect or Unpair on the row for this PC drops audio and OpenSSC's own control channel. The instructions shown for getting back are wrong for that case.
- Proposed: Give the unpair dialog its own text for this PC, and ask before Disconnect only when IsThisPc is true. Leave other hosts as they are.
- **Fixed** in `6bdcafe`. OpenSSC asks first when it is this PC.

<a id="u17"></a>
**U17. The DJ effect pad only works with a mouse or touch**  
`src/OpenSSC/Views/Features/DjEffectView.axaml:19`

- Problem: The pad is a Border (19-32) that can't take keyboard focus, and DjEffectView.axaml.cs:16-30 handles pointer events only.
- Effect: Keyboard and assistive-technology users can't use this feature at all.
- Proposed: Arrow keys must move only a local marker. Enter or Space should send exactly the same down and up messages as a click. Never send movement messages: the class comment says only taps are sent on purpose.
- **Fixed** in `032bd92`. The pad can be played with the keyboard.

<a id="u21"></a>
**U21. Every automatic reconnect shows another "Connected" flyout**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:245`

- Problem: For Sound Connect sessions LoadAsync is called with the default announce = true (157-165, 227), so each session opened by the retry loop in DeviceConnection.cs:231-248 raises the flyout, even if the Bluetooth link never dropped.
- Effect: On an unstable control channel the user gets repeated "Connected" pop-ups with no "Disconnected" in between.
- Proposed: Use the same 'announced as connected' flag as #19.
- **Fixed** in `6daaba9`. Only the first session after a Bluetooth connection is announced.

<a id="u22"></a>
**U22. Flyouts don't say which device they are about**  
`src/OpenSSC/App.axaml.cs:85`

- Problem: OnDeviceNotice (85-97) uses the device only for the log and passes just the notice to ShowFlyout. Notices contain an icon and text such as "Connected", "Disconnected" or a percentage (DeviceViewModel.cs:138,246-248; BatteryViewModel.cs:154,168).
- Effect: With two Sony devices of the same type, a low-battery or disconnected flyout doesn't tell the user which one it means.
- Proposed: The flyout copies the compact system OSD on purpose. Add the name only when more than one device is connected, rather than a permanent second line.
- **Fixed** in `6daaba9`. Flyouts name the device when more than one is connected.

<a id="u23"></a>
**U23. "Bluetooth is off" is also shown when the PC has no adapter or its state can't be read**  
`src/OpenSSC/Services/DeviceRegistry.cs:54`

- Problem: The registry holds a single Boolean, IsBluetoothAvailable (32-33, 54). BluetoothAdapterMonitor.cs:21-42 reports false for a missing adapter, a read error and a radio that is off. MainWindow.axaml:45-48 always says "Turn Bluetooth on to use your devices", while EmptyStateView.axaml:12-22 still explains how to pair.
- Effect: A user without a Bluetooth adapter, or with a driver fault, is told to turn on something that isn't there.
- Proposed: A small enum with matching text is enough. See the missed item about an adapter that appears later, which should be fixed at the same time.
- **Fixed** in `a3a0218`. Each state has its own text.

<a id="u24"></a>
**U24. A running Fast Pair search ignores pause and the user's setting**  
`src/OpenSSC/Services/FastPairService.cs:64`

- Problem: SetPaused and Apply (41-53) only stop the advertisement scanner. A search already started (64) has no CancellationToken (NearbyDeviceFinder.cs:23), runs until SearchTime ends, and raises DeviceOffered (72) without checking _paused or FastPairPopups again.
- Effect: The radio stays busy after a Music Centre device connects, which is what the pause is meant to prevent, and a pop-up can appear just after the user turned pop-ups off.
- Proposed: Pass a CancellationToken to FindAsync, cancel it when scanning stops, and re-check the state before raising DeviceOffered.
- **Fixed** in `44c8ca8`. A pause or the setting also stops a search in progress.

<a id="u25"></a>
**U25. Settings missing from the file are read as Off instead of the default On**  
`src/OpenSSC/Services/AppSettings.cs:98`

- Problem: The Data record (98-104) has non-nullable bools. System.Text.Json fills missing constructor parameters with false, while the defaults are true (21-24). Only LogProtocolTraffic is nullable and handled. The file has no version number.
- Effect: A hand-edited or older file without one of these keys turns that flyout or the Fast Pair pop-ups off without the user asking. Any new setting that defaults to On will have the same problem after an update.
- Proposed: Make the members nullable and fall back to the property default, as already done for LogProtocolTraffic. A version field isn't needed.
- **Fixed** in `7023b68`. A missing setting keeps its default.

<a id="u26"></a>
**U26. Each log line does blocking file work on the caller's thread, and a failed rotation stops logging**  
`src/OpenSSC/Services/FileLogSink.cs:20`

- Problem: Write (20-36) creates the folder, reads the file size, and opens, appends to and closes the file for every line. Protocol tracing is on by default (AppSettings.cs:25), and the sending trace (FrameLink.cs:106) runs on the UI thread when a card sends directly. If openssc.log.1 or the log is locked by another program, Delete or Move (31-32) throws before the append on line 34; Log.cs:47-51 swallows this for every following line.
- Effect: Dozens of file opens on the UI thread while a device loads, which is noticeable with a slow disk or antivirus scan. After a failed rotation, logging silently stops just when a log is needed.
- Proposed: Wrap only the rotation in try/catch so the append still happens. A background writer adds complexity and risks losing the last lines before a crash, which are the most useful ones.
- **Partly fixed** in `66d6d21`. A failed rotation no longer stops logging. Lines are still written on the caller's thread.

<a id="u27"></a>
**U27. Alert dialogs stay open after the device has gone**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:385`

- Problem: AnswerAlertAsync is started without being observed (332) and awaits a dialog that has no CancellationToken (Services/IDialogService.cs). When the session has closed, the user's answer is dropped without a message (419).
- Effect: The user can answer a question from headphones that are already off, and is not told that nothing happened. The stale dialog also blocks questions from other devices, because dialogs are shown one at a time.
- Proposed: Add a CancellationToken to IDialogService and pass the session token. Do it together with #8.
- **Fixed** in `6bdcafe`. The question closes when the device goes away.

<a id="u28"></a>
**U28. Unknown device questions are shown with internal codes**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:406`

- Problem: For message types without text, the dialog says OpenSSC "doesn't have words for" the notice or question and adds a hexadecimal code (405-406, 412-414), then asks the user to choose Continue or Not now.
- Effect: The user has to confirm a change without knowing what it is, and the code means nothing to them.
- Proposed: Name the card only when askedBy has exactly one entry; it is a guess based on a 2.5 s window, so word it as 'probably'. Keep the code in the log.
- **Fixed** in `6bdcafe`. The question is asked in words and names the card it probably belongs to.

<a id="u29"></a>
**U29. No CI, and analysers and warnings-as-errors are off**  
`Directory.Build.props:3`

- Problem: Directory.Build.props (3-18) sets neither TreatWarningsAsErrors nor an AnalysisLevel/AnalysisMode, .editorconfig (16-20) has one real rule, and the repository has no .github folder or other CI definition.
- Effect: Nullable warnings, undisposed objects and broken tests are found only if someone builds and tests locally and reads the output.
- Proposed: Turn on the recommended analysers and warnings-as-errors for Release in Directory.Build.props now. Add a workflow when the repository is published.
- **Fixed** in `2383328`, `6c1febb`. A GitHub Actions workflow builds and tests on Windows with warnings as errors, and the recommended analysers are on. The workflow has not run yet: the repository has no remote.

<a id="u30"></a>
**U30. Window size and position aren't remembered**  
`src/OpenSSC/Views/MainWindow.axaml:11`

- Problem: The window always starts at 1120x800 in the centre of the screen, with a minimum of 820x540 (11-13). Nothing in the app saves or restores the bounds or the maximised state.
- Effect: The user has to resize the window after every restart. At 200% scaling on a 1080p screen, both the start size and the minimum height are larger than the usable area, so the bottom of the window may be off screen.
- Proposed: First limit the start size and minimum height to the screen's work area. Saving the bounds is a convenience that can follow.
- **Fixed** in `b4a96ef`, `9dbe1eb`. Size, position and the maximised state are remembered, and the window fits the screen.

<a id="u31"></a>
**U31. Selected tab is lost after every reconnect**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:292`

- Problem: TearDownFeatures clears the sections and sets SelectedSection to null (290-292). When the session returns, RefreshSections (313-321) picks the first tab, because the FeatureSectionViewModel objects are new.
- Effect: A short control-channel drop moves the user from, say, Controls back to the first tab while they are changing something.
- Proposed: Remember the FeatureSection the user chose and fix it together with the missed item, in RefreshSections.
- **Fixed** in `6daaba9`. The chosen tab stays.

<a id="u32"></a>
**U32. Equaliser controls can be used while the equaliser is unavailable**  
`src/OpenSSC/Views/Features/EqualizerView.axaml:20`

- Problem: The bass mode combo box (20) and the "Reset to flat" button (31) aren't bound to IsEnabled, although the bands on line 26 are and EqualizerViewModel.cs:81 updates availability.
- Effect: While the device reports the equaliser as unavailable, these two controls still accept input and send changes the device may refuse, and the screen then shows a value that wasn't applied.
- Proposed: Bind IsEnabled on both controls, as CustomEqView.axaml:16 does.
- **Fixed** in `65509b6`. The whole card is disabled.

<a id="u33"></a>
**U33. A new Fast Pair offer replaces one that is still pairing**  
`src/OpenSSC/Flyouts/NearbyDevicePopup.axaml.cs:32`

- Problem: Offer() (30-35) replaces _current and the DataContext without checking _current.IsBusy, and unsubscribes from the old offer's DismissRequested.
- Effect: If a second device is found while the first is pairing, the user never sees whether the first pairing worked.
- Proposed: Ignore the new offer while the current one is busy. A queue isn't needed.
- **Fixed** in `44c8ca8`. An offer waits while another device is pairing.

<a id="u34"></a>
**U34. "Couldn't pair" message can disappear immediately**  
`src/OpenSSC/ViewModels/NearbyDeviceViewModel.cs:63`

- Problem: The success path asks for 6 more seconds (59), but the failure path (61-65) doesn't restart the pop-up timer. That timer has been ticking every 20 seconds since the offer appeared (NearbyDevicePopup.axaml.cs:23-26, 37), and closes the pop-up at the first tick after IsBusy becomes false.
- Effect: When pairing fails shortly before a tick, the message and the "Try again" button vanish before they can be read.
- Proposed: Restart the dismiss timer with the full interval when pairing fails.
- **Fixed** in `44c8ca8`. The message says why pairing failed and stays long enough to read.

<a id="u35"></a>
**U35. Pairing accepts a PIN comparison without showing it to the user**  
`src/OpenSSC.Bluetooth/FastPair/BluetoothPairing.cs:18`

- Problem: The PairingRequested handler (18-28) accepts ConfirmPinMatch in the same way as ConfirmOnly and doesn't show the PIN.
- Effect: The comparison step that protects against pairing with a different device nearby is skipped. Sony headphones normally don't ask for it, so the practical risk is small.
- Proposed: Show the PIN and ask, or refuse and point to Windows Bluetooth settings. Don't just remove ConfirmPinMatch from the requested kinds, because that could make pairing fail for some devices.
- **Fixed** in `44c8ca8`. As C21.

<a id="u36"></a>
**U36. Fast Pair pop-up can't be reached by keyboard and closes after 20 seconds**  
`src/OpenSSC/Flyouts/NearbyDevicePopup.axaml.cs:91`

- Problem: The pop-up uses WS_EX_NOACTIVATE (91) and dismisses itself after 20 seconds (16, 37). There is no other place in the app where the offer can be accepted. The status flyouts (FlyoutWindow.axaml.cs:120-133) aren't announced to assistive technology either.
- Effect: Keyboard and screen reader users can't accept the offer, and slower readers may miss it.
- Proposed: Pause the timer while the pointer is over the pop-up. An entry in the main window is optional.
- **Fixed** in `572468d`. The pop-up can be used with the keyboard.

<a id="u37"></a>
**U37. No handling for exceptions on the UI thread, and "Open log folder" can throw**  
`src/OpenSSC/Services/SystemLinks.cs:11`

- Problem: OpenLogFolder (11-15) calls Directory.CreateDirectory outside the try block in Open. Failures in Open (23-26) are logged but not shown. Program.cs:39-45 only logs unhandled exceptions; there is no Dispatcher.UIThread.UnhandledException handler and no message to the user.
- Effect: An error in any UI event handler ends the app without explanation. If Windows can't open the settings page or folder, the button appears to do nothing.
- Proposed: Move CreateDirectory into the try block. A UI-thread handler should log, tell the user and exit; it shouldn't mark unknown exceptions as handled and carry on.
- **Fixed** in `91fe354`. The error is logged and shown, and the devices are let go.

<a id="u38"></a>
**U38. Rapid clicks queue an unlimited number of writes**  
`src/OpenSSC/ViewModels/Features/MusicCentre/DeviceControlViewModel.cs:152`

- Problem: Write() (152) starts WriteAsync without waiting, and the stepper and action commands (127-137) are void, so they stay enabled. A Music Centre write can take up to 10 attempts. The noise cancelling optimiser's Start (NoiseControl/NcOptimizerViewModel.cs:78-79) can also be pressed repeatedly.
- Effect: Clicking volume plus several times on a slow link keeps changing the volume after the user has stopped, and an action can be sent more than once.
- Proposed: Make action commands async so they are disabled while running. Stepper messages only carry plus or minus one, so clicks can't be merged into one write. Ignore or cap clicks while one is waiting, and don't change the bytes.
- **Fixed** in `53b5624`. Up to three presses of "raise" or "lower" wait for the device; an action or the optimiser ignores presses until the device has the first. The buttons stay enabled, because disabling one would take the keyboard focus away from it.

<a id="u39"></a>
**U39. Hidden app keeps asking every device for its battery level each minute** (suspected)  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:31`

- Problem: PollBatteryAsync (267-275) queries every 60 seconds for each connected device (167-170, 223), also when the window is hidden, although battery notifications are already handled (328, and 207 for Music Centre). Whether every model sends notifications isn't confirmed.
- Effect: A small but constant amount of radio traffic and wake-ups on the PC and the headphones.
- Proposed: Leave it as it is until recorded sessions show which models send notifications. Changing it alters device traffic for very little gain.
- **Deferred**. Whether every model reports its battery level by itself isn't known, so the query may be needed.

<a id="u40"></a>
**U40. Session tokens and event handlers aren't cleaned up**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:279`

- Problem: _sessionCts is cancelled and dropped without Dispose (279-280, created at 145 and 183). The NameChanged lambda (56) and the DeviceConnection handlers (48-55) are never removed in DisposeAsync (437-441).
- Effect: Little in practice, because the endpoint and connection are released with the view-model, but a handler can still run on a disposed view-model during removal.
- Proposed: Dispose the CancellationTokenSource in TearDownFeatures, use named handlers, and unsubscribe in DisposeAsync.
- **Fixed** in `6daaba9`. Both are cleaned up.

<a id="u41"></a>
**U41. Primary battery level isn't cleared when both earbuds report unknown**  
`src/OpenSSC/ViewModels/BatteryViewModel.cs:137`

- Problem: When neither side has a usable level, the method returns at 137-138 without resetting PrimaryLevel.
- Effect: The sidebar icon and the "connected" flyout keep the old percentage after both earbuds went into the case or out of range.
- Proposed: Don't only set PrimaryLevel to null: the next reading would then count as the first one, raise FirstReading again and suppress a low-battery notice. Add a separate 'had a first reading' flag.
- **Fixed** in `6daaba9`. The level is cleared.

<a id="u42"></a>
**U42. DeviceRegistry start-up errors are discarded** (suspected)  
`src/OpenSSC/App.axaml.cs:82`

- Problem: _registry.StartAsync() is not awaited or observed (82). If the watcher can't be started, the exception appears only in the log as an unobserved task exception. Whether starting it can fail depends on Windows Bluetooth.
- Effect: The user would see the "no devices" page with pairing instructions, although device detection isn't running.
- Proposed: Catch and log the error in DeviceRegistry.StartAsync and show it through the same state as #22. A Retry button isn't needed until this is seen in practice.
- **Fixed** in `a3a0218`. Start-up errors are logged and shown.

<a id="u43"></a>
**U43. DJ effect text tells the user to drag, but dragging is ignored on purpose**  
`src/OpenSSC/ViewModels/Features/Lighting/DjEffectViewModel.cs:30`

- Problem: The description says "tap or drag on the pad" (30), while the class comment (13-14) and PadHint (50-52) say only taps are sent. The comment in Views/Features/DjEffectView.axaml:18 is out of date in the same way.
- Effect: The user drags, nothing happens, and the feature seems broken.
- Proposed: Change the text to "Tap the pad to play an effect" and correct the XAML comment.
- **Fixed** in `f5290c4`. The text says what the pad does.

<a id="u44"></a>
**U44. Inconsistent or vague labels**  
`src/OpenSSC/ViewModels/Features/General/GeneralSettingViewModel.cs:24`

- Problem: Examples: "Exit" in the tray menu (App.axaml.cs:127) but "Quit" on the settings page (SettingsView.axaml:75-80); "Custom sound mode" (CustomEqViewModel.cs:56) for what another card calls "ULT mode" (SoundEffectViewModel.cs:22); "Device setting 1" and "Option 1" (GeneralSettingViewModel.cs:24,28,70); "Not available right now" without a reason (FeatureViewModel.cs:123); "Log settings traffic" in the settings page.
- Effect: The user can't tell what some settings do or why they are disabled, and the same thing has two names.
- Proposed: Use one term for each concept, give the reason when it is known, show the name the device supplies, and hide generic settings that have no name or put them under an "Unidentified settings" heading.
- **Fixed** in `53b5624`. "Quit" and the name of the sound mode are the same everywhere, and settings without a name are called unidentified. "Not available right now" stays where the protocol gives no reason.

<a id="u45"></a>
**U45. General setting list always offers at least four choices** (suspected)  
`src/OpenSSC/ViewModels/Features/General/GeneralSettingViewModel.cs:67`

- Problem: For list-type general settings the card creates numbered options, at least four of them (67-72), rather than only options the device has described. I didn't check this against the specification.
- Effect: The user may choose a value the device doesn't have. The write would then be refused, or accepted with an unknown result.
- Proposed: Treat it as a protocol question. Until a recorded session shows the number of choices, show the list value as read-only.
- **Question**. See protocol question 5.

<a id="u46"></a>
**U46. The log records device names, addresses and all traffic by default, and the app doesn't say so**  
`src/OpenSSC/Views/SettingsView.axaml:60`

- Problem: Protocol tracing is on by default (AppSettings.cs:25). The log contains device names and Bluetooth addresses, including those of other paired hosts (PairedHostsViewModel.cs:102). The settings page (60-72) doesn't mention this.
- Effect: A user who attaches the log to a public bug report shares the names and addresses of their phone and other devices without knowing it.
- Proposed: Add one sentence on the settings page and mask part of each address. Keep tracing on by default, since the log exists to diagnose device problems.
- **Fixed** in `588e267`, `53b5624`. Addresses are masked, and the settings page says that messages are logged unless it is turned off, and what they can hold.

<a id="u47"></a>
**U47. No access keys, shortcuts or expected Enter/Escape behaviour**  
`src/OpenSSC/Views/MainWindow.axaml:72`

- Problem: There are no key bindings, hot keys or access keys in any view. Escape doesn't leave Settings (72). Enter doesn't save the Music Centre text field (Views/Features/DeviceControlEditorView.axaml:33-34), and that field doesn't apply DeviceControl.MaximumLength (src/OpenSSC.Core/MusicCentre/DeviceControl.cs:62). A device update also replaces text that is being typed (MusicCentre/DeviceControlViewModel.cs:82).
- Effect: Keyboard use is slower than in other Windows apps. A name that is too long is cut without warning, and typed text can be lost.
- Proposed: Do the text field first: Enter to save, and don't overwrite unsaved text. MaximumLength counts UTF-8 bytes, not characters, so MaxLength alone isn't exact for accented or Asian text; check the byte count as well.
- **Partly fixed** in `53b5624`. Enter saves a text and Escape restores it, a text that is too long can't be saved, and a report no longer replaces what is being typed. Escape leaves Settings. Access keys were not added.

<a id="u48"></a>
**U48. Flyout colours are fixed and ignore high contrast themes**  
`src/OpenSSC/Flyouts/FlyoutWindow.axaml:18`

- Problem: FlyoutWindow.axaml:18-35 and NearbyDevicePopup.axaml:18-31 define their own light and dark colours instead of theme resources, with no high contrast variant. The icon font name is also repeated in three places (Views/Features/FeatureView.cs:15, FlyoutWindow.axaml:54, Styles/AppStyles.axaml:5).
- Effect: Users of a Windows contrast theme get flyouts that don't follow their colours. Changing the icon font means editing three files.
- Proposed: Use the theme's surface, text and border resources, add a high contrast variant, and define the icon font once as a resource.
- **Fixed** in `5911219`. Flyouts and the pop-up use the colours of a contrast theme, and the icon font is named once.

<a id="u49"></a>
**U49. DeviceViewModel has too many responsibilities, including reading and building protocol bytes**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs:338`

- Problem: One class handles connection state, card creation, tabs, battery polling, header message parsing (253-265, 338-371) and the alert exchange, including its byte layout (373-426). The upscaling indicator is parsed a second time in Generic/SettingDefinitions.cs:35-43.
- Effect: The parsing can't be tested without a full view-model, and a correction in one copy can miss the other.
- Proposed: Move only the header and alert parsing into codecs in OpenSSC.Core, with tests that pin the current bytes first. Splitting the rest is optional.
- **Fixed** in `d6ea52d`. The header and the alerts are read by codecs in the core project. Measured by responsibility, the class still builds the page and runs the session.

<a id="u50"></a>
**U50. Adding a card means editing several lists that must agree**  
`src/OpenSSC/ViewModels/Features/FeatureCatalog.cs:129`

- Problem: Capability IDs are listed in Create (39-85), again in IsHandled (129-146), and in each card's AppliesTo. Each card also needs a DataTemplate in Views/DevicePageView.axaml:19-42 and the steps in docs/ARCHITECTURE.md:99-104. The FeatureCatalog summary (15-20) sits above CapabilitySupport, which therefore has two summary blocks, while FeatureCatalog itself has none.
- Effect: The device information card can say a feature is supported when no card exists, or the reverse, and no test would notice.
- Proposed: Add a test that every capability that produces a card is reported as handled, and correct 0xD4. A single table is worthwhile only if cards are still being added often.
- **Partly fixed** in `273d041`. A test checks that every card's feature is reported as supported; it found and fixed one that wasn't. The lists stay separate.

<a id="u51"></a>
**U51. Services are created or called statically, so parts of the UI can't be tested**  
`src/OpenSSC/Services/DeviceRegistry.cs:21`

- Problem: DeviceRegistry creates its Bluetooth watcher and monitor itself (21-22), FastPairService creates its scanner and calls the static NearbyDeviceFinder (21, 64), NearbyDeviceViewModel calls the static BluetoothPairing.PairAsync (44) without a timeout, and SettingsViewModel uses static SystemLinks (38). Services and ViewModels also refer to each other. MainWindowViewModel.OpenBluetoothSettings (59-60) is not bound in any view, while DeviceHeaderView.axaml.cs:12 and EmptyStateView.axaml.cs:12 have their own click handlers.
- Effect: Pairing, discovery and settings can't be tested without real Bluetooth, which is why they have no tests. One command is dead code with two copies of the same action elsewhere.
- Proposed: Remove the dead command. Add interfaces only where the tests from #18 need them, starting with the nearby finder and pairing.
- **Partly fixed** in `44c8ca8`, `2ebd852`. Fast Pair and the device list can be tested without Bluetooth.

<a id="u52"></a>
**U52. Card header markup is copied across the views, and the badge is explained only by a tooltip**  
`src/OpenSSC/Views/Features/ToggleSettingView.axaml:11`

- Problem: The status badge, caption and slider arrangement is repeated in about 13 feature views. The badge's meaning is only in a tooltip (Styles/AppStyles.axaml:46-55).
- Effect: A change such as adding accessible names has to be made in every view, and touch and keyboard users can't read the explanation.
- Proposed: Fix accessible names (#2) in the views first. A shared card control is a larger refactor that should wait until it is clearly needed.
- **Deferred**. A shared card control is a larger change with no visible result. Every card now has its names for screen readers.

<a id="u53"></a>
**U53. All user-visible text is hard-coded in English**  
`src/OpenSSC/ViewModels/Features/Generic/SettingDefinitions.cs:45`

- Problem: Titles, descriptions and option labels are literals in the code (45-423 here, all views and view-models, and src/OpenSSC.Core/Values). The repository has no .resx or other string resource.
- Effect: The app can't be translated without changing code, and wording is hard to review for consistency.
- Proposed: Record English-only in the README unless translation is planned.
- **Deferred** in `480aacc`. The README now says that the app is in English only. Translation is your decision.

<a id="u54"></a>
**U54. Documentation disagrees about Music Centre hardware testing and when cards appear**  
`README.md:45`

- Problem: README.md:45 says Music Centre support has not been tested on hardware, while README.md:47, docs/MUSIC-CENTRE-PROTOCOL.md:23 and 79 and the comments in DeviceViewModel.cs:91-94 describe behaviour seen on a real device; MUSIC-CENTRE-PROTOCOL.md:7 agrees with the first statement. README.md:30 and docs/ARCHITECTURE.md:75 say every card appears only after the device has answered, but PowerActionsViewModel.cs:25, the device information card and the Fast Pair card are shown at once.
- Effect: Readers can't tell which statements about the protocol are observed and which are assumed.
- Proposed: State in one place which models and features were tested, and on what date, and link to it. Correct the sentence about when cards appear.
- **Fixed** in `7a1cbc4`. Corrected.

<a id="m02"></a>
**M02. Fast Pair scanning runs while a Music Centre session is being set up or retried**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs`

- **Fixed** in `6daaba9`. The scan pauses from the moment a channel opens until the device has gone.

<a id="m03"></a>
**M03. The device page opens on the Connections tab instead of the first**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs`

- **Fixed** in `6daaba9`. It opens on the first tab.

<a id="m06"></a>
**M06. A question the device asks at the end of set-up was never answered**  
`src/OpenSSC/ViewModels/DeviceViewModel.cs`

- **Fixed** in `b2c6166`. It is kept and answered once the page is ready.

<a id="m07"></a>
**M07. Items of a Tandem settings tree that list each other are built again for every path**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSettingTree.cs`

- Problem: Nine items that list each other became 986,409 controls. No device is known to send such a tree.
- **Fixed** in `aa89da0`. Each item is shown once.

<a id="m08"></a>
**M08. An opening message that is cut short still changes the protocol version**  
`src/OpenSSC.Core/MusicCentre/Tandem/TandemSession.cs`

- Problem: The version decides how a source is picked, so a damaged message could change what is sent afterwards.
- **Fixed** in `aa89da0`. Nothing in the message counts until all of it has been read.

<a id="m09"></a>
**M09. A device isn't listed when Windows can't open its Bluetooth LE side** (suspected)  
`src/OpenSSC.Bluetooth/Discovery/PairedDeviceWatcher.cs`

- Problem: An error from Windows at that moment ended the step before the device was reported, and it stayed missing until OpenSSC was started again.
- **Fixed** in `3343952`. The device is listed without its LE side, and the next change to that side tries again. Not tried with Windows.

<a id="m10"></a>
**M10. A Bluetooth LE channel that opens as the attempt runs out of time is never closed** (suspected)  
`src/OpenSSC.Bluetooth/Discovery/PairedSonyDevice.cs`

- Problem: The forgotten channel asks Windows to keep the link up.
- **Fixed** in `3343952`. It is closed. Not tried with Windows.

<a id="m11"></a>
**M11. A device that hangs while OpenSSC exits takes up the time for the others**  
`src/OpenSSC/Services/DeviceRegistry.cs`

- Problem: Devices were let go one after the other, within 5 seconds in all, or 2 when Windows signs out.
- **Fixed** in `3343952`. All are let go at once.

<a id="m12"></a>
**M12. A pairing waits for an answer about its number after the pop-up was dismissed**  
`src/OpenSSC/ViewModels/NearbyDeviceViewModel.cs`

- Problem: The question appeared in a hidden window. Until the pairing gave up, no other device was offered.
- **Fixed** in `3343952`. The answer is no.

## Protocol questions

Changing any of these would change what is sent to a device, so nothing was changed. Each needs a recorded session or a test on the device.

1. What should OpenSSC send (`0F 00`) after a Tandem device has started over?
2. Which sequence bit does a device expect after a message that was given up?
3. Two settings that share one message: a second change made before the device has reported the first one sends the old value of the first. May OpenSSC fill in the value it sent last?
4. GATT: is the length read from the device an upper limit next to the negotiated size?
5. How many choices does a list setting that the device describes have? OpenSSC offers at least four.
6. Noise control layout `14`: going to ambient sound and back sends strength `02`, although the card still shows the strength chosen before. Layout `16` keeps it.
7. Generation 1 ambient level 0: OpenSSC limits the level to 1 to 20 and shows a reported 0 as 10.
