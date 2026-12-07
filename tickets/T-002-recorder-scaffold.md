# T-002: Recorder solution scaffold

**Milestone:** M1   **Status:** In review   **Depends on:** T-001

## Goal

An empty recorder solution that builds and runs tests, with platform-neutral logic separated so it can be tested on Linux.

## Read first

- CLAUDE.md
- docs/RECORDER.md
- docs/TESTING.md
- SPEC.md §5.1

## Scope

- Do: `recorder/SopRecorder.sln` with `src/SopRecorder.App` (WPF, net10.0-windows, app.manifest with PerMonitorV2 DPI awareness, starts to tray placeholder only), `src/SopRecorder.Core` (net10.0, platform-neutral: models, coordinate math, typing grouping will live here later), `tests/SopRecorder.Tests` (xUnit, net10.0, references Core).
- Do: Nullable enabled, warnings-as-errors for nullable (e.g. `<WarningsAsErrors>nullable</WarningsAsErrors>`, ideally in a recorder/Directory.Build.props), `EnableWindowsTargeting` so the App project compiles on Linux. Add a `global.json` (in recorder/) pinning the .NET 10 SDK feature band (e.g. version 10.0.100 with rollForward latestFeature, matching what you actually install) and a `recorder/.gitignore` for bin/obj.
- Do: one trivial placeholder test so `dotnet test` runs.
- Do: GitHub Actions workflow `.github/workflows/recorder.yml` running build + test on windows-latest (use actions/setup-dotnet with global-json-file: recorder/global.json; trigger on push and pull_request for paths recorder/** and the workflow file).
- Don't: hooks, UI Automation, screenshots, tray UI, session writing. No FlaUI/H.NotifyIcon yet. 'Tray placeholder' = App starts with no main window (ShutdownMode explicit, e.g. a minimal App.xaml with no StartupUri and a comment/TODO), nothing more.

## Acceptance check

- `cd recorder && dotnet build && dotnet test` passes on Linux (install the .NET 10 SDK on your VM, e.g. dotnet-install.sh --channel 10.0). Note: building a WPF project on Linux with EnableWindowsTargeting should work for build; if `dotnet test` on the whole sln tries to run the App, make sure only the test project runs tests.
- The CI workflow passes on windows-latest on the PR: wait for the run to finish (poll with gh), fix and push if it fails (max 2 fix rounds), and paste the run URL and result.
- PR URL in the handoff.

## Notes from PM

User decisions 2026-12-07: .NET 10; privacy defaults unchanged. Test apps will be Revit (desktop) plus Stratus and Field Ease (web apps in Chrome/Edge); nothing app-specific here.

## Handoff — T-002

**Result:** Done

### What changed

- `recorder/SopRecorder.sln` with three projects: `src/SopRecorder.App` (WPF, `net10.0-windows`), `src/SopRecorder.Core` (`net10.0`), `tests/SopRecorder.Tests` (xUnit, `net10.0`, references Core).
- App is a tray placeholder only: `App.xaml` has `ShutdownMode="OnExplicitShutdown"`, no `StartupUri`, and a TODO comment. No main window. `app.manifest` declares PerMonitorV2 (`dpiAwareness` plus `dpiAware` `true/pm`). `AssemblyInfo.cs` is the standard WPF `ThemeInfo` attribute.
- `recorder/Directory.Build.props` enables nullable, treats the `nullable` warning set as errors, and sets `EnableWindowsTargeting` so the WPF project builds on Linux.
- `recorder/global.json` pins SDK `10.0.400` with `rollForward: latestFeature`. `dotnet-install.sh --channel 10.0` installed 10.0.404; from `recorder/`, `dotnet --version` prints `10.0.404`.
- `recorder/.gitignore` ignores `bin/` and `obj/`.
- One placeholder test, `PlaceholderTests.Core_assembly_is_referenced`, asserts the Core assembly name. `CoreAssembly` is an empty marker type so that reference is real. No models, hooks, or session code.
- `.github/workflows/recorder.yml` runs `dotnet build` and `dotnet test` on `windows-latest` for `push` and `pull_request` when `recorder/**` or the workflow file changes. It uses `actions/setup-dotnet@v6` with `global-json-file: recorder/global.json`.
- `SopRecorder.App` references Core and sets `IsTestProject` false so `dotnet test` on the solution does not launch the tray app.

Packages added, test project only:

- `Microsoft.NET.Test.Sdk` 18.12.0 — VSTest host. `dotnet test` needs it to discover and run tests. Current stable; the SDK's `dotnet new xunit` template still pins 17.14.1, which this SDK reports as outdated.
- `xunit` 2.9.3 — xUnit framework (`[Fact]`, `Assert`) for the placeholder test. Latest stable v2.
- `xunit.runner.visualstudio` 4.0.2 — adapter that runs xUnit v2 tests under `dotnet test` / VSTest. Latest stable; supports xUnit v1, v2, and v3.

`coverlet.collector` (pulled in by the xUnit template) was not added. Coverage is outside this ticket.

### Acceptance check results

Linux, SDK 10.0.404 (`dotnet-install.sh --channel 10.0`), from a clean `bin/`/`obj/`:

`dotnet --version` (cwd `recorder/`):

```
10.0.404
```

`cd recorder && dotnet build && dotnet test` — exit 0.

```
  Determining projects to restore...
  Restored /agent/repos/SOP-BSE/recorder/src/SopRecorder.Core/SopRecorder.Core.csproj (in 189 ms).
  Restored /agent/repos/SOP-BSE/recorder/src/SopRecorder.App/SopRecorder.App.csproj (in 194 ms).
  Restored /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/SopRecorder.Tests.csproj (in 823 ms).
  SopRecorder.Core -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.Core/bin/Debug/net10.0/SopRecorder.Core.dll
  SopRecorder.Tests -> /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll
  SopRecorder.App -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.App/bin/Debug/net10.0-windows/SopRecorder.App.dll

Build succeeded.
    0 Warning(s)
    0 Error(s)

Time Elapsed 00:00:02.22
  Determining projects to restore...
  All projects are up-to-date for restore.
  SopRecorder.Core -> /agent/repos/SOP-BSE/recorder/src/SopRecorder.Core/bin/Debug/net10.0/SopRecorder.Core.dll
  SopRecorder.Tests -> /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll
Test run for /agent/repos/SOP-BSE/recorder/tests/SopRecorder.Tests/bin/Debug/net10.0/SopRecorder.Tests.dll (.NETCoreApp,Version=v10.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:     1, Skipped:     0, Total:     1, Duration: 9 ms - SopRecorder.Tests.dll (net10.0)
VSTEST_ARTIFACTS_DIRECTORY environment variable was not found, falling back to a user-private temporary directory. This is most likely caused by an outdated Microsoft.NET.Test.Sdk package reference in the test project.
```

Only `SopRecorder.Tests.dll` ran (1 passed). The App project was not executed. The `VSTEST_ARTIFACTS_DIRECTORY` line is printed by `Microsoft.TestPlatform.CrossPlatEngine` 18.12.0 (the host that ships with this Test.Sdk) when that env var is unset. It is not a failed test; the same line appears with the template's 17.14.1 pin. `PerMonitorV2` is embedded in the built `SopRecorder.App.dll`. On the Windows CI run that line was not printed.

CI (`windows-latest`): **success**. No fix rounds.

- Push run on the scaffold commit `be1a52b`: https://github.com/BseLilly/SOP-BSE/actions/runs/47878585768 (job https://github.com/BseLilly/SOP-BSE/actions/runs/47878585768/job/146836836213). `actions/setup-dotnet@v6` resolved the SDK to 10.0.404 (already on the runner). Build: `Build succeeded. 0 Warning(s). 0 Error(s).` App, Core and Tests all built. Test: `Passed! - Failed: 0, Passed: 1, Skipped: 0, Total: 1` for `SopRecorder.Tests.dll` only.
- Pull-request run on the handoff commit `8a6e482`: https://github.com/BseLilly/SOP-BSE/actions/runs/47878874314 — success, same result. `pull_request` path filters use the whole PR diff, so a ticket-only commit still matches `recorder/**` and the workflow runs again. This note is itself a commit, so one more identical run starts; its URL is not copied back here.
- Annotation (did not fail either job): `actions/checkout@v4` targets Node.js 20, which the runner forces onto Node.js 24.

PR: https://github.com/BseLilly/SOP-BSE/pull/2

### Deviations from the ticket

- `global.json` pins feature band `10.0.400`, not the example `10.0.100`. The installed SDK is 10.0.404, which is the 400 band (latest 10.0 SDK on the release index as of 2026-12-07). `rollForward` is `latestFeature`, as specified.
- `SopRecorder.App` references `SopRecorder.Core`. The ticket lists the projects and says logic is separated; it does not spell out the reference. The tray app is the Windows shell over the platform-neutral assembly.
- `IsTestProject` is false on the App so a solution-level `dotnet test` cannot treat the WinExe as a test project.
- Test package versions are the current stable ones above, not the older pins in the .NET 10 `dotnet new xunit` template. `coverlet.collector` from that template was left out.
- Workflow uses `actions/setup-dotnet@v6` so `rollForward: latestFeature` is honored when installing from `global.json`. `actions/checkout@v4` checks out the repo.

### Blocked / Questions for PM

None.

### Suggested follow-ups

- README still says `recorder/` is "to be created, M1".
- `docs/TESTING.md` matrix still has placeholder apps. PM note for this ticket: Revit, plus Stratus and Field Ease in Chrome/Edge. Nothing app-specific was added here.
- ADR-002 in `docs/DECISIONS.md` still says .NET 8 (PM-owned; already flagged on T-001).
- Tray icon, hooks, UIA, screenshots and session writing stay on the M1 list. `docs/RECORDER.md` names the Core folders those will add.
- `actions/checkout@v4` logs a Node.js 20 deprecation annotation on `windows-latest`. The job still succeeded. Move to a checkout major that runs on Node.js 24 when convenient.

### Docs updated

- `docs/RECORDER.md` — solution layout now matches the scaffold (project TFMs, `global.json`, `Directory.Build.props`, tray placeholder, test project). Feature folders and FlaUI / H.NotifyIcon / System.Text.Json are described as not created yet.
- `docs/TESTING.md` — unchanged. It does not describe a different project layout; the xUnit plan (coordinate conversion, typing flush, key combos, `session.json` round-trip) is still the later test list.
