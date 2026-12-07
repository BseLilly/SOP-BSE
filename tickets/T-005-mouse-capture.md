# T-005: Mouse hook, screenshot and UIA element lookup

**Milestone:** M1   **Status:** In review   **Depends on:** T-004 (merged)

## Goal

While recording (not paused), every mouse click becomes a click event in `events.ndjson`, with a before-click screenshot and the UIA element under the pointer. This is the core of the M1 proof: at least 90% of ribbon, menu and dialog clicks named.

## Read first

- CLAUDE.md
- AGENTS.md
- docs/RECORDER.md (threading model, screenshot timing, element inspection, ignore list)
- SPEC.md §6 and §8
- docs/PRIVACY_SECURITY.md

## Scope

- Do: WH_MOUSE_LL on a dedicated hook thread with its own message loop. The callback only copies x, y, button, time and foreground hwnd into a Channel and returns. Install the hook on Record or Resume, remove it on Pause, Stop or Quit.
- Do: a single worker. Take the screenshot first on mouse-down, using GDI BitBlt of the root window under the cursor and falling back to the full monitor. Then do the UIA lookup with FlaUI.UIA3 (approved package; current stable, justify in PR body) and a timeout of about 300 ms. Use the name fallbacks from RECORDER.md, keep the named parentChain (up to 4), record parent names for list, tree and menu items, and set isPassword. Fill window title, process and bounds. Then append through SessionWriter and SaveScreenshot.
- Do: shot.click is the click in screenshot pixels, via ScreenshotCoordinates, and captureBounds is the captured rect. A click outside the monitor bounds (edges, rounding) must not drop the event or crash the worker: clamp it, or fall back to the full-virtual-screen capture.
- Do: when the element is gone or the lookup times out, keep the event with labelSource "none". Reuse the previous screenshot for clicks under 150 ms apart in the same window.
- Do: ignore clicks on the recorder's own windows (tray menu, badge). Keep taskbar and desktop clicks, tagged explorer.exe.
- Do: elevated foreground process detection, with a one-time tray notice as RECORDER.md says.
- Do: keep the logic in Core and testable: the hook-to-event mapping, the name fallback order, the rapid-click reuse rule, the clamp, and labelSource selection. Fake the UIA and capture behind interfaces.
- Don't: keyboard hook, typing aggregator, blocklist, settings window, upload, Windows.Graphics.Capture (if you have reason to believe BitBlt will be black for some windows, report it rather than switching).
- Don't: change the session.json schema or persist any typed text. No screenshots while paused. Don't add OCR or text extraction. Note: UIA `Name` of an Edit/text field can contain the field's current value in some apps — do NOT put an Edit's Value pattern contents into element.name, and if an element isPassword, never read its value; if the name fallbacks in RECORDER.md would read a text value, report it under Blocked/Questions rather than guessing.
- Event types: SPEC §6 lists click | doubleClick | rightClick. Map left-down to click, right-down to rightClick; for doubleClick, follow RECORDER.md if it specifies detection; if it doesn't, either keep two clicks or detect via the system double-click time — pick per RECORDER.md or report as a question. Middle button: follow RECORDER.md or report.

## Acceptance check

- [x] `cd recorder && dotnet build && dotnet test` passes with 0 warnings on Linux (SDK 10.0.404). 92 tests passed.
- [x] CI on windows-latest is green and the `SopRecorder` artifact is uploaded: https://github.com/BseLilly/SOP-BSE/actions/runs/47913457347
- [x] Unit tests cover the name fallback order, labelSource none on timeout or missing element, rapid-click reuse, edge-click clamp, ignored own-window clicks, and no events while paused.
- [x] Hook callback does no UIA or IO. See the handoff for the method.
- [x] Manual steps are below.

## Notes from PM

Target apps are Revit (desktop) and Stratus and Field Ease (websites in a browser). Revit drawing-area clicks will have no UIA names, expected; the 90% target is for ribbon, menu and dialog clicks. Browser clicks should still get UIA names from Chromium/Edge, so make sure the lookup works for Chromium (e.g. FromPoint works there; note any known Chromium accessibility activation caveat in the handoff). Privacy: screenshots show whatever is on screen — approved, badge stays visible. Report ambiguity as Blocked.

## Manual check (for the user)

You need a Windows PC. The build below is the one from this pull request, not a `dotnet run` from source.

