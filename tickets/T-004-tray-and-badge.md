# T-004: Tray app, Record/Pause/Stop, recording badge

**Milestone:** M1   **Status:** In review   **Depends on:** T-003 (merged)

## Goal

The recorder runs as a tray app that can start, pause, and stop a session using SessionWriter. While a session is active, the user can always see that recording is on. No input is captured yet.

## Read first

- CLAUDE.md
- AGENTS.md
- SPEC.md §5.1 and §8
- docs/RECORDER.md
- docs/PRIVACY_SECURITY.md

## Scope

- Do: tray icon in SopRecorder.App using H.NotifyIcon.Wpf (approved package; use current stable, justify in PR body). Menu: Record, Pause/Resume, Stop, Open sessions folder, Quit. Icon grey when idle, red when recording (generate simple icons; no external image assets with licensing issues — drawing them in code or committing tiny self-made .ico files is fine). Menu items enabled/disabled per state.
- Do: global hotkeys Ctrl+Shift+R (record/stop toggle) and Ctrl+Shift+P (pause/resume), read from settings with these defaults (use whatever settings mechanism docs/RECORDER.md describes; if none, a minimal settings record in Core with these defaults loaded from %LOCALAPPDATA%\SopRecorder\settings.json if present — do not build a settings window). If RegisterHotKey fails, show a tray notice (balloon/notification) instead of crashing.
- Do: always-on-top, click-through "● Recording" badge ("Paused" while paused), shown for the whole active session. Click-through via WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE. Exclude from capture with SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE = 0x11). Hide it when stopped. If SetWindowDisplayAffinity fails (older Windows), keep showing the badge (privacy: badge must be visible) and note it.
- Do: Record calls SessionWriter.StartAsync under %LOCALAPPDATA%\SopRecorder\sessions. Stop calls StopAsync and writes session.json. Quit while recording stops cleanly first. Pause/Resume changes state only (no input captured yet); do not add schema fields or pause markers to the log.
- Do: startup scan calls RecoverAsync for folders that have events.ndjson but no session.json. Skip folders that already have session.json without showing an error. A failed recovery should not crash startup (show a tray notice).
- Do: put the session state machine (Idle/Recording/Paused, valid transitions) in Core, with xUnit tests. Put the recovery-scan selection rule (which folders need recovery) in Core too so it's testable on Linux. Keep Win32 and WPF code in App.
- Don't: mouse/keyboard hooks, UIA, screenshots, blocklist, settings window, auto-start at login, upload, installer or signing.
- Don't: change the session.json schema or persist any typed text.

## Acceptance check

- [x] `cd recorder && dotnet build && dotnet test` passes with 0 warnings on Linux
- [x] CI green on windows-latest on the PR: https://github.com/BseLilly/SOP-BSE/actions/runs/47905729781
- [x] New tests cover state machine transitions (including invalid ones) and the recovery scan skip rule
- [x] Manual steps written below for the user

## Notes from PM

User approved privacy defaults: visible badge at all times while recording, no auto-start, no typed text. The user runs the manual check on their Windows PC.

EndedAt on crash recovery is a final decision (ADR to follow): sessions rebuilt by crash recovery store `endedAt` = null. No end time is invented.

## Manual check (for the user)

1. Install the .NET 10 SDK.
2. Clone the repo, open a terminal, and go to the `recorder` folder.
3. Run `dotnet run --project src/SopRecorder.App`.
4. A grey icon appears in the tray (by the clock). Click it.
5. Choose Record. The icon turns red, and a small "● Recording" label stays on top of other windows. Clicks pass through it.
6. Choose Pause. The label changes to "Paused". The icon stays red.
7. Choose Resume. The label goes back to "● Recording".
8. Choose Stop. The label disappears and the icon turns grey.
9. Open `%LOCALAPPDATA%\SopRecorder\sessions`. There is a new `session-...` folder. `session.json` has an `endedAt` time and `"events": []`. `events.ndjson` is there too. Nothing in the folder is typed text.
10. Choose Record again, then press Win+Shift+S and snip the screen. The "● Recording" label should not be in the picture. If Windows is too old to hide it, the app shows a tray notice and leaves the label on screen on purpose.
11. Ctrl+Shift+R starts and stops. Ctrl+Shift+P pauses and resumes. Quit from the tray menu while a recording is running. The session folder should still get a `session.json`.

