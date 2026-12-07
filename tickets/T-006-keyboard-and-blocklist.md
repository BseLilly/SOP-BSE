# T-006: Keyboard capture, typing aggregation, process blocklist

**Milestone:** M1   **Status:** Blocked
**Depends on:** T-005 (merged)

## Goal
While recording, key combos become keyCombo events and typing becomes one type event per field (no text stored). Clicks and keys in blocklisted apps are never recorded. This finishes M1 recorder capture, apart from the samples.

## Read first
- docs/RECORDER.md: Keyboard / typing, Ignore list, threading model
- SPEC.md §6 (events[].type values, the text field) and the privacy section

## Scope
- Do: add WH_KEYBOARD_LL to the same hook thread, using the same rules as the mouse hook: the callback only copies vk code, flags, time and foreground hwnd into the channel, with no UIA or IO. Install and remove it exactly when the mouse hook is installed and removed.
- Do: keyCombo events for any key with Ctrl, Alt or Win held, F-keys, Enter, Esc and Tab, formatted like "Ctrl+S". Ignore our own Ctrl+Shift+R and Ctrl+Shift+P.
- Do: a TypingAggregator in Core, keyed by the focused element (UIA FocusedElement at the first keystroke). It flushes one type event on focus change, click, Enter or Tab, 3 s idle, Pause or Stop. The event carries the element info and window, with text always null. Don't store charCount (it isn't in SPEC). Password fields work the same way, and the name is blanked by PasswordNames.
- Do: a process blocklist read from settings.json as `blocklist`, defaulting to KeePass.exe, 1Password.exe, Bitwarden.exe and LastPass.exe (case-insensitive). While the foreground or clicked process is blocklisted, drop its clicks and keys, take no screenshot, and show the badge as "Paused (blocked app)". Go back to "● Recording" when focus leaves the app.
- Do: Core unit tests for aggregation (each flush trigger, a focus change in the middle of typing, no text ever), keyCombo formatting, hotkey exclusion, the blocklist match, and no screenshot or event for blocked apps.
- Don't: store any typed characters or key sequences of plain characters. Don't add a captureTypedText switch. No settings window, upload, WGC or OCR.
- Don't change the session.json schema. SPEC §6 only has `text` for event content, and SessionWriter rejects non-null text. If you find that keyCombo keys can't be stored without putting them in `text` or adding a field, stop and report it as Blocked with options. That's a schema and privacy question I have to take to the user. Don't decide it yourself.

## Acceptance check
- [x] `cd recorder && dotnet build && dotnet test` passes with 0 warnings on Linux (SDK 10.0.404). 134 tests passed. Windows `build-and-test` is green on `95281cd` and uploaded `SopRecorder`: https://github.com/BseLilly/SOP-BSE/actions/runs/47925800368
- [x] The hook callback does no UIA or IO (see the handoff for the lines).
- [x] Tests above pass.
- [x] Manual steps for the user are in the handoff. They use the CI artifact.

## Notes from PM
- User decisions: no typed text, passwords never captured, element names blanked only on password fields, visible badge at all times.
- Samples: the user is recording real sessions now. Adding them to samples/ is a separate ticket once they arrive.
- Same PR flow. Report ambiguity as Blocked.

## Implementation notes
- Keyboard hook callback: for plain character keys, enqueue only an opaque "typing keystroke" marker (no vk, or a vk used only to classify it and never stored or logged), so plain characters never reach any log or event. Modifier state can be tracked via the flags or GetAsyncKeyState in the callback, provided it's cheap.
- Edge cases to consider and document: AltGr (Ctrl+Alt) on non-US layouts, which shouldn't produce keyCombos for printable characters if feasible (otherwise note it); Shift alone isn't a combo; key repeat; injected keys (LLKHF_INJECTED); keys while our own windows are focused (ignore); a focus lookup on the worker with a timeout like UIA in T-005.
- Settings: if settings.json doesn't exist yet, put it next to the existing app data and document where. Never auto-start.
- Update docs/RECORDER.md and docs/TESTING.md as needed.

## Handoff — T-006
**Result:** Blocked

Typing aggregation, the blocklist, and the keyboard hook are implemented and tested. Key-combo events are not written. SPEC §6 has no field that can hold `Ctrl+S`, and this ticket forbids putting that string in `text` or adding a field.

