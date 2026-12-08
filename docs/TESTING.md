# Testing

## Recorder test matrix

Fill in the real apps from SPEC §11 Q1. Record the same short script (5–15 actions) in each and check the result.

| App | UI tech | Expect labels from | Result |
|---|---|---|---|
| Notepad | Win32 / WinUI | UIA | |
| File Explorer | Win32 | UIA | |
| Excel | Office | UIA | |
| Outlook | Office | UIA | |
| Chrome / Edge | browser | UIA (web content accessible). If page elements show no names, relaunch the browser with `--force-renderer-accessibility`. | |
| _Your app 1_ | ? | ? | |
| _Your app 2_ | ? | ? | |
| A Java app | Swing | UIA only with Java Access Bridge enabled; otherwise vision | |
| Citrix / RDP window | remote pixels | Vision only | |
| An admin (elevated) app | any | Warning toast | |
| Revit 2024 | AdWindows ribbon, menus, dialogs; CefSharp Home view | UIA names on the ribbon, menus, and dialogs. No UIA on the Home CefSharp view (that call crashes Revit). The click is still stored with `labelSource` `none`. | manual, T-007 |

**Measure for each app:** % of clicks with a UIA name, % correctly labeled after the vision fallback, and the highlight position error (px).

### Display setups
- [ ] One monitor at 100%, 125%, 150%, 200% scale
- [ ] Two monitors with different scales
- [ ] Secondary monitor to the **left** of / above the primary (negative coordinates)
- [ ] Laptop docked ↔ undocked during a recording (monitor change)

### Behavior
- [ ] Rapid clicking (5 clicks/s) loses no events and the hooks don't get removed
- [ ] Recording for 30 min / 500 events: memory stays flat, the session uploads
- [ ] Kill the recorder mid-recording → the session is recovered on the next start
- [ ] Offline at Stop → uploads when back online
- [ ] Typing into a password field → no text anywhere in the session folder (grep for the typed string)
- [ ] Typing with `captureTypedText` off → no text anywhere (grep)
- [ ] Blocklisted app → no events, badge shows paused
- [ ] The recorder's own windows never appear in events or screenshots

## Unit tests

**Recorder (xUnit)**
- Screen → screenshot coordinate conversion (including negative origins and 100/125/150/200% scale) — `ScreenshotCoordinateTests`
- TypingAggregator flush rules (`TypingAggregatorTests`): focus change, click, Enter, Tab, 3 s idle, pause, stop; a timeout does not split the field; `text` is null; no `charCount`; a password field's name is removed before the event is written
- Key combo formatting and exclusion (`KeyComboTests`, `KeyComboPersistenceTests`, `BlockedCaptureTests`): `Ctrl+S` with modifier order Ctrl, Alt, Shift, Win; Shift is not a combo; AltGr printable keys stay typing; Ctrl+Shift+R and Ctrl+Shift+P (and a remapped record chord) are ignored; key-up / injected / combo-repeat are ignored. A `keyCombo` round-trips through the writer, recovery, and `session.json` with `keys` set and `text` null. `keys` on a click, a bare character, `Shift+A`, and `text` on a key combo are rejected. A blocklisted app and a password field write no `keyCombo`
- Process blocklist (`RecorderSettingsTests`, `BlockedCaptureTests`): default names match case-insensitively; a blocklisted click or key stores nothing and takes no screenshot; the previous field is still flushed; combo keys are not appended as `keyCombo`
- `session.json` round-trip against the SPEC §6 example (`Spec_example_round_trip` reads `SPEC.md`). Round-trip against `samples/` arrives with the sample sessions.
- Session writer: atomic `session.json` publish, and crash recovery from a truncated `events.ndjson`
- Session state machine: valid and invalid transitions, record/stop and pause/resume toggles, menu enablement, badge text (`SessionStateMachineTests`)
- Recovery scan: a direct child with `events.ndjson` and no `session.json` is selected; a folder that already has `session.json` is skipped (`RecoveryScanTests`)
- Mouse capture (`ClickCaptureProcessorTests`, `ElementNameResolverTests`, `ElementLabelTests`, `ClickPointClampTests`, `ScreenshotReuseTests`): name fallback order; `labelSource` none on timeout or a missing element; rapid-click screenshot reuse under 150 ms in the same window; exclusive-edge clamp and far clicks falling back to the virtual screen; clicks on the recorder's own windows ignored; no capture and no event while paused or idle. `shot.click` goes through `ScreenshotCoordinates`. Blocklisted clicks are covered by `BlockedCaptureTests`.
- Revit UIA guard (`UiaSurfacePolicyTests`, `RevitUiaLookupTests`): a CefSharp window class under `Revit.exe` skips the lookup and still stores the click with `labelSource` none; the same class under Chrome or Notepad still queries; ribbon, menu, and dialog classes in Revit still query; one in-flight Revit lookup blocks the next Revit lookup and does not block other apps; a timeout cools that Revit hwnd down for 5 seconds and leaves other hwnds alone. A lookup that finishes with no element does not start a cooldown. Other processes never cool down. Focus on the Home view does not call UIA and does not split typing.

**Web (Vitest)**
- zod schema for each `schemaVersion`
- Each clean rule (`STEP_GENERATION.md` §1) with a minimal event list
- Rule-text templates for every control type
- AI output validator: missing id, duplicate id, new id, made-up bold label → rejected
- Regenerate respects `textSource = human`
- Access control: user from workspace A can't read/edit workspace B's SOP (every endpoint)

## Integration tests

- Upload a `samples/` zip through the API → job → SOP created with the expected number of steps (AI client mocked).
- PDF export of a sample SOP: the file opens, has N pages, and the blurred regions differ from the original pixels.

## Fixtures

- `samples/session-notepad-basic/`, `samples/session-excel-sort/`, `samples/session-explorer-rename/`: recorded for real in M1.
- Fixtures must contain **no real customer data**. Record them on a clean test machine.

## AI evaluation

See `STEP_GENERATION.md` → Evaluation. Run it before changing a prompt or model, and record the results in `web/test/eval-results.md`.