The GitHub Actions artifact `SopRecorder` is a published build. `SopRecorder.App.exe` is inside it. It needs the .NET 10 desktop runtime. `dotnet run` above is the straightforward way to try it.

## Handoff — T-004

**Result:** Done

### What changed

- `SopRecorder.Core` session state machine: Idle, Recording, Paused. Record, Pause, Resume, and Stop. Invalid commands throw and leave the phase unchanged. Ctrl+Shift+R maps to record from Idle and stop from Recording or Paused. Ctrl+Shift+P maps to pause or resume, and does nothing while Idle. Menu enablement and the badge strings (`● Recording`, `Paused`, hidden when idle) live next to the transitions.
- `RecordingSession` calls `SessionWriter.StartAsync` / `StopAsync`. Pause and resume only change phase. They do not write a pause marker or any other log line. Quit's stop path is `StopAsync`, which writes `session.json`.
- `RecoveryScan` selects direct child folders that have `events.ndjson` and no `session.json`. A folder that already has `session.json` is not selected and is not an error. `RecoverPendingAsync` calls `SessionWriter.RecoverAsync` and returns failures instead of throwing, so startup can show a notice. `OperationCanceledException` still propagates.
- `Config`: `RecorderPaths`, `HotkeyChord`, `RecorderSettings`. Missing `settings.json` uses Ctrl+Shift+R and Ctrl+Shift+P. Only `hotkeyRecord` and `hotkeyPause` are read. Other keys in the file are ignored. A bad hotkey falls back to that chord's default and produces a notice. The app does not write the file.
- `CrashRecoveryEndedAt`: wording now states the decision. Sessions rebuilt by crash recovery store `endedAt` = null. No end time is invented.
- `SopRecorder.App`: tray menu (Record, Pause or Resume, Stop, Open sessions folder, Quit) via H.NotifyIcon.Wpf. Grey circle when idle, red circle for the whole active session, drawn in code (no image asset). Global hotkeys. If `RegisterHotKey` fails, a tray balloon is shown and the app stays up. Always-on-top click-through badge at the top of the primary work area, hidden when stopped. Extended styles are `WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`. `SetWindowDisplayAffinity(0x11)` excludes it from capture. If that call fails, the badge stays up and a tray notice says so. Record uses `%LOCALAPPDATA%\SopRecorder\sessions`. Startup recovery runs before the tray is shown. Quit stops an active session, then exits.
- Workflow uploads a framework-dependent `dotnet publish` of the app as artifact `SopRecorder` (`SopRecorder.App.exe` plus its dlls).

Package added: `H.NotifyIcon.Wpf` 2.4.1. WPF has no tray icon. This is the current stable (2.4.2 and 2.5.0 are prerelease as of 2026-12-07). It targets `net10.0-windows7.0`. MIT. It brings `H.NotifyIcon` and `H.GeneratedIcons.System.Drawing` (System.Drawing.Common) so the tray can take a `System.Drawing.Icon`.

### Acceptance check results

Linux, SDK 10.0.404 (`dotnet-install.sh --channel 10.0`). `dotnet --version` from `recorder/`:

```
10.0.404
```

`cd recorder && dotnet build && dotnet test` — exit 0.

```
  Determining projects to restore...
  All projects are up-to-date for restore.
  SopRecorder.Core -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.Core/bin/Debug/net10.0/SopRecorder.Core.dll
  SopRecorder.Tests -> /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll
  SopRecorder.App -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.App/bin/Debug/net10.0-windows/SopRecorder.App.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:01.13
  Determining projects to restore...
  All projects are up-to-date for restore.
  SopRecorder.Core -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.Core/bin/Debug/net10.0/SopRecorder.Core.dll
  SopRecorder.Tests -> /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll
Test run for /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll (.NETCoreApp,Version=v10.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:    50, Skipped:     0, Total:    50, Duration: 107 ms - SopRecorder.Tests.dll (net10.0)
```