### What changed
- `recorder/src/SopRecorder.App/Hooks/LowLevelInputHook.cs`: `WH_MOUSE_LL` and `WH_KEYBOARD_LL` on the same thread. Installed and removed together. Replaces `LowLevelMouseHook`.
- `recorder/src/SopRecorder.Core/Capture/TypingAggregator.cs`: one `type` event per field, `text` always null, no `charCount`.
- `recorder/src/SopRecorder.Core/Capture/KeyboardCaptureProcessor.cs`: worker path. Focus lookup uses the 300 ms timeout. Blocklisted and own-window keys do not call it.
- `recorder/src/SopRecorder.Core/Capture/KeyInputClassifier.cs`, `KeyComboFormat.cs`: combo vs typing vs ignore. The formatter is tested and is not called from the hook or the writer.
- `recorder/src/SopRecorder.Core/Config/ProcessBlocklist.cs` and `RecorderSettings.cs`: `blocklist` in `%LOCALAPPDATA%\SopRecorder\settings.json`. Missing file or missing key uses KeePass, 1Password, Bitwarden, and LastPass. The app does not create or write the file and does not auto-start.
- `ClickCaptureProcessor`: a blocklisted foreground or clicked process returns before the screenshot and before UIA. An open type event is flushed first.
- Badge: `Paused (blocked app)` while recording in a blocklisted app, `● Recording` when that app is no longer foreground, `Paused` when the user paused.
- Tests: `TypingAggregatorTests`, `KeyComboTests`, `BlockedCaptureTests`, and the blocklist cases in `RecorderSettingsTests`.

