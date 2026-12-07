# T-003: Session models and writer

**Milestone:** M1   **Status:** In review   **Depends on:** T-002

## Goal

The recorder can write a session folder exactly as SPEC.md §6 describes, survive a crash mid-recording, and convert screen coordinates to screenshot pixels correctly on any monitor layout. All logic lives in SopRecorder.Core and is tested on Linux.

## Read first

- CLAUDE.md
- AGENTS.md
- SPEC.md §6 (and its Field notes table)
- docs/RECORDER.md
- docs/PRIVACY_SECURITY.md
- docs/TESTING.md

## Scope

- Do: C# `record` types in Core matching `session.json` exactly (field names, casing, enums as strings, nulls) using System.Text.Json source-gen or options; no new fields. (System.Text.Json ships in the shared framework for net10.0, so no package reference should be needed; if you add one, justify it.)
- Do: `SessionWriter`: creates `session-<uuid>/` and `shots/`, appends each event to `events.ndjson` as it happens, writes `session.json` atomically on stop (temp file + rename), and a recovery path that rebuilds `session.json` from `events.ndjson` after a crash (tolerate a truncated last line). Screenshot saving takes bytes from a caller (no capture code here).
- Do: coordinate conversion from virtual-screen point to screenshot pixel given monitor bounds and DPI scale, handling negative-origin monitors (left of / above primary) and 100/125/150/200% scale. Follow SPEC §6 rule: coordinates are stored in physical pixels plus the monitor scale factor; click point also stored relative to the screenshot.
- Do: xUnit tests: JSON round-trip against the SPEC §6 example (parse the actual example from SPEC.md or an exact copy as a test fixture, serialize, compare semantically), atomic write leaves no partial file, recovery from a truncated events.ndjson, coordinate cases above. Name tests clearly for: SPEC example round-trip, atomic write, crash recovery, negative-origin monitor, each scale factor (100/125/150/200).
- Don't: change the session.json schema, capture any typed text, add hooks/UIA/screen capture/tray, or add packages beyond System.Text.Json if needed.
- Privacy (user-confirmed): no typed text stored, password fields never captured. Nothing in this ticket should be able to persist text content. The `text` field exists in the schema and must be modeled, but the writer must never persist a non-null `text` in this ticket (e.g. the writer nulls it / rejects it). Don't add any capture-setting plumbing. Test fixtures must contain no typed text. Note this in the handoff.

## Acceptance check

- [x] `cd recorder && dotnet build && dotnet test` passes on Linux
- [x] CI (`.github/workflows/recorder.yml` on `windows-latest`) passes on the PR
- [x] Tests named as above
- [x] PR URL in the handoff

## Notes from PM

Privacy defaults confirmed by user: no typed text stored, password fields never captured. Nothing in this ticket should be able to persist text content.

## Handoff — T-003

**Result:** Partially done

`endedAt` after a crash is not specified. Recovery writes null (`CrashRecoveryEndedAt`). Everything else in the ticket is implemented and the checks below passed. Confirm the null end time before calling this Done.

### What changed

- `recorder/src/SopRecorder.Core/Session/`: `record` types for the SPEC §6 document (`Session`, `SessionEvent`, machine, monitor, window, element, shot, screen point). Enums `EventType` and `LabelSource` serialize as the spec strings (`click`, `doubleClick`, `rightClick`, `type`, `keyCombo`, `select`, `uia`, `vision`, `none`). `Bounds` is a JSON array. Nulls are written, including `"text": null`. System.Text.Json source generation (`SessionJsonContext`); no package reference. `JsonSerializerIsReflectionEnabledByDefault` is false on Core so a missing `[JsonSerializable]` cannot fall back to reflection.
- `SessionWriter`: `StartAsync` creates `session-<guid>/` and `shots/` under a caller-supplied root and appends one header line to `events.ndjson`. `AppendEventAsync` assigns a 1-based `index` and flushes that line. `SaveScreenshotAsync` writes caller bytes to `shots/0001.png` (forward slashes in the stored path) and does not decode or draw on them. `StopAsync` reads the log and publishes `session.json` by writing a temp file in the same directory, flushing it, then renaming. `RecoverAsync` rebuilds a missing `session.json` from the log and drops a truncated last line. A corrupt earlier line fails recovery and does not publish a file.
- `ScreenshotCoordinates.ToScreenshotPixel`: screenshot pixel = virtual-screen point minus the capture origin (monitor bounds when the shot is the whole monitor). Inputs are physical pixels. `monitor.scale` is checked (positive and finite) and not multiplied or divided in. Monitor right/bottom edges are exclusive.
- `TypedText`: `SessionJson.Serialize` / `SerializeEvent` and `AppendEventAsync` throw `InvalidOperationException` ("Typed text must not be persisted.") when `text` is non-null, and the message does not include the text. Recovery runs `TypedText.Cleared` before it writes `session.json`, so a non-null `text` on a log line becomes null in the document. There is no `captureTypedText` switch.
- Tests in `recorder/tests/SopRecorder.Tests/`. The round-trip reads the `session.json` fence from `SPEC.md` (copied to the test output). No committed fixture contains typed text. The rejection and strip tests build a sentinel at runtime (`new string('x', 32)` / `new string('q', 24)`); those strings are not in the repo, and the tests assert they never appear in `session.json` or in the log the writer itself produced.
- Readings taken from the example, not left open: `index` is 1-based (`"index": 1` on the only event). `t` / `startedAt` / `endedAt` are ISO-8601 UTC (`2026-12-07T16:52:04.120Z`, whole seconds omit the fraction). Bounds are `[x, y, width, height]` because element `[1170, 372, 80, 30]` cannot be left/top/right/bottom. Scale is metadata beside physical bounds (the 2560×1440 monitor at `1.5` is the physical size).