The test host also prints: `VSTEST_ARTIFACTS_DIRECTORY environment variable was not found... outdated Microsoft.NET.Test.Sdk`. That line is not a compiler warning. `dotnet build` reports 0 Warning(s). The same test SDK was already on the project. `dotnet test` runs `SopRecorder.Tests.dll` only.

Release build on Linux also reports 0 Warning(s) and 0 Error(s). The WPF app is not run here.

- [x] State machine tests, including every invalid phase/command pair: `Session_state_transitions` (display name "Session state transitions"), plus unknown command, badge/menu/tray, and the two hotkey toggles.
- [x] Recovery skip rule: `Recovery_scan_skips_folders_that_already_have_session_json`. A folder with both files is left alone (`KEEP` is unchanged). Nested folders are not selected. `Startup_recovery_writes_session_json_only_for_selected_folders` checks `endedAt` is null and that a corrupt log becomes a failure instead of a throw.
- [x] `Stop_writes_session_json_with_zero_events` pauses and resumes without changing `events.ndjson`, then stops from Paused. `session.json` has zero events, no pause marker, and the stop time.
- [x] Windows CI, `windows-latest`, success, no fix rounds: https://github.com/BseLilly/SOP-BSE/actions/runs/47905729781 (head `9f19f0b`). Build: `Build succeeded. 0 Warning(s). 0 Error(s).` Test: `Passed! - Failed: 0, Passed: 50, Skipped: 0, Total: 50` for `SopRecorder.Tests.dll`. Publish and artifact upload `SopRecorder` succeeded. `actions/checkout@v4` and `actions/upload-artifact@v4` log the Node.js 20 deprecation annotation; the job succeeded.

Manual check: not run here (no Windows desktop). Steps are in the section above.

### Deviations from the ticket

- The tray icon stays red while paused, not only while the phase is Recording. The badge text switches to "Paused". A grey icon would look idle, and the privacy rule is that an active session stays visible. The menu label is "Pause" or "Resume", not the words "Pause/Resume" together.
- If `GetDpiForMonitor` fails, that monitor is stored with scale 1 and recording still starts. `machine.os` is `Windows {major}.{minor}.{build}` plus the registry `DisplayVersion` when it looks like `23H2`.
- `recorderVersion` in `session.json` is the app's informational version (`1.0.0` until a version is set), not the `0.1.0` in the SPEC example.
- Startup recovery runs before the tray icon exists, so the scan cannot publish `session.json` for a session the user just started. A failed recovery still shows a tray notice and does not stop startup.
- `settings.json` keys other than the two hotkeys are not applied. No settings window, no blocklist.

### Blocked / Questions for PM

None.

### Suggested follow-ups

- Hooks, UIA, and screenshots are still not installed. Pause does not unhook anything yet, because nothing is hooked.
- Zip, upload, and the "Processing…" toast are still later.
- Blocklist and the settings window are still later. A bad hotkey notice does not echo the raw value.
- The published exe is framework-dependent. It needs the .NET 10 desktop runtime.
- `actions/checkout@v4` and `actions/upload-artifact@v4` annotated Node.js 20 on the Windows run. The job succeeded. Same note as T-002 and T-003.

### Docs updated

- `docs/RECORDER.md` — solution layout, session lifecycle (tray record/pause/stop, no pause marker, crash recovery decision), tray/hotkeys/badge, which settings keys are read, badge capture exclusion.
- `docs/TESTING.md` — state machine and recovery-scan tests.
- `CrashRecoveryEndedAt` and the `SessionWriter.RecoverAsync` comment state the decision: `endedAt` = null, no invented end time.
- `tickets/T-003-session-writer.md` — the two places that still called this a suggested or unconfirmed answer now say it is decided.
