# Recorder design (Windows)

## Solution layout

`SopRecorder.Core` is `net10.0` so the session model, the record/pause/stop state machine, the crash-recovery folder rule, and hotkey settings can be tested on Linux. `SopRecorder.App` is `net10.0-windows` (WPF) and builds on Linux because `Directory.Build.props` sets `EnableWindowsTargeting`. The app runs on Windows only.

```
recorder/
├── SopRecorder.sln
├── global.json                 # .NET 10 SDK feature band (10.0.400, rollForward latestFeature)
├── Directory.Build.props       # nullable on, nullable warnings as errors, EnableWindowsTargeting
├── src/
│   ├── SopRecorder.App/        # tray, hotkeys, badge, machine probe, mouse hook, GDI capture, FlaUI lookup
│   └── SopRecorder.Core/       # Session/, Config/, Coordinates/, Capture/ (click pipeline, testable without Windows)
└── tests/SopRecorder.Tests/    # xUnit, net10.0, references Core
```

`Capture/` in Core is the hook-to-event mapping, name fallback, rapid-click reuse, edge clamp, and label source, behind `IClickContextProbe`, `IWindowCapturer`, and `IElementLookup`. The Win32 implementations are `Hooks/LowLevelMouseHook.cs`, `Capture/GdiScreenCapturer.cs`, `Capture/FlaUiElementLookup.cs`, and `Capture/Win32ClickContextProbe.cs`. Still to come: keyboard hook, `Typing/`, `Upload/`, the blocklist, and a settings window.

**Packages:** `H.NotifyIcon.Wpf` 2.4.1 supplies the tray icon (WPF has no tray control). `FlaUI.UIA3` 5.0.0 does the element lookup (newest stable on NuGet; it targets `net8.0-windows`, which `net10.0-windows` consumes). It brings `System.Drawing.Common`, which encodes the GDI bitmap on the worker thread. Session JSON uses `System.Text.Json` from the shared framework (source generator); Core does not add a package reference for it. The test project references `Microsoft.NET.Test.Sdk`, `xunit`, and `xunit.runner.visualstudio`.

## Threading model (important)

```
Hook thread (message loop)          Worker thread                     Writer
─────────────────────────           ─────────────                     ──────
WH_MOUSE_LL callback ──enqueue──▶   UIA FromPoint(x,y)          ──▶   PNG + event → events.ndjson
  (copy x,y,button,time,            Screenshot (see timing)
   foreground hwnd) return fast     Build event record
WH_KEYBOARD_LL callback ─enqueue─▶  TypingAggregator
```

- Windows removes hooks whose callbacks are slow (`LowLevelHooksTimeout`). Callbacks only copy data into a `Channel<RawMouseInput>` and return.
- The hook thread needs its own message loop (`GetMessage` loop). `LowLevelMouseHook` is that thread. `OnMouse` copies x, y, the button message, `DateTimeOffset.UtcNow`, and the foreground hwnd (`GetForegroundWindow`), then `TryWrite`s. It does not call UI Automation, BitBlt, or the disk.
- The worker is a single consumer (`ClickCaptureProcessor`), so events stay in order. The hook is installed on Record and Resume, and removed on Pause, Stop, and Quit.

## Screenshot timing

The screenshot must show the screen **before** the click changes it (the button visible, the menu still closed).

- Take the screenshot on **mouse-down**, as fast as possible. Do it first on the worker, *before* the UIA lookup. The lookup uses the original mouse-down point, not a clamped one.
- If the element is gone, or the lookup exceeds ~300 ms, keep the event with `labelSource: "none"`. The vision fallback will label it from the screenshot.
- Rapid clicks (< 150 ms apart): reuse the previous screenshot if the root window hasn't changed. The gap is between consecutive clicks. At 150 ms, or when the window changes, capture again. Reuse keeps the same PNG and the same `captureBounds`.
- A click on the exclusive right or bottom edge of a monitor (one pixel outside `Bounds`) is clamped onto the last pixel. A click farther outside uses a full virtual-screen capture. The event is kept either way, and `ScreenshotCoordinates` is only given a point inside the rectangle it checks.

**Capture target:** the window under the cursor (`WindowFromPoint` → root owner), cropped to its bounds. Fall back to the full monitor for full-screen, layered (`WS_EX_LAYERED`), or zero-size windows. Exclude the recorder's own badge window (`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE = 0x11)`). The badge does this when its window is created. If the call fails, the badge stays on screen. A click-through badge is not the click target; the window under it is.

**API:** GDI `BitBlt` from the screen DC (`SRCCOPY | CAPTUREBLT`), then PNG. The screen DC is the composed desktop, so DWM-drawn windows are included. `Windows.Graphics.Capture` is not used. Exclusive-fullscreen DirectX can still come out black.

**Mouse buttons:** left-down → `click`. Right-down → `rightClick`. A second left-down inside the system double-click time and distance, or `WM_LBUTTONDBLCLK`, → `doubleClick` (the first event stays `click`). **Known limit (M1):** middle-button and X-button clicks are dropped. They are not stored.

## Element inspection

