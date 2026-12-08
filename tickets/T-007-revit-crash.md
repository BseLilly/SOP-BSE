# T-007: Recorder must not crash Revit

**Milestone:** M1 **Status:** In review
**Depends on:** T-006 (merged to main as 47dd6d1)

## Goal
Recording while clicking in Revit 2024.3 never crashes Revit. Ribbon, menu and dialog clicks in Revit still get names wherever that's safe.

## Read first
- SPEC §5/§6, privacy
- docs/RECORDER.md (element inspection, threading)
- recorder FlaUiElementLookup, the click pipeline, the T-006 focus lookup

## Scope
- Do: find the root cause from the dumps. Name the faulting module and stack if you can.
- Do: make the element lookup safe for Revit. Keep UIA for ribbon, menu and dialog clicks.
- Do: clicks that get skipped are still recorded with element null and labelSource none.
- Do: tests for the per-process skip rule. Document the Revit handling in RECORDER.md.
- Don't: change what gets captured, privacy behavior, or the schema. Don't lower named-click coverage on other apps.
- Don't: turn off UIA for all of Revit.exe. If that is the only safe fix, stop and report Blocked.

## Acceptance check
- [x] CI is green (`windows-latest` `build-and-test`, `SopRecorder` artifact)
- [x] Root cause is written in the PR
- [x] Revit-specific handling is documented in RECORDER.md
- [x] Manual steps are ready for the user

## Notes from PM
If the only safe fix is to turn off UIA for all of Revit, stop and tell me before building it. That would hurt the 90% M1 goal.

## Handoff — T-007
**Result:** Done

UIA is still on for Revit ribbon, menu and dialog hwnds, and for every other app. It is skipped only when the Win32 class chain at the click or the focused hwnd is a CefSharp/Chromium class and the process is Revit.

### Root cause
Both minidumps fault at the same instruction.

- Dump `journal.0096.0001.dmp`: thread 241556 (`0x3AF94`), `ExceptionCode=0xc0000005`, `ExceptionAddress=00007FFBBB1A96C7`, parameters `0, 0` (read of address 0). `RIP` in the exception context is that address. `RDI` is 0. The bytes at the fault are `48 8B 07 48 8B 80 88 03 00 00` — `mov rax, [rdi]` then `mov rax, [rax+0x388]`.
- That address is `libcef.dll+0xF796C7` (base `0x7FFBBA230000`, size `0xAA32000`) in **both** dumps. Dump `journal.0095.0001.dmp` is the same offset, same registers (`RDI` 0, `R8`/`RBX` `0x1C`), thread 241012 (`0x3AD74`).
- The faulting stack was walked by scanning qwords from the exception `RSP` (not a full unwind). The same module offsets appear at the same distances in both dumps, including `UIAutomationCore.DLL+0x30B428`, `+0x30B378`, `+0x7D2A2`, `+0x68768`, `+0x68290`, `+0x68BF7`, `+0x6817E`, and `oleacc.dll+0xCF1E`, mixed with `libcef.dll` frames (`+0xF79215`, `+0xFA7E33`, `+0xFA70E5`, `+0xFA61D3`). The thread's current `RIP` at dump time is `ntdll+0x168334` because the dump was written from the unhandled-exception filter. The journal says `unhandledExceptionFilter is executed in a non-main thread`.
- Loaded next to the fault: `libcef.dll`, `CefSharp.Core.Runtime.dll`, `chrome_elf.dll`. `AdApplicationFrame.dll` is loaded and is **not** on this stack. No `AdWindows.dll`, no `msedgewebview2` / WebView2.
- Journal, redacted to the lines that identify the click: at `07:46:13.327` and `07:46:55.300` local (the two click timestamps, 13:46:13.321Z and 13:46:55.298Z) Revit logs `Notify Active View`, add-in `Rvt.ModelBrowser` / `Revit Application Home`, `SubModuleClicked: BIM360`, then `logIntoAutodesk`. The access violations are `07:46:15.685` and `07:46:57.451` (about 2.2–2.4 s later). CefSharp is initialized at startup (`CefSharp has been initialized successfully`). The session window title is `Autodesk Revit 2024.3 - [Home]`. Both clicks are stored with `element` null and `labelSource` none. There is no key event between the click and the crash, so the only UIA call the recorder had issued was that click's `FromPoint` (plus the parent walk and LegacyIAccessible read that run on the same STA call). The 300 ms timeout returns while that call is still inside Revit; the provider then null-derefs on the non-main thread.

**Confidence:** high that the fault is a null read in `libcef.dll+0xF796C7` while `UIAutomationCore` / `oleacc` are calling into CefSharp. High that the surface is the Home CefSharp view (modules + journal add-in + window title + BIM360 click). Medium-high that the recorder's lookup is the UIA client: the dump is Revit's process and cannot name the client, and the timing matches an abandoned 300 ms call. No second recorder UIA call (no keys) sits between the click and the crash.

