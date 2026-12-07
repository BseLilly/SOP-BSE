# Recorder design (Windows)

## Solution layout

`SopRecorder.Core` is `net10.0` so the session model, the record/pause/stop state machine, the crash-recovery folder rule, and hotkey settings can be tested on Linux. `SopRecorder.App` is `net10.0-windows` (WPF) and builds on Linux because `Directory.Build.props` sets `EnableWindowsTargeting`. The app runs on Windows only.

```
recorder/
├── SopRecorder.sln
├── global.json                 # .NET 10 SDK feature band (10.0.400, rollForward latestFeature)
├── Directory.Build.props       # nullable on, nullable warnings as errors, EnableWindowsTargeting
├── src/
│   ├── SopRecorder.App/        # tray icon, hotkeys, recording badge, Windows machine probe. app.manifest is PerMonitorV2
│   └── SopRecorder.Core/       # Session/ (models, writer, state machine, recovery scan), Config/ (hotkeys), Coordinates/
└── tests/SopRecorder.Tests/    # xUnit, net10.0, references Core
```

Not in the repo yet: `Hooks/`, `Capture/`, `Typing/`, `Upload/`, the blocklist, and a settings window.

**Packages:** `H.NotifyIcon.Wpf` 2.4.1 supplies the tray icon (WPF has no tray control). Session JSON uses `System.Text.Json` from the shared framework (source generator); Core does not add a package reference for it. `FlaUI.UIA3` is not referenced yet. The test project references `Microsoft.NET.Test.Sdk`, `xunit`, and `xunit.runner.visualstudio`.

## Threading model (important)

```
Hook thread (message loop)          Worker thread                     Writer
─────────────────────────           ─────────────                     ──────
WH_MOUSE_LL callback ──enqueue──▶   UIA FromPoint(x,y)          ──▶   PNG + event → events.ndjson
  (copy x,y,button,time,            Screenshot (see timing)
   foreground hwnd) return fast     Build event record
WH_KEYBOARD_LL callback ─enqueue─▶  TypingAggregator
```

- Windows removes hooks whose callbacks are slow (`LowLevelHooksTimeout`). Callbacks only copy data into a `Channel<RawInput>` and return.
- The hook thread needs its own message loop (`GetMessage` loop or the WPF dispatcher thread dedicated to hooks).
- The worker is a single consumer, so events stay in order.

## Screenshot timing

The screenshot must show the screen **before** the click changes it (the button visible, the menu still closed).

- Take the screenshot on **mouse-down**, as fast as possible. Do it first on the worker, *before* the UIA lookup.
- UIA lookup uses the mouse-down point. If the element is gone by the time of the lookup (the window closed), keep the event with `labelSource: "none"`; the vision fallback will label it from the screenshot.
- Rapid clicks (< 150 ms apart): reuse the previous screenshot if the window hasn't changed.

**Capture target:** the window under the cursor (`WindowFromPoint` → root owner), cropped to its bounds. Fall back to the full monitor for full-screen, layered or zero-size windows. Exclude the recorder's own badge window (`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE = 0x11)`). The badge does this when its window is created. If the call fails, the badge stays on screen.

**API:** start with GDI `BitBlt`/`CopyFromScreen` (simple and fast enough). Move to `Windows.Graphics.Capture` if GPU-rendered apps come out black.

## Element inspection

```csharp
var el = automation.FromPoint(new Point(x, y));
// collect: Name, ControlType, AutomationId, ClassName, BoundingRectangle, IsPassword
// parentChain: walk up to 4 ancestors using ControlViewWalker, keep named ones
```

- Wrap in a timeout (≈300 ms). Some apps hang UIA calls.
- If `Name` is empty, try in this order: `LegacyIAccessible.Name`, `HelpText`, the name of the labeling element (`LabeledBy`), then the first named child. Otherwise set `labelSource: "none"`.
- For list items, tree items and menu items, record the parent's name (it's needed for "Select X from Y").
- **Elevated targets:** if the foreground process is elevated and the recorder isn't, UIA returns nothing. Detect it (`OpenProcessToken` + `TokenElevation`), and show a one-time toast: "This app runs as admin. Restart the recorder as admin to capture it."

## Keyboard / typing

- **Key combos** (any key with Ctrl, Alt or Win held; F-keys; Enter; Esc; Tab) → `keyCombo` event, e.g. `"Ctrl+S"`. These are safe to record.
- **Plain characters** → `TypingAggregator`, keyed by the focused element (UIA `FocusedElement` at the first keystroke):
  - It flushes one `type` event on focus change, click, Enter/Tab, or 3 s idle.
  - The event stores the element info and `charCount`, and **not the text** unless `captureTypedText` is on.
  - `SessionWriter` does not read that setting. It rejects a non-null `text`, and crash recovery writes `text: null`, so a session folder produced here cannot contain typed text. `charCount` is not a `session.json` field (SPEC §6) and is not written.
  - If the focused element `IsPassword` is true, the text is never stored, whatever the setting.
- Shift/Caps state isn't needed when the text isn't stored.

## Ignore list

- Clicks on the recorder's own windows (tray menu, badge, settings).
- Processes in the blocklist (default: `KeePass.exe`, `1Password.exe`, `Bitwarden.exe`, `LastPass.exe`). Clicks there are dropped and the badge shows "Paused (blocked app)".
- Clicks on the taskbar or desktop are **kept** (users switch apps that way) but tagged `window.process = "explorer.exe"`.

## Session lifecycle

What the tray does now:

