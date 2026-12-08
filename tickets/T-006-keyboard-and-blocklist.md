# T-006: Keyboard capture, typing aggregation, process blocklist

**Milestone:** M1   **Status:** In review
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
**Result:** Done

The PM chose option (b) in spirit, without a schema bump: shortcuts are stored in `keys` on `keyCombo` events only, and `schemaVersion` stays 1. `text` stays null on every event, including `keyCombo`.

### What changed
- `SPEC.md` §6: the click example includes `"keys": null`. Field notes describe `keys` for `keyCombo` only. `schemaVersion` stays 1.
- `SessionEvent.Keys`, `ComboKeys` (strict shortcut check), `ShortcutJsonConverter` (writes `Ctrl+S` with a literal `+`). `SessionWriter`, `SessionJson`, and `SessionLog.Rebuild` / `RecoverAsync` reject `keys` on any other event type, reject a `keyCombo` without a valid shortcut, and still reject non-null `text` on every type.
- `KeyComboFormat` order is Ctrl, Alt, Shift, Win. The hook enqueues that string for a valid combo and still does not enqueue a virtual key for a plain character.
- `KeyboardCaptureProcessor` writes the `keyCombo` event. Enter and Tab flush typing and are stored too. A blocklisted app and a password field produce no `keyCombo`.
- Tests: `KeyComboPersistenceTests` plus the password and combo cases in `BlockedCaptureTests`.

### Acceptance check results
- [x] `cd recorder && dotnet build && dotnet test` (Linux, SDK 10.0.404), 0 warnings, 145 passed:

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Passed!  - Failed:     0, Passed:   145, Skipped:     0, Total:   145, Duration: 131 ms - SopRecorder.Tests.dll (net10.0)
```

The test host also prints `VSTEST_ARTIFACTS_DIRECTORY environment variable was not found...`. That is not a compiler warning. The build reports 0 warnings. No new NuGet packages.

- [x] Windows `build-and-test` on `6353a83`: success. Build log: `Build succeeded` / `0 Warning(s)`. Test log: `Passed! - Failed: 0, Passed: 145, Skipped: 0, Total: 145`. Artifact `SopRecorder` (981870 bytes, not expired): https://github.com/BseLilly/SOP-BSE/actions/runs/48069359472 and https://api.github.com/repos/BseLilly/SOP-BSE/actions/artifacts/16171074847/zip

- [x] `keyCombo` round-trip: writer, `events.ndjson`, crash recovery, and `session.json` keep `keys` (`Ctrl+S`, `Ctrl+Shift+N`, `F5`, `Alt+F4`) and `"text":null`. The log contains `"keys":"Ctrl+S"`, not `\u002B`.
- [x] A click with `keys` is rejected. `A`, `Shift+A`, `Shift+1`, and `Shift+Ctrl+S` are rejected. Non-null `text` on a `keyCombo` is rejected and the exception text does not include the shortcut.
- [x] Recovery throws on a click that carries `keys` and on a `keyCombo` whose `keys` is `A`.
- [x] A blocklisted app stores no `keyCombo` and takes no screenshot. A password field stores one `type` event with a null name and no `keyCombo`. Ctrl+Shift+R and Ctrl+Shift+P stay ignored.
- [x] Enter flushes the open `type` event and then appends a `keyCombo` with `keys` `Enter`. Ctrl+S does not flush typing.

### Hook callback
`recorder/src/SopRecorder.App/Hooks/LowLevelInputHook.cs`

`OnKeyboard` is lines 186–239. It does not call UI Automation, BitBlt, the disk, or a process API.

- Lines 192–193 copy the hook struct onto the stack.
- Lines 194–203 tell key-up from key-down. The virtual key is remembered only to ignore a combo auto-repeat.
- Lines 204–212 call `KeyInputClassifier.Classify`.
- Lines 213–216 enqueue a typing marker with no virtual key and no shortcut.
- Lines 218–228, for a combo only, format `keys` and enqueue that string when `ComboKeys.IsValid` accepts it. The virtual key is not queued.
- Lines 241–250 `ReadModifiers` / `IsDown`: `GetAsyncKeyState` for Ctrl, Alt, Shift, and Win, plus the Alt-down flag. `GetForegroundWindow` is the other Win32 call, same as the mouse callback.
- The empty `catch` on lines 232–235 does not log the key.

Both hooks are installed in `Loop` and removed together.

### Deviations from the ticket
- `schemaVersion` stays 1, as the PM required, even though `keys` is a new field. SPEC §6 documents it.
- Modifier order in `keys` is Ctrl, Alt, Shift, Win. `Ctrl+Shift+N` is valid because Alt is simply absent. `Shift+Ctrl+S` is rejected.
- A named key outside letters, digits, F1–F24, Enter, Esc, and Tab (for example Ctrl+Left) is classified as a combo and then dropped, because it is not a valid `keys` value. No event is written.
- The default JSON encoder would escape `+` as `\u002B`. `ShortcutJsonConverter` writes a literal plus so the log shows `Ctrl+S`.
- `settings.json` is still not created. Empty `blocklist` blocks nothing. The list is read at startup.
- The badge poll (about 250 ms, on the worker) is unchanged and is not in the hook callback.

### Blocked / Questions for PM
None. The `keys` decision is implemented.

### Suggested follow-ups
- UIA `Name` on some edits is the control's current text (T-005). A password name is blanked. A non-password edit can still store a name that already contains text.
- Samples, when they arrive.
- The idle flush can land up to about 250 ms after the 3 s mark.
- Arrows and other named keys are not in `keys` yet. Add them to `ComboKeys` if a shortcut such as Ctrl+Left should be stored.

### Docs updated
- `SPEC.md` §6: example and field notes for `keys`. `schemaVersion` stays 1.
- `docs/RECORDER.md`: key combos are stored in `keys`, password and blocklist skip them, Enter and Tab flush and are stored.
- `docs/TESTING.md`: the persistence and rejection tests.

### Manual steps (Windows, CI artifact)
1. Download the `SopRecorder` artifact from https://github.com/BseLilly/SOP-BSE/actions/runs/48069359472 (`build-and-test` on windows-latest, commit `6353a83`) and start `SopRecorder.exe`.
2. Record. The badge reads `● Recording`.
3. In Notepad, type a few letters you can search for later, then press Ctrl+S. Stop.
4. Open the newest `%LOCALAPPDATA%\SopRecorder\sessions\session-<uuid>\`. In `events.ndjson` and in `session.json` after Stop, find a `"type":"type"` line with `"text":null` and a `"type":"keyCombo"` line with `"keys":"Ctrl+S"`. The letters you typed must not appear. There is no `charCount`.
5. Open KeePass, or 1Password, Bitwarden, or LastPass. The badge reads `Paused (blocked app)`. Clicks and keys there add no line and no new file under `shots/`.
6. In a password field, type and press Ctrl+S or Enter. You get a `type` event with `"isPassword":true`, `"name":null`, and `"text":null`, and no `keyCombo` line.
7. To block another app, quit and create `%LOCALAPPDATA%\SopRecorder\settings.json` before starting again:

```json
{
  "blocklist": ["KeePass.exe", "1Password.exe", "Bitwarden.exe", "LastPass.exe", "notepad.exe"]
}
```

The file is read only at startup. An empty array blocks nothing.