1. Open this pull request on GitHub.
2. Open the **Checks** tab.
3. Click the **build-and-test** check. That opens the windows-latest run for this pull request's head (https://github.com/BseLilly/SOP-BSE/actions/runs/47917802471).
4. On the run's **Summary** page, scroll to **Artifacts** and download **SopRecorder**.
5. Unzip it. You should see `SopRecorder.App.exe`.
6. If Windows says the app needs a runtime, install the **.NET 10 desktop runtime** (the desktop one, not only the SDK) from Microsoft, then try the exe again.
7. Run `SopRecorder.App.exe`. Do not use `dotnet run`.
8. A grey icon appears in the tray (by the clock). Click it and choose **Record**. The icon turns red and a small "● Recording" label stays on screen. Clicks pass through that label.
9. In Notepad, do a short task of about 10 clicks (menus, buttons, the text area). Then do about 10 clicks in File Explorer (folders, the ribbon or toolbar, a file). If you want, also click a few things on a web page in Edge or Chrome (a link, a button, the address bar). If Chrome or Edge page elements show no names, relaunch the browser with `--force-renderer-accessibility` and record those clicks again.
10. Click the tray icon and choose **Stop**.
11. The recordings are folders named `session-...` in `%LOCALAPPDATA%\SopRecorder\sessions`. You can paste that into the File Explorer address bar. Each folder has `session.json`, `events.ndjson`, and a `shots` folder of PNG files.
12. Those folders hold screenshots and click information (where you clicked, which button, the window, and the name of the control when Windows could provide it). They do not contain what you typed. Please zip the session folders and send them back.

While the label says **Paused**, clicks are not saved. Choose **Resume** before the next click you want kept.

## Handoff — T-005

**Result:** Done

### What changed

- `LowLevelMouseHook` (`recorder/src/SopRecorder.App/Hooks/LowLevelMouseHook.cs`): `WH_MOUSE_LL` on a background thread with its own `GetMessage` loop. Installed on Record and Resume. Removed on Pause, Stop (after queued clicks are written), and Quit.
- The callback is `OnMouse` (about lines 113–139). For a button-down it copies x, y, the message id, `DateTimeOffset.UtcNow`, and the foreground hwnd (`GetForegroundWindow`) into an unbounded `Channel<RawMouseInput>` with `TryWrite`, then calls `CallNextHookEx`. Mouse moves and the wheel are not queued (`MouseMessageMap.IsButtonDown` is an integer compare). There is no UI Automation, no BitBlt, no disk, and no process open in that method. A failed copy is swallowed so the hook is not removed.
- `ClickCaptureProcessor` (Core) is the single worker. Order for a click while Recording: map the button, ignore our own windows, plan the capture (clamp or virtual screen), **screenshot**, then UIA with a 300 ms timeout, then `SessionWriter.SaveScreenshot` and `AppendEvent` through `RecordingSession.CommitClickAsync`. `shot.click` is `ScreenshotCoordinates.ToScreenshotPixel`. `text` is always null.
- `GdiScreenCapturer`: GDI `BitBlt` from the **screen** DC (`SRCCOPY | CAPTUREBLT`) of the root window's rectangle, falling back to the monitor for layered, full-screen, or zero-size windows, and to the virtual screen when the point is more than a pixel outside every monitor. PNG encoding uses `System.Drawing` on the worker thread (the Windows desktop runtime the tray app already needs; `H.NotifyIcon` already depends on `System.Drawing.Common`). Highlights are not drawn. The badge stays excluded by `WDA_EXCLUDEFROMCAPTURE`.
- `FlaUiElementLookup`: one STA thread, FlaUI `UIA3Automation.FromPoint`, 300 ms wait. Name order is Name, LegacyIAccessible.Name (accName only), HelpText, LabeledBy's name, first named child. `parentChain` checks up to 4 ancestors and keeps the named ones. ListItem, TreeItem, and MenuItem also get the immediate parent's resolved name. `isPassword` comes from the UIA property. The Value pattern, text pattern, and LegacyIAccessible value are never read.
- Timeout or a missing element keeps the click with `labelSource` `none`. Clicks under 150 ms apart in the same root window reuse the previous PNG and `captureBounds`. Own-process windows that are not click-through (tray menu, badge if it is hit, hotkey window) are dropped. A click-through badge is skipped so the window under it is recorded. Taskbar and desktop clicks are kept and tagged `explorer.exe`.
- Elevated target: `OpenProcessToken` + `TokenElevation`. One tray notice per process id: "This app runs as admin. Restart the recorder as admin to capture it." The click is still stored.
- `screen.monitor` uses the same monitor list as the session header (`SessionMonitors`), so the id matches `machine.monitors`.

Package added: `FlaUI.UIA3` 5.0.0. It is the current stable on NuGet as of 2026-12-07 (6.0.0 is in the GitHub changelog and is not published). The package targets `net8.0-windows7.0`, which the `net10.0-windows` app consumes. MIT. It is only referenced by `SopRecorder.App`.

### Acceptance check results

Linux, SDK 10.0.404 (`dotnet-install.sh --channel 10.0`). `dotnet --version` from `recorder/`:

```
10.0.404
```

