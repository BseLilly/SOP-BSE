# Recorder design (Windows)

## Solution layout

`SopRecorder.Core` is `net10.0` so the session model, the record/pause/stop state machine, the crash-recovery folder rule, and hotkey settings can be tested on Linux. `SopRecorder.App` is `net10.0-windows` (WPF) and builds on Linux because `Directory.Build.props` sets `EnableWindowsTargeting`. The app runs on Windows only.

```
recorder/
├── SopRecorder.sln
├── global.json                 # .NET 10 SDK feature band (10.0.400, rollForward latestFeature)
├── Directory.Build.props       # nullable on, nullable warnings as errors, EnableWindowsTargeting
├── src/
│   ├── SopRecorder.App/        # tray, hotkeys, badge, machine probe, input hooks, GDI capture, FlaUI lookup
│   └── SopRecorder.Core/       # Session/, Config/, Coordinates/, Capture/ (clicks, typing, blocklist; testable without Windows)
└── tests/SopRecorder.Tests/    # xUnit, net10.0, references Core
```

`Capture/` in Core is the hook-to-event mapping, name fallback, rapid-click reuse, edge clamp, label source, typing aggregation, and key classification, behind `IClickContextProbe`, `IWindowCapturer`, `IElementLookup`, `IFocusLookup`, and `IForegroundProbe`. The Win32 implementations are `Hooks/LowLevelInputHook.cs` (mouse and keyboard on one thread), `Capture/GdiScreenCapturer.cs`, `Capture/FlaUiElementLookup.cs`, and `Capture/Win32ClickContextProbe.cs`. The process blocklist lives in `Config/ProcessBlocklist.cs` and is read from `settings.json`. Still to come: `Upload/` and a settings window.

**Packages:** `H.NotifyIcon.Wpf` 2.4.1 supplies the tray icon (WPF has no tray control). `FlaUI.UIA3` 5.0.0 does the element lookup (newest stable on NuGet; it targets `net8.0-windows`, which `net10.0-windows` consumes). It brings `System.Drawing.Common`, which encodes the GDI bitmap on the worker thread. Session JSON uses `System.Text.Json` from the shared framework (source generator); Core does not add a package reference for it. The test project references `Microsoft.NET.Test.Sdk`, `xunit`, and `xunit.runner.visualstudio`.

## Threading model (important)

```
Hook thread (message loop)          Worker thread                     Writer
─────────────────────────           ─────────────                     ──────
WH_MOUSE_LL callback ──enqueue──▶   UIA FromPoint(x,y)          ──▶   PNG + event → events.ndjson
  (copy x,y,button,time,            Screenshot (see timing)
   foreground hwnd) return fast     Build event record
WH_KEYBOARD_LL callback ─enqueue─▶  blocklist, then focus UIA    ──▶   type event (text null)
  (classify; plain keys enqueue     TypingAggregator
   a marker with no vk) return fast
```

- Windows removes hooks whose callbacks are slow (`LowLevelHooksTimeout`). Both callbacks only copy data into one `Channel<RawInput>` and return. The channel does not carry a virtual key, a scan code, or characters.
- The hook thread needs its own message loop (`GetMessage` loop). `LowLevelInputHook` is that thread and installs `WH_MOUSE_LL` and `WH_KEYBOARD_LL` together. `OnMouse` copies x, y, the button message, `DateTimeOffset.UtcNow`, and the foreground hwnd (`GetForegroundWindow`), then `TryWrite`s. `OnKeyboard` (`LowLevelInputHook.cs`) classifies the key with integer compares and `GetAsyncKeyState` (modifier bits only). A plain character is queued as a typing marker. A combo is queued as a flag plus whether it is Enter or Tab (those flush typing). Neither item contains the virtual key. The callback does not call UI Automation, BitBlt, or the disk.
- The worker is a single consumer, so clicks and keys stay in order. Both hooks are installed on Record and Resume, and removed together on Pause, Stop, and Quit. While recording, the worker also checks the foreground process about every 250 ms so the badge can follow a blocklisted app without a click. That check is not in the hook callback.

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