The whole Revit process does not need UIA turned off. The stack is not the ribbon provider.

### What changed
- `UiaSurfacePolicy`: Revit.exe only. Skip when the Win32 class chain contains `Chrome_RenderWidgetHostHWND`, `Chrome_WidgetWin_0`, `Chrome_WidgetWin_1`, `CefBrowserWindow`, or `Intermediate D3D Window`.
- `Win32ClickContextProbe`: class chain from `WindowFromPoint` (click) and from `GetGUIThreadInfo` focus (keys). No UI Automation in that walk. `ClickCaptureContext.HitHwnd` / `WindowClasses`, `ForegroundTarget.FocusHwnd` / `WindowClasses`.
- `UiaFlightCounter` / `FlaUiElementLookup`: a second call into Revit is not started while one is still inside the process. Other processes still queue on the same STA thread.
- `UiaCallGuard`: after a Revit lookup times out or returns no element, that hwnd is skipped for 5 seconds. A found element does not start a cooldown. Other processes are not cooled down.
- Click and focus processors consult the guard before calling UIA. A skipped click is still written with `element` null and `labelSource` none. A skipped focus lookup is reported as a timeout so typing does not split.
- Full UIA (parent walk, LegacyIAccessible name, the rest of the fallbacks) stays for Revit hwnds that are not those classes, and for every other app. The dump implicates `libcef`, not the ribbon tree walk, so the ribbon path was not stripped.
- Tests: `UiaSurfacePolicyTests`, `RevitUiaLookupTests`.
- `docs/RECORDER.md`, `docs/TESTING.md`.

No schema change. No new NuGet package. No change to what a successful lookup stores. Customer dumps, journals, and screenshots were not committed.

### Acceptance check results
- [x] `cd recorder && dotnet build && dotnet test` (Linux, SDK 10.0.404), 0 warnings, 167 passed (was 145; 22 new):

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Passed!  - Failed:     0, Passed:   167, Skipped:     0, Total:   167, Duration: 137 ms - SopRecorder.Tests.dll (net10.0)
```

The test host also prints `VSTEST_ARTIFACTS_DIRECTORY environment variable was not found...`. That is not a compiler warning. The build reports 0 warnings.

- [x] Windows `build-and-test` on `9476ddc`: success. Build log: `Build succeeded` / `0 Warning(s)`. Test log: `Passed! - Failed: 0, Passed: 167, Skipped: 0, Total: 167`. Artifact `SopRecorder` (985856 bytes, not expired): https://github.com/BseLilly/SOP-BSE/actions/runs/48080383089 and https://api.github.com/repos/BseLilly/SOP-BSE/actions/artifacts/16175369201/zip. The same workflow was also green on `e42214b`: https://github.com/BseLilly/SOP-BSE/actions/runs/48080073815

### Deviations from the ticket
None on the crash fix. UIA for all of Revit was not turned off.

The 5 second per-hwnd cooldown after a **null** result (as well as a timeout) can suppress the next lookup on a Revit surface that is one hwnd, such as a WPF ribbon or the model view, if the first call returns no element. A timeout cooldown is the one that covers an abandoned call still inside the provider. See the question below.

### Blocked / Questions for PM
1. Keep the null-result cooldown, or only cool down after a timeout? I recommend **timeout only**. A finished null result means the provider returned. Cooling the hwnd also blanks the next control when that surface is a single hwnd. The in-flight guard already stops a second Revit call while the first one is still running. The class skip is what stops the Home crash.

### Suggested follow-ups
- If a future Revit view uses a Chromium class that is not in `UnsafeWindowClasses`, add that class. The first click on an unknown class can still enter `libcef`.
- After the manual Revit pass, if ribbon names are worse than the T-006 build, the null cooldown in question 1 is the first place to look.

### Docs updated
- `docs/RECORDER.md` Element inspection (Revit / CefSharp) and the typing focus sentence
- `docs/TESTING.md` matrix row and unit-test bullet

### Manual steps
1. Download the `SopRecorder` artifact: https://github.com/BseLilly/SOP-BSE/actions/runs/48080383089/artifacts/16175369201 (run page https://github.com/BseLilly/SOP-BSE/actions/runs/48080383089).
2. Start the recorder and record.
3. In Revit 2024.3, with the Home screen up, click the Home page (the recent/cloud area that crashed before). Revit must stay open.
4. Click the ribbon, open a menu and click an item, and click a control in a dialog.
5. Stop. Open the session folder's `session.json`.
6. Confirm there is no Revit error report. Count clicks whose `window.process` is `Revit.exe`: how many have `labelSource` `uia` and a non-null `element.name`, and how many are `none`. Home clicks are expected to be `none`. Ribbon, menu, and dialog clicks should be `uia` when Revit exposes a name.
