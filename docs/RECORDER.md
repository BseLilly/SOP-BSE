# Recorder design (Windows)

## Solution layout

What is in the repo today (T-002 scaffold). `SopRecorder.Core` is `net10.0` so coordinate math, models and typing grouping can be tested on Linux. `SopRecorder.App` is `net10.0-windows` and builds on Linux because `Directory.Build.props` sets `EnableWindowsTargeting`.

```
recorder/
├── SopRecorder.sln
├── global.json                 # .NET 10 SDK feature band (10.0.400, rollForward latestFeature)
├── Directory.Build.props       # nullable on, nullable warnings as errors, EnableWindowsTargeting
├── src/
│   ├── SopRecorder.App/        # WPF tray app. Placeholder: no main window, ShutdownMode OnExplicitShutdown
│   │   ├── App.xaml
│   │   └── app.manifest        # PerMonitorV2 DPI awareness
│   └── SopRecorder.Core/       # platform-neutral (models, coordinate math, typing grouping)
└── tests/SopRecorder.Tests/    # xUnit, net10.0, references Core
```

`Session/` (models matching `session.json`, `SessionWriter`) and `Coordinates/` (`ScreenshotCoordinates`) are in Core. These Core folders are still added with the features that need them: `Hooks/` (MouseHook, KeyboardHook), `Capture/` (ElementInspector, ScreenCapturer), `Typing/` (TypingAggregator), `Upload/` (UploadQueue, ApiClient), `Config/` (Settings, Blocklist). The settings window and recording badge land in `SopRecorder.App` the same way.

**Packages (not referenced yet):** `FlaUI.UIA3`, `H.NotifyIcon.Wpf` (tray). Session JSON uses `System.Text.Json` from the shared framework (source generator); Core does not add a package reference for it. The test project references `Microsoft.NET.Test.Sdk`, `xunit` and `xunit.runner.visualstudio`.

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

**Capture target:** the window under the cursor (`WindowFromPoint` → root owner), cropped to its bounds. Fall back to the full monitor for full-screen, layered or zero-size windows. Exclude the recorder's own badge window (`SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)`).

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

1. **Record:** create `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\` and `shots/`. Append one header line to `events.ndjson` (`schemaVersion`, `sessionId`, `recorderVersion`, `startedAt`, `machine`, `endedAt: null`, `events: []`). `session.json` is not created yet. Start the hooks.
2. **Each event:** append one JSON line to `events.ndjson` and flush it. The writer assigns `index` starting at 1. Screenshot bytes from the caller are saved as `shots/0001.png`, `shots/0002.png`, … and are not decoded or annotated. **Pause/Resume** (unhook / rehook, `{"type":"pause"}` marker) is still the intended lifecycle; `pause` is not a SPEC §6 `type`, so the writer does not emit it.
3. **Stop:** flush typing (typing aggregation is a later ticket), read `events.ndjson`, write the final `session.json` (full temp file in the same directory, then rename), zip it, enqueue the upload, show a toast "Processing… open in browser" with a link. `endedAt` is the stop time.
4. **Crash safety:** on startup, recover any folder that has `events.ndjson` but no `session.json`. Recovery drops a truncated last line, keeps every earlier line, and publishes `session.json` with the same atomic rename. `endedAt` is null (`CrashRecoveryEndedAt`): the recording never stopped. A header-only log recovers as an empty event list.

`events.ndjson` is the crash log. SPEC §6's folder is `session.json` plus `shots/`; the log is not part of that document.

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

## DPI and multiple monitors

- The manifest declares Per-Monitor V2, so hook coordinates and UIA bounds are both in physical pixels.
- Store `monitor.scale` for each monitor in the session header (1 = 100%, 1.25 = 125%, 1.5 = 150%, 2 = 200%, or another positive finite factor).
- Bounds arrays are `[x, y, width, height]` in physical pixels. The SPEC element example `[1170, 372, 80, 30]` is a width and height.
- `shot.click` = virtual-screen point minus the capture origin (`ScreenshotCoordinates.ToScreenshotPixel`). Use the monitor bounds when the shot is the whole monitor. The scale is stored and is not multiplied or divided in, including at 100/125/150/200%. A monitor left of or above the primary has a negative origin; the subtraction still uses that origin. The right and bottom edges of a monitor are exclusive so adjacent displays do not both claim the shared edge.