### Acceptance check results

- [x] Linux, SDK 10.0.404 (`dotnet-install.sh --channel 10.0`), `cd recorder && dotnet build && dotnet test` — exit 0.

```
Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:01.18
```

```
Passed!  - Failed:     0, Passed:    23, Skipped:     0, Total:    23, Duration: 137 ms - SopRecorder.Tests.dll (net10.0)
```

Only `SopRecorder.Tests.dll` ran. The same `VSTEST_ARTIFACTS_DIRECTORY` notice as T-002 was printed; it is not a failed test.

- [x] Named tests (xUnit display name, method in parentheses):
  - SPEC example round-trip (`Spec_example_round_trip`)
  - Atomic write leaves no partial file (`Atomic_write_leaves_no_partial_session_json`)
  - Crash recovery from a truncated events.ndjson (`Crash_recovery_from_truncated_events_ndjson`)
  - Negative-origin monitor (`Negative_origin_monitor`) — left of primary and above primary
  - Scale factor 100% (`Scale_factor_100`)
  - Scale factor 125% (`Scale_factor_125`)
  - Scale factor 150% (`Scale_factor_150`) — SPEC example point (1204, 388)
  - Scale factor 200% (`Scale_factor_200`)
- [x] CI on the PR, `windows-latest`, SDK 10.0.404: **success**. One fix round.
  - First PR run failed: https://github.com/BseLilly/SOP-BSE/actions/runs/47885953603 — `Append_rejects_non_null_text` hit a Windows sharing violation by calling `File.ReadAllText` on `events.ndjson` while the writer still held it. 22 passed, 1 failed. Build had already succeeded.
  - Fix `c2803d2` reads that log after dispose. Push run success: https://github.com/BseLilly/SOP-BSE/actions/runs/47886222310
  - PR run success (this is the run for the code under review): https://github.com/BseLilly/SOP-BSE/actions/runs/47886232652 — job https://github.com/BseLilly/SOP-BSE/actions/runs/47886232652/job/146863953844. `Build succeeded. 0 Warning(s). 0 Error(s).` Test: `Passed! - Failed: 0, Passed: 23, Skipped: 0, Total: 23` for `SopRecorder.Tests.dll` only. `actions/checkout@v4` still logs the Node.js 20 deprecation annotation; the job succeeded.
- [x] PR: https://github.com/BseLilly/SOP-BSE/pull/3

### Deviations from the ticket

- `SessionWriter.StartAsync` takes the sessions root instead of hardcoding `%LOCALAPPDATA%\SopRecorder\sessions`. Core stays free of Windows paths so the Linux tests can use a temp directory. The tray app should pass that root later.
- The first line of `events.ndjson` is a session header (schema, id, recorder version, `startedAt`, machine, `endedAt: null`, no events), then one event per line. SPEC §6 does not mention the log. The header is how recovery rebuilds `session.json` from that file alone. A truncated header with no complete line fails recovery.
- New session ids are `Guid` format `D` (lowercase). The model keeps `sessionId` as a string, so the SPEC example value `uuid` still round-trips.
- No package was added. System.Text.Json is the shared-framework source generator.

### Blocked / Questions for PM

1. What should `endedAt` be when `session.json` is rebuilt after a crash? SPEC §6 only shows it on a recording that stopped. **Suggested answer, already implemented in `CrashRecoveryEndedAt`:** null. Stop never ran, so there is no end time. The last event's `t`, or the clock time when recovery happens to run, would both invent one. A future zod schema that requires a string timestamp would need to allow null for this case, or we change this one property.

Not blocking, and not left open in the code: `index` is 1-based, bounds are `[x, y, width, height]`, coordinates stay in physical pixels, and scale is stored beside them. The SPEC element rectangle and the Per-Monitor V2 note in `docs/RECORDER.md` settle those.

### Suggested follow-ups

- `docs/RECORDER.md` still describes `charCount` on `type` events and a `{"type":"pause"}` marker. Neither is in SPEC §6. This ticket did not add fields. Add them only when SPEC §6 does.
- Wire `captureTypedText` in a later ticket. Until then the writer always rejects non-null `text`, including password fields (they can still be stored as `isPassword: true` with `text: null`).
- The tray's startup scan ("any folder with `events.ndjson` and no `session.json`") should call `SessionWriter.RecoverAsync`. This ticket is the primitive, not the scan.
- Decide whether the upload zip includes `events.ndjson`. It is a crash log, not part of the SPEC §6 folder.
- `session.json` round-trip against `samples/` waits on the real sample sessions.
- `actions/checkout@v4` still annotates Node.js 20 on `windows-latest`. Same as T-002. The job succeeded.

### Docs updated

- `docs/RECORDER.md` — session lifecycle (header line in `events.ndjson`, atomic `session.json` on stop, truncated-line recovery, `endedAt` null, writer rejects non-null `text`), DPI / bounds / `ScreenshotCoordinates`, and the Core folder list. `charCount` and `pause` are called out as not in SPEC §6.
- `docs/TESTING.md` — unit-test list now names the SPEC example round-trip, the coordinate tests, and the writer tests. `samples/` round-trip is still later.