`cd recorder && dotnet build --nologo && dotnet test --nologo`:

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Passed!  - Failed:     0, Passed:    92, Skipped:     0, Total:    92, Duration: 114 ms - SopRecorder.Tests.dll (net10.0)
```

The test host prints `VSTEST_ARTIFACTS_DIRECTORY environment variable was not found...`. That is not a compiler warning. The build reports 0 warnings.

Windows CI (`windows-latest`), run https://github.com/BseLilly/SOP-BSE/actions/runs/47913457347, conclusion success. Build log: `Build succeeded` / `0 Warning(s)`. Test log: `Passed! - Failed: 0, Passed: 92`. Artifact `SopRecorder` uploaded (not expired).

- [x] Name fallback order (`ElementNameResolverTests`)
- [x] labelSource none on timeout and on a missing element (`ClickCaptureProcessorTests`, `ElementLabelTests`)
- [x] Rapid-click reuse, including 149 ms vs 150 ms and a window change (`ScreenshotReuseTests`, `ClickCaptureProcessorTests`)
- [x] Edge-click clamp and a far click falling back to the virtual screen (`ClickPointClampTests`, `ClickCaptureProcessorTests`)
- [x] Own-window clicks ignored, and no capture or event while paused or idle (`ClickCaptureProcessorTests`, `RecordingSessionClickTests`)
- [x] `shot.click` matches `ScreenshotCoordinates` (interior point (300, 250) on a window at (100, 50) is (200, 200))
- [x] Windows CI is green, 0 warnings, 92 tests, artifact `SopRecorder` uploaded: https://github.com/BseLilly/SOP-BSE/actions/runs/47913457347

Hook callback for review: `recorder/src/SopRecorder.App/Hooks/LowLevelMouseHook.cs`, method `OnMouse`.

### Deviations from the ticket

- RECORDER.md does not say how to detect a double-click. The second left click is `doubleClick` when Windows sends `WM_LBUTTONDBLCLK`, or when it falls within the system double-click time and distance (`GetDoubleClickTime`, `SM_CXDOUBLECLK` / `SM_CYDOUBLECLK`; default 500 ms and 4 px in tests). The first click stays `click`. Right-button double-clicks stay `rightClick`.
- Middle and X buttons are not written. See the question below.
- BitBlt uses the screen DC plus `CAPTUREBLT`, not the window DC. A window DC is what comes out black for GPU content. The composed desktop includes DWM windows. Exclusive-fullscreen DirectX can still be black. `Windows.Graphics.Capture` was not added.

### Blocked / Questions for PM

1. Middle button (and X buttons): RECORDER.md does not define them, so they are dropped. Recommendation: store them as `click` with `button` `middle` if you want them. No schema change either way.
2. Double-click: confirm the choice above. The other option the ticket allowed is two `click` events and no `doubleClick`.
3. UIA `Name` on some Edit controls is already the field's current text. The fallbacks in RECORDER.md are Name, LegacyIAccessible.Name (accName), HelpText, LabeledBy, and the first named child. None of those is the Value pattern or accValue, so they are implemented as written, including when `isPassword` is true. We never read Value, Text pattern, or LegacyIAccessible.Value. We cannot tell a real label from a name that happens to be the field contents. Recommendation: keep this, and let a later privacy pass blank `element.name` for `isPassword` or for Edit controls whose name did not come from LabeledBy, if you want that. I did not guess a filter.
4. Not a blocker: Chromium and Edge expose the page DOM through UIA only after they notice a UI Automation client. `FromPoint` is that client. Browser chrome (tabs, toolbar, menus) is available immediately. Page names often appear on that call or the next. This build does not set the system screen-reader flag. If a site still has no names, start the browser with `--force-renderer-accessibility`.

### Suggested follow-ups

- If the Revit drawing view (or another GPU view) comes back as a black PNG, that is the point to consider `Windows.Graphics.Capture`. Ribbon and dialogs should be fine with the screen-DC BitBlt.
- Keyboard hook and typing aggregator.
- Process blocklist.
- Middle-button mapping, if you want it.

### Docs updated

- `docs/RECORDER.md`: layout, packages, hook thread, screenshot timing (clamp, 150 ms reuse, BitBlt), element inspection (timeout, name fallbacks, no value pattern, parent chain, Chromium, elevation), ignore list, and the session lifecycle (hook install/remove, clicks appended).
- `docs/TESTING.md`: the new unit tests.

### Follow-up (PM answers)

- Password names: `PasswordNames.Clear` runs after the fallback chain. `SessionWriter.AppendEventAsync` uses it before `events.ndjson` is written, so the returned event, the log, and `session.json` on stop all have `element.name` null when `isPassword` is true. The same string is removed from `parentChain`. Other ancestor names stay. An Edit with `isPassword` false keeps its name. The five fallback sources (UIA Name, LegacyIAccessible.Name, HelpText, LabeledBy, first named child) each have a test that resolves that source and then checks the written files.
- Crash recovery is covered. `SessionLog.Rebuild` (used by `RecoverAsync` and by stop) runs the same sanitizer, so a log line that still has a password name is written to `session.json` with a null name. Recovery does not rewrite `events.ndjson`; that file is the log being read. New recordings never write the password name into the log.
- Middle and X buttons stay dropped for M1. `docs/RECORDER.md` has the known-limit line. The double-click rule is unchanged.
- Manual step 3 names the **build-and-test** check and links the windows-latest run above. If Chrome or Edge page elements have no names, relaunch with `--force-renderer-accessibility` (ticket step 9 and `docs/TESTING.md`).
- `parentChain` wording is now "checks up to 4 ancestors and keeps the named ones".
- Linux and Windows `build-and-test`: 0 warnings, 99 tests passed. The windows-latest run for the head that contains this follow-up is https://github.com/BseLilly/SOP-BSE/actions/runs/47917802471 (commit `5177933`).