- Wrap in a timeout (≈300 ms) on a dedicated STA thread (`FlaUiElementLookup`). Some apps hang UIA calls. The worker stops waiting and keeps the click. The call that is already inside the target stays on that thread until it returns. For Revit, a second lookup is not started while one is still inside the process (`UiaFlightCounter`), and that hwnd is cooled down for 5 seconds after a timeout (`UiaCallGuard`). A lookup that finishes with no element does not start that cooldown. Other apps are not cooled down and are not refused a queued call.
- **Revit and CefSharp.** Revit 2024 draws its Home view with CefSharp (`libcef.dll`, `CefSharp.Core.Runtime.dll`, `chrome_elf.dll`), not WebView2. A UI Automation query into that view goes through `UIAutomationCore` and the MSAA bridge in `oleacc` and null-dereferences in `libcef` on a non-main thread, which closes Revit. The crash recorded in the field was `libcef.dll+0xF796C7` (`mov rax, [rdi]` with `rdi` 0), about two seconds after a left click on Home. The worker therefore reads the Win32 class chain before any UIA call. A click uses `WindowFromPoint` and `GetClassName`, then parents up to the root (at most 8). Focus uses `GetGUIThreadInfo` for the focused hwnd and the same walk. Neither call uses UI Automation. If the process is `Revit.exe` and any class is `Chrome_RenderWidgetHostHWND`, `Chrome_WidgetWin_0`, `Chrome_WidgetWin_1`, `CefBrowserWindow`, or `Intermediate D3D Window`, the lookup is skipped. The click is still stored with `element` null and `labelSource` `none`. A skipped focus lookup is reported as a timeout, so it does not split an open typing field. Ribbon, menu, and dialog hwnds do not use those classes, so they still get the full lookup (name, parent chain, LegacyIAccessible name). Chrome, Edge, and every other process keep that full lookup on the same window classes. The rules live in `UiaSurfacePolicy` and are covered by `UiaSurfacePolicyTests`.
- If `Name` is empty, try in this order: `LegacyIAccessible.Name` (accName), `HelpText`, the name of the labeling element (`LabeledBy`), then the first named child. Otherwise set `labelSource: "none"`. The element is still stored when it was found.
- The Value pattern, text pattern, and LegacyIAccessible value (accValue) are never read. `isPassword` is stored from the UIA property. A password field's typed text is not read through those patterns. UIA `Name` on some edits is already the field's current text; that string is what the fallbacks resolve, including LegacyIAccessible.Name, HelpText, LabeledBy, and the first named child.
- Approved rule: `element.name` is blanked when `isPassword` is true (passwords are never captured). The clear runs after the whole fallback chain, before the event is written to `events.ndjson` and again when `session.json` is built, including crash recovery. That same string is removed from `parentChain`. An Edit that is not a password field keeps its name.
- `parentChain` checks up to 4 ancestors and keeps the named ones (nearest first). List items, tree items, and menu items also record the immediate parent's name, using the same fallbacks when the parent's `Name` is empty.
- **Chromium / Edge:** `FromPoint` is the UIA client those browsers look for. Toolbar, tabs, and menus are available immediately. Page DOM names appear once Chromium has activated accessibility, often on that call or the next. The recorder does not set the system screen-reader flag. If a page has no names, start the browser with `--force-renderer-accessibility`.
- **Elevated targets:** if the foreground or clicked process is elevated and the recorder isn't, UIA returns nothing. Detect it (`OpenProcessToken` + `TokenElevation`), and show a one-time toast per process id: "This app runs as admin. Restart the recorder as admin to capture it." The click is still stored with `labelSource: "none"`.

## Keyboard / typing

Plain characters never leave the hook callback. The callback uses the virtual key only to classify the key, then drops it. The channel item is an opaque typing marker. There is no `captureTypedText` switch. `text` is always null. The Value pattern, text pattern, and LegacyIAccessible value are not read on the focus lookup either.