```csharp
var el = automation.FromPoint(new Point(x, y));
// collect: Name, ControlType, AutomationId, ClassName, BoundingRectangle, IsPassword
// parentChain: checks up to 4 ancestors and keeps the named ones
```

- Wrap in a timeout (≈300 ms) on a dedicated STA thread (`FlaUiElementLookup`). Some apps hang UIA calls. The worker stops waiting and keeps the click; it does not start a second UIA call on top of a hung one.
- If `Name` is empty, try in this order: `LegacyIAccessible.Name` (accName), `HelpText`, the name of the labeling element (`LabeledBy`), then the first named child. Otherwise set `labelSource: "none"`. The element is still stored when it was found.
- The Value pattern, text pattern, and LegacyIAccessible value (accValue) are never read. `isPassword` is stored from the UIA property. A password field's typed text is not read through those patterns. UIA `Name` on some edits is already the field's current text; that string is what the fallbacks resolve, including LegacyIAccessible.Name, HelpText, LabeledBy, and the first named child.
- Approved rule: `element.name` is blanked when `isPassword` is true (passwords are never captured). The clear runs after the whole fallback chain, before the event is written to `events.ndjson` and again when `session.json` is built, including crash recovery. That same string is removed from `parentChain`. An Edit that is not a password field keeps its name.
- `parentChain` checks up to 4 ancestors and keeps the named ones (nearest first). List items, tree items, and menu items also record the immediate parent's name, using the same fallbacks when the parent's `Name` is empty.
- **Chromium / Edge:** `FromPoint` is the UIA client those browsers look for. Toolbar, tabs, and menus are available immediately. Page DOM names appear once Chromium has activated accessibility, often on that call or the next. The recorder does not set the system screen-reader flag. If a page has no names, start the browser with `--force-renderer-accessibility`.
- **Elevated targets:** if the foreground or clicked process is elevated and the recorder isn't, UIA returns nothing. Detect it (`OpenProcessToken` + `TokenElevation`), and show a one-time toast per process id: "This app runs as admin. Restart the recorder as admin to capture it." The click is still stored with `labelSource: "none"`.

## Keyboard / typing

- **Key combos** (any key with Ctrl, Alt or Win held; F-keys; Enter; Esc; Tab) → `keyCombo` event, e.g. `"Ctrl+S"`. These are safe to record.
- **Plain characters** → `TypingAggregator`, keyed by the focused element (UIA `FocusedElement` at the first keystroke):
  - It flushes one `type` event on focus change, click, Enter/Tab, or 3 s idle.
  - The event stores the element info and `charCount`, and **not the text** unless `captureTypedText` is on.
  - `SessionWriter` does not read that setting. It rejects a non-null `text`, and crash recovery writes `text: null`, so a session folder produced here cannot contain typed text. `charCount` is not a `session.json` field (SPEC §6) and is not written.
  - If the focused element `IsPassword` is true, the text is never stored, whatever the setting.
- Shift/Caps state isn't needed when the text isn't stored.

## Ignore list

- Clicks on the recorder's own windows (tray menu, badge, hotkey window): same process, and not click-through. Settings is not built yet; the same process check will cover it.
- Processes in the blocklist (default: `KeePass.exe`, `1Password.exe`, `Bitwarden.exe`, `LastPass.exe`). Clicks there are dropped and the badge shows "Paused (blocked app)". Not implemented yet.
- Clicks on the taskbar or desktop are **kept** (users switch apps that way) but tagged `window.process = "explorer.exe"`.

## Session lifecycle

What the tray does now:

1. **Record:** `RecordingSession` moves Idle → Recording and calls `SessionWriter.StartAsync` for `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\`. That creates `shots/` and appends one header line to `events.ndjson` (`schemaVersion`, `sessionId`, `recorderVersion`, `startedAt`, `machine`, `endedAt: null`, `events: []`). `session.json` is not created yet. The mouse hook is installed after the session is open. Each click while Recording is a line in `events.ndjson` (the writer assigns `index` from 1) and, unless a rapid click reuses the previous file, the next `shots/NNNN.png`. `text` is always null.
2. **Pause/Resume:** Recording ↔ Paused. The hook is removed on pause and installed again on resume. No `pause` marker is written (`pause` is not a SPEC §6 event type). Clicks while paused are not screenshotted and not appended.
3. **Stop:** the hook is removed first and clicks already queued are written, then `events.ndjson` is read and `session.json` is written (temp file in the same directory, then rename). `endedAt` is the stop time. Quit while a session is active does the same, then exits. Zip, upload, and the "Processing…" toast are a later ticket.
4. **Crash safety:** on startup, recover each direct child of the sessions folder that has `events.ndjson` but no `session.json`. Skip a folder that already has `session.json`, and do not report that skip as an error. Recovery drops a truncated last line, keeps every earlier line, and publishes `session.json` with the same atomic rename. **Decided:** a session rebuilt by crash recovery stores `endedAt` = null. No end time is invented — not the last event's `t`, and not the time recovery runs. A header-only log recovers as an empty event list. If recovery fails, the app shows a tray notice and still starts.

Screenshot bytes from the caller are saved as `shots/0001.png`, `shots/0002.png`, … and are not decoded or annotated. Highlights are not drawn into the PNG.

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
