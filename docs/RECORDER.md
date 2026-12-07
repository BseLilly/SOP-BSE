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

These Core folders are added with the features that need them, not in the scaffold: `Hooks/` (MouseHook, KeyboardHook), `Capture/` (ElementInspector, ScreenCapturer), `Session/` (SessionWriter, models matching session.json), `Typing/` (TypingAggregator), `Upload/` (UploadQueue, ApiClient), `Config/` (Settings, Blocklist). The settings window and recording badge land in `SopRecorder.App` the same way.

**Packages (not referenced yet):** `FlaUI.UIA3`, `H.NotifyIcon.Wpf` (tray), `System.Text.Json`. The test project references `Microsoft.NET.Test.Sdk`, `xunit` and `xunit.runner.visualstudio`.

## Threading model (important)

```
Hook thread (message loop)          Worker thread                     Writer
─────────────────────────           ─────────────                     ──────
WH_MOUSE_LL callback ──enqueue──▶   UIA FromPoint(x,y)          ──▶   PNG + event → session.json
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
  - If the focused element `IsPassword` is true, the text is never stored, whatever the setting.
- Shift/Caps state isn't needed when the text isn't stored.

## Ignore list

- Clicks on the recorder's own windows (tray menu, badge, settings).
- Processes in the blocklist (default: `KeePass.exe`, `1Password.exe`, `Bitwarden.exe`, `LastPass.exe`). Clicks there are dropped and the badge shows "Paused (blocked app)".
- Clicks on the taskbar or desktop are **kept** (users switch apps that way) but tagged `window.process = "explorer.exe"`.

## Session lifecycle

1. **Record:** create `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\`, write the `session.json` header, start the hooks.
2. **Pause/Resume:** unhook / rehook; add a `{"type":"pause"}` marker event.
3. **Stop:** flush typing, write the final `session.json` (atomic write: temp file + rename), zip it, enqueue the upload, show a toast "Processing… open in browser" with a link.
4. Crash safety: append events to `events.ndjson` as they happen, and build `session.json` on Stop. On startup, recover any folder that has `events.ndjson` but no `session.json`.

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
- Store `monitor.scale` for each monitor in the session header.
- `shot.click` = screen point minus `shot.captureBounds` origin. Unit-test this with negative-origin monitors (monitor to the left of the primary).