1. **Record:** `RecordingSession` moves Idle → Recording and calls `SessionWriter.StartAsync` for `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\`. That creates `shots/` and appends one header line to `events.ndjson` (`schemaVersion`, `sessionId`, `recorderVersion`, `startedAt`, `machine`, `endedAt: null`, `events: []`). `session.json` is not created yet. Hooks are not installed yet.
2. **Pause/Resume:** Recording ↔ Paused. State only. The log is not modified, and no `pause` marker is written (`pause` is not a SPEC §6 event type).
3. **Stop:** from Recording or Paused, read `events.ndjson` and write `session.json` (temp file in the same directory, then rename). `endedAt` is the stop time. With no input capture yet, `events` is empty. Quit while a session is active stops it the same way, then exits. Zip, upload, and the "Processing…" toast are a later ticket.
4. **Crash safety:** on startup, recover each direct child of the sessions folder that has `events.ndjson` but no `session.json`. Skip a folder that already has `session.json`, and do not report that skip as an error. Recovery drops a truncated last line, keeps every earlier line, and publishes `session.json` with the same atomic rename. **Decided:** a session rebuilt by crash recovery stores `endedAt` = null. No end time is invented — not the last event's `t`, and not the time recovery runs. A header-only log recovers as an empty event list. If recovery fails, the app shows a tray notice and still starts.

When events are appended later, each one is a line in `events.ndjson`, flushed as it is written. The writer assigns `index` starting at 1. Screenshot bytes from the caller are saved as `shots/0001.png`, `shots/0002.png`, … and are not decoded or annotated. This ticket does not append events.

`events.ndjson` is the crash log. SPEC §6's folder is `session.json` plus `shots/`; the log is not part of that document.

## Tray, hotkeys, and badge

The app is a tray process (`ShutdownMode` is `OnExplicitShutdown`, no main window). `H.NotifyIcon.Wpf` hosts the tray icon. The icon is a circle drawn in code: grey when idle, red for the whole active session (recording or paused), so pause does not look like idle. The menu is Record, Pause or Resume, Stop, Open sessions folder, and Quit. Items that do not apply to the current state are disabled.

Hotkeys default to `Ctrl+Shift+R` (record/stop) and `Ctrl+Shift+P` (pause/resume). `Ctrl+Shift+R` starts from Idle and stops from Recording or Paused. `Ctrl+Shift+P` does nothing while Idle. They are read from `%LOCALAPPDATA%\SopRecorder\settings.json` when that file exists (`hotkeyRecord`, `hotkeyPause`). A missing file uses the defaults. There is no settings window. If `RegisterHotKey` fails, the app shows a tray notification and keeps running; the menu still works.

While the session is recording, an always-on-top badge reads `● Recording`. While paused it reads `Paused`. It is hidden when stopped. The window is click-through (`WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`) and excluded from capture with `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE = 0x11)`. If that call fails, the badge stays on screen (recording has to stay visible) and a tray notification says it could not be hidden from screenshots.

`machine.os` in the header is `Windows {major}.{minor}.{build}`, plus the registry value `DisplayVersion` when it looks like `23H2`. `machine.monitors` come from the current displays: bounds in physical pixels, scale = effective DPI / 96. If the DPI call fails, that monitor's scale is stored as 1. The primary monitor is id 0.

## Upload

- Auth for v1: the user pastes a personal API token from the web app (Settings → Recorder token). Device-code sign-in comes later.
- `UploadQueue` retries with backoff and survives restarts (it scans the sessions folder for `upload.pending` markers).
- Flow: `POST /api/recordings` → presigned PUT of the zip → `POST /api/recordings/{id}/complete`. See `API_AND_DATA.md`.
- Local copies are deleted 7 days after a successful upload (configurable).

## Settings (`%LOCALAPPDATA%\SopRecorder\settings.json`)

```json
{
  "apiBaseUrl": "https://sop.example.com",
  "hotkeyRecord": "Ctrl+Shift+R",
  "hotkeyPause": "Ctrl+Shift+P",
  "blocklist": ["KeePass.exe", "1Password.exe"],
  "keepLocalDays": 7,
  "screenshotFormat": "png"
}
```
`captureTypedText` is **not** a local setting. It comes from the workspace (API) so users can't turn it on by themselves.

The tray reads `hotkeyRecord` and `hotkeyPause` only. Other keys in this file are not applied yet. A missing file, or a hotkey value that is not a modifier plus a key, uses the default for that hotkey. The app does not write the file. A hotkey string is modifiers (`Ctrl` / `Control`, `Shift`, `Alt`, `Win` / `Windows`) and one key (`A`–`Z`, `0`–`9`, or `F1`–`F24`), joined with `+`. At least one modifier is required.

## DPI and multiple monitors

- The manifest declares Per-Monitor V2, so hook coordinates and UIA bounds are both in physical pixels.
- Store `monitor.scale` for each monitor in the session header (1 = 100%, 1.25 = 125%, 1.5 = 150%, 2 = 200%, or another positive finite factor).
- Bounds arrays are `[x, y, width, height]` in physical pixels. The SPEC element example `[1170, 372, 80, 30]` is a width and height.
- `shot.click` = virtual-screen point minus the capture origin (`ScreenshotCoordinates.ToScreenshotPixel`). Use the monitor bounds when the shot is the whole monitor. The scale is stored and is not multiplied or divided in, including at 100/125/150/200%. A monitor left of or above the primary has a negative origin; the subtraction still uses that origin. The right and bottom edges of a monitor are exclusive so adjacent displays do not both claim the shared edge.