### Acceptance check results
- [x] `cd recorder && dotnet build && dotnet test` (Linux, SDK 10.0.404), 0 warnings, 134 passed:

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Passed!  - Failed:     0, Passed:   134, Skipped:     0, Total:   134, Duration: 150 ms - SopRecorder.Tests.dll (net10.0)
```

The test host also prints `VSTEST_ARTIFACTS_DIRECTORY environment variable was not found...`. That is not a compiler warning. The build reports 0 warnings. No new NuGet packages.

- [x] Windows `build-and-test` on `95281cd` (pull_request run 29): success. Build log: `Build succeeded` / `0 Warning(s)`. Test log: `Passed! - Failed: 0, Passed: 134, Skipped: 0, Total: 134`. Artifact `SopRecorder` uploaded (978954 bytes, not expired). Run: https://github.com/BseLilly/SOP-BSE/actions/runs/47925800368

- [x] Aggregation: focus change (including one in the middle of typing), click, Enter, Tab, 3 s idle (2.999 s does not flush), pause, stop. `text` is null in the event, in `events.ndjson` via `SessionWriter`, and in `session.json`. No `charCount`. A password field's name `SecretField` is removed by `PasswordNames` before the log is written.
- [x] `KeyComboFormat` produces `Ctrl+S`, `Ctrl+Shift+S`, `F5`, `Enter`, `Esc`, `Tab`. Shift alone and Shift+letter are typing. AltGr (Ctrl+Alt, with or without Shift) on a printable key is typing. Ctrl+Alt+F4 stays a combo classification. Ctrl+Shift+R and Ctrl+Shift+P are ignored, as is a remapped record chord. Key-up, injected, and combo repeat are ignored.
- [x] Blocklist match is case-insensitive and ignores a directory and a trailing `.exe`. A blocked click or key stores nothing and does not call the screenshot or the focus lookup. The previous field is still flushed. Leaving the app records again.

### Hook callback
`recorder/src/SopRecorder.App/Hooks/LowLevelInputHook.cs`

`OnKeyboard` is lines 185–229. It does not call UI Automation, BitBlt, the disk, or a process API.

- Lines 191–192 copy the hook struct (virtual key, scan code, flags) onto the stack.
- Lines 193–202 tell key-up from key-down and remember the virtual key only long enough to ignore a combo auto-repeat.
- Lines 203–210 call `KeyInputClassifier.Classify`. That is integer compares. It does not allocate and does not build a combo string.
- Lines 231–240 `ReadModifiers` / `IsDown`: `GetAsyncKeyState` for Ctrl, Alt, Shift, and Win, plus the `LLKHF_ALTDOWN` flag. No other Win32 call except `GetForegroundWindow` on line 213, which the mouse callback already uses.
- Lines 215–218 enqueue either `RawInput.TypingKey` or `RawInput.ComboKey`. Neither value has a virtual key, a scan code, or characters. `RawInput` has no such field. A plain character's virtual key dies when the callback returns. The empty `catch` on lines 222–225 does not log it.

Both hooks are installed in `Loop` (same `GetMessage` thread) and removed in `ReleaseHooks`. Record, resume, pause, stop, and quit go through `ClickCaptureService.InstallHook` / `DrainAsync`, which install and remove them together.

### Deviations from the ticket
- Key-combo events are not appended. See Blocked. Classification and `Ctrl+S` formatting exist and are unit-tested so the rule is fixed before a field exists. Enter and Tab still flush typing. Ctrl+S does not flush; the ticket's flush list is focus change, click, Enter, Tab, idle, pause, and stop.
- The callback does not copy the virtual key into the channel. The implementation note says a plain key must be an opaque marker. Combo keys are also markers (plus a flush flag for Enter and Tab), so a virtual key is never queued, logged, or written.
- `settings.json` is not created. It is read from the path T-004 already uses: `%LOCALAPPDATA%\SopRecorder\settings.json`. An empty `blocklist` array blocks nothing. A missing key uses the four defaults. The list is read at startup, not live.
- The badge poll (about 250 ms, on the worker) updates "Paused (blocked app)" when the foreground process changes without a click. That call is `GetForegroundWindow` plus the process name. It is not in the hook callback and it does not take a screenshot or call UIA.

### Blocked / Questions for PM
1. Where does the combo string go? SPEC §6's event has `text` and no `keys` (or any other string) for this. Field notes say `text` is for `type` events. `SessionEvent` has no other content field. `button` is the mouse button in the click example. I did not put `Ctrl+S` in `text`, and I did not add a field or bump `schemaVersion`.
   - (a) Allow `text` for `keyCombo` only, after a format check that the string is modifiers and a function or named key (`Ctrl+S`, `F5`, `Enter`), never a run of plain characters. `SessionWriter` would keep rejecting `text` on `type`.
   - (b) Add `keys` and bump `schemaVersion`, and update SPEC §6, the C# models, the TS parser, and the fixtures in that change.
   - (c) Do not store the combo on the event. The later step text (`Press **{keys}**.`) is filled when steps are generated, which means the recording itself does not know which combo it was.
   - Suggested answer: (b) if the recording must round-trip the combo without overloading `text`. (a) if you want no schema bump and will accept `text` only for that checked shape. I would not pick (c), because Stop would throw the combo away.

### Suggested follow-ups
- After the schema choice, append `keyCombo` events from the classifier and formatter. The hook already tells the worker which key-downs are combos and which of those are Enter or Tab.
- UIA `Name` on some edits is the control's current text (called out in T-005). This ticket snapshots that name on the first resolved focus and does not refresh it, and it still never reads the Value pattern. A password name is blanked. A non-password edit can still store a name that already contains text.
- Samples, when the user sends them.
- The idle flush is noticed on the worker's 250 ms wake, so it can land up to about 250 ms after the 3 s mark. The aggregator's own rule is exact.

### Docs updated
- `docs/RECORDER.md`: layout, threading (both hooks, opaque typing marker), keyboard rules (AltGr, Shift, repeat, injected, own hotkeys, own windows, schema stop), ignore list and badge, pause/stop flush, settings path and blocklist.
- `docs/TESTING.md`: the new unit tests.

### Manual steps (Windows, CI artifact)
1. Download the `SopRecorder` artifact from https://github.com/BseLilly/SOP-BSE/actions/runs/47925800368 (`build-and-test` on windows-latest, commit `95281cd`) and start `SopRecorder.exe`. It does not register itself to start with Windows, and it does not create `settings.json`.
2. Choose Record (tray, or Ctrl+Shift+R). The badge reads `● Recording`.
3. In Notepad, type a few letters you can search for later. Click into another field, or press Enter or Tab, or wait 3 seconds, or Pause, or Stop.
4. Open `%LOCALAPPDATA%\SopRecorder\sessions\` and the newest `session-<uuid>` folder. `events.ndjson` is one JSON object per line. The first line is the header. Later lines are events. A finished field is a line with `"type":"type"` and `"text":null`. There is no `charCount`. After Stop, `session.json` has the same events. Search the folder for the letters you typed. They must not appear. A password field is the same `type` line with `"isPassword":true` and `"name":null`.
5. While recording, press Ctrl+S. There is no `"type":"keyCombo"` line. That is the schema stop above, not a missed key. Ctrl+S also does not flush typing; Enter, Tab, a click, a focus change, 3 s idle, Pause, or Stop does.
6. Open KeePass, or 1Password, Bitwarden, or LastPass. The badge reads `Paused (blocked app)`. Clicks and typing there add no event line and no new file under `shots/`. Switch back to Notepad. The badge reads `● Recording` again.
7. To block a different app, quit the recorder and create `%LOCALAPPDATA%\SopRecorder\settings.json` (same folder that contains `sessions`):

```json
{
  "blocklist": ["KeePass.exe", "1Password.exe", "Bitwarden.exe", "LastPass.exe", "notepad.exe"]
}
```

Start the recorder again (the file is read only at startup). Record and use Notepad. The badge should say `Paused (blocked app)` and Notepad should add no events. An empty array, `"blocklist": []`, blocks nothing. Delete the key, or delete the file, to go back to the four defaults.