- **Typing** → `TypingAggregator`, keyed by the focused element (UIA `FocusedElement` on the worker, 300 ms timeout, same as a click). The Revit CefSharp skip in Element inspection applies to this call: a Home-view focus hwnd is not queried. The worker asks for the focused element on each typing pulse so a move to another field can flush. The stored element is the snapshot from when that field was first identified. Later pulses in the same field do not replace it, so a name that tracks the control's text is not refreshed while typing. The field key is the UIA runtime id when one exists, otherwise control type, automation id, class, and bounds. The accessible name is not part of the key.
  - One `type` event is flushed on focus change, click, Enter, Tab, 3 s idle, Pause, or Stop. `t` is the first keystroke, not the flush time. A focus lookup that times out does not split the open field.
  - The event stores the element and the window. `button`, `screen`, and `shot` are null. There is no screenshot for typing.
  - `charCount` is not a `session.json` field (SPEC §6) and is not written.
  - Password fields use the same path. `PasswordNames` blanks `element.name` (and that same string in `parentChain`) before the event is written. `isPassword` stays true. `text` stays null.
- **Key combos** (any key with Ctrl, Alt, or Win held, and also F-keys, Enter, Esc, and Tab) → one `keyCombo` event. The shortcut is stored in `keys`, for example `Ctrl+S` (the plus sign is written as `+`). Modifier order is Ctrl, Alt, Shift, Win, then the key. `text` is null, and a non-null `text` is rejected on a key combo the same as on every other event. `schemaVersion` stays 1. A letter or digit is stored only with Ctrl, Alt, or Win. `A`, `Shift+A`, and `Shift+1` are not shortcuts and are not written as `keyCombo`. A combo that does not match that shape is not written. Enter and Tab flush the open `type` event and are also stored as `keyCombo` (`Enter`, `Tab`), unless the focused field is a password or capture is paused for a blocklisted app. No `keyCombo` is written in those two cases. `keys` on any other event type is rejected.
- **Not a combo:** Shift alone, and Shift plus a letter or digit (that is typing). **AltGr** is Ctrl+Alt on a printable key, including when Shift is also down. Those key-downs stay typing markers, so they do not become combos. The same rule treats a US-layout Ctrl+Alt+letter as typing, so that chord is not a combo either. Ctrl+Alt+F4 is still classified as a combo. **Repeats:** another key-down of a combo while that key is held is ignored. Repeats of a typing key only keep the open field alive. **Injected keys** (`LLKHF_INJECTED`) are ignored. **Our hotkeys** are ignored: the configured record and pause chords, which default to Ctrl+Shift+R and Ctrl+Shift+P. **Our own windows** (same process, not click-through) ignore keys and flush any field that was open.

## Ignore list

- Clicks and keys on the recorder's own windows (tray menu, badge, hotkey window): same process, and not click-through. Settings is not built yet; the same process check will cover it. A click or key there flushes typing that was open in the previous field and is not itself recorded.
- Processes in the blocklist. The default is `KeePass.exe`, `1Password.exe`, `Bitwarden.exe`, and `LastPass.exe`, compared case-insensitively on the file name, with or without `.exe`. While the foreground process or the clicked process is on the list, clicks and keys are dropped, no screenshot is taken, and no focus lookup runs. Typing that was already open in the previous app is flushed first. The badge shows `Paused (blocked app)` and returns to `● Recording` when the foreground app is no longer on the list. User pause still shows `Paused`.
- Clicks on the taskbar or desktop are **kept** (users switch apps that way) but tagged `window.process = "explorer.exe"`, unless that click's foreground or target process is blocklisted.

## Session lifecycle

What the tray does now:

1. **Record:** `RecordingSession` moves Idle → Recording and calls `SessionWriter.StartAsync` for `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\`. That creates `shots/` and appends one header line to `events.ndjson` (`schemaVersion`, `sessionId`, `recorderVersion`, `startedAt`, `machine`, `endedAt: null`, `events: []`). `session.json` is not created yet. The mouse and keyboard hooks are installed together after the session is open. Each click while Recording is a line in `events.ndjson` (the writer assigns `index` from 1) and, unless a rapid click reuses the previous file, the next `shots/NNNN.png`. A finished field is a `type` line with `"text": null`. `text` is always null.
2. **Pause/Resume:** Recording ↔ Paused. Pause removes both hooks and flushes an open `type` event while the phase is still Recording, then changes phase. Resume installs both hooks again. No `pause` marker is written (`pause` is not a SPEC §6 event type). Clicks and keys while paused are not screenshotted and not appended.
3. **Stop:** both hooks are removed first, queued clicks are written, and an open `type` event is flushed, then `events.ndjson` is read and `session.json` is written (temp file in the same directory, then rename). `endedAt` is the stop time. Quit while a session is active does the same, then exits. Zip, upload, and the "Processing…" toast are a later ticket.
4. **Crash safety:** on startup, recover each direct child of the sessions folder that has `events.ndjson` but no `session.json`. Skip a folder that already has `session.json`, and do not report that skip as an error. Recovery drops a truncated last line, keeps every earlier line, and publishes `session.json` with the same atomic rename. **Decided:** a session rebuilt by crash recovery stores `endedAt` = null. No end time is invented — not the last event's `t`, and not the time recovery runs. A header-only log recovers as an empty event list. If recovery fails, the app shows a tray notice and still starts.

Screenshot bytes from the caller are saved as `shots/0001.png`, `shots/0002.png`, … and are not decoded or annotated. Highlights are not drawn into the PNG.

`events.ndjson` is the crash log. SPEC §6's folder is `session.json` plus `shots/`; the log is not part of that document.

## Tray, hotkeys, and badge

The app is a tray process (`ShutdownMode` is `OnExplicitShutdown`, no main window). `H.NotifyIcon.Wpf` hosts the tray icon. The icon is a circle drawn in code: grey when idle, red for the whole active session (recording or paused), so pause does not look like idle. The menu is Record, Pause or Resume, Stop, Open sessions folder, and Quit. Items that do not apply to the current state are disabled.

Hotkeys default to `Ctrl+Shift+R` (record/stop) and `Ctrl+Shift+P` (pause/resume). `Ctrl+Shift+R` starts from Idle and stops from Recording or Paused. `Ctrl+Shift+P` does nothing while Idle. They are read from `%LOCALAPPDATA%\SopRecorder\settings.json` when that file exists (`hotkeyRecord`, `hotkeyPause`). A missing file uses the defaults. There is no settings window. If `RegisterHotKey` fails, the app shows a tray notification and keeps running; the menu still works.

While the session is recording, an always-on-top badge reads `● Recording`. While the foreground app is on the blocklist it reads `Paused (blocked app)`, and it goes back to `● Recording` when focus leaves that app. While the user has paused it reads `Paused`. It is hidden when stopped. The window is click-through (`WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`) and excluded from capture with `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE = 0x11)`. If that call fails, the badge stays on screen (recording has to stay visible) and a tray notification says it could not be hidden from screenshots.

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

The tray reads `hotkeyRecord`, `hotkeyPause`, and `blocklist` once at startup. It does not create the file, write it, or start with Windows. A missing file uses Ctrl+Shift+R, Ctrl+Shift+P, and the default blocklist. A missing `blocklist` key also uses that default. An empty array blocks nothing. A value that is not an array of process names, or an array with no usable names, uses the default and shows a tray notice. Other keys in this file (`apiBaseUrl`, `keepLocalDays`, `screenshotFormat`) are not applied. A hotkey value that is not a modifier plus a key uses the default for that hotkey. A hotkey string is modifiers (`Ctrl` / `Control`, `Shift`, `Alt`, `Win` / `Windows`) and one key (`A`–`Z`, `0`–`9`, or `F1`–`F24`), joined with `+`. At least one modifier is required.

To block another app, create `%LOCALAPPDATA%\SopRecorder\settings.json` before starting the recorder (next to the sessions folder's parent) and restart the app. Example: `"blocklist": ["KeePass.exe", "notepad.exe"]`. Matching is on the file name only.

## DPI and multiple monitors

- The manifest declares Per-Monitor V2, so hook coordinates and UIA bounds are both in physical pixels.
- Store `monitor.scale` for each monitor in the session header (1 = 100%, 1.25 = 125%, 1.5 = 150%, 2 = 200%, or another positive finite factor).
- Bounds arrays are `[x, y, width, height]` in physical pixels. The SPEC element example `[1170, 372, 80, 30]` is a width and height.
- `shot.click` = virtual-screen point minus the capture origin (`ScreenshotCoordinates.ToScreenshotPixel`). Use the monitor bounds when the shot is the whole monitor. The scale is stored and is not multiplied or divided in, including at 100/125/150/200%. A monitor left of or above the primary has a negative origin; the subtraction still uses that origin. The right and bottom edges of a monitor are exclusive so adjacent displays do not both claim the shared edge.
