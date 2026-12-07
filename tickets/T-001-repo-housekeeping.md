# T-001: Repo housekeeping

**Milestone:** M0   **Status:** In review
**Depends on:** none

## Goal
Make the docs consistent and the repo layout match the SOP before any code is written.

## Read first
- CLAUDE.md
- SPEC.md
- TASKS.md
- docs/API_AND_DATA.md
- docs/WEB_APP.md
- docs/DECISIONS.md

## Scope
- Do: rename `README copy.md` to `README.md`.
- Do: create `tickets/` (with this ticket) and an empty-template `docs/STATUS.md`.
- Do: make the SPEC.md §6 `session.json` example valid JSON (move the `//` comments into a field table or prose below it). No schema changes.
- Do: add `needsReview Boolean @default(false)` on Step in the Prisma schema in docs/API_AND_DATA.md so it matches docs/WEB_APP.md (it's a draft schema, no code exists).
- Do: update every .NET 8 / net8.0 mention to .NET 10 / net10.0-windows (user decision today: .NET 8 support ended Nov 10, 2026).
- Don't: edit docs/DECISIONS.md, TASKS.md or STATUS.md content beyond the empty template; the PM writes the ADRs and ticks TASKS.md. Don't touch privacy behavior.

## Acceptance check
- [ ] `rg -n "net8|\.NET 8" .` returns nothing outside history notes
- [ ] The SPEC.md §6 example parses with `python3 -m json.tool`
- [ ] README.md exists, `README copy.md` does not
- [ ] PR opened against main; paste its URL in the handoff

## Notes from PM
User confirmed 2026-12-07: .NET 10, keep privacy defaults, code-signing cert deferred, real test apps TBD from user.

## Handoff

## Handoff — T-001
**Result:** Partially done (all file changes made and verified locally; PR not opened, see Blocked)

### What changed
- `README copy.md` → `README.md` (git rename). Inside it: `.NET 8` → `.NET 10` in the repo tree line and the Quickstart "Recorder (Windows, .NET 10 SDK)" line; tree column alignment kept.
- `CLAUDE.md`: repo-parts table, recorder stack now `C# / .NET 10 (`net10.0-windows`), WPF tray app, FlaUI (UIA3)`.
- `SPEC.md` §5.1: language now `C# / .NET 10 (target framework `net10.0-windows`), confirmed by the user 2026-12-07` (the `[ASSUMPTION]` tag was dropped because the user decided it).
- `SPEC.md` §6: removed the three `//` comments from the `session.json` example (on `type`, `labelSource`, `text`) and added a "Field notes" table below the block with the same information. No fields, values or structure changed.
- `docs/API_AND_DATA.md`: Prisma `Step` model gains `needsReview  Boolean  @default(false)  // low-confidence or missing label; editor shows "needs review"` (after `blurs`). Matches docs/WEB_APP.md and docs/STEP_GENERATION.md, which already use `needsReview`.
- `docs/STATUS.md`: new, headings only: Current milestone, % done, Blockers, Last updated.
- `tickets/T-001-repo-housekeeping.md`: new, this ticket in AGENTS.md §3 format plus this handoff.

### Acceptance check results
- [x] `rg -n "net8|\.NET 8" .` — the only hits are the PM-owned ADR and this ticket's own text:
  ```
  ./tickets/T-001-repo-housekeeping.md:22:- Do: update every .NET 8 / net8.0 mention to .NET 10 / net10.0-windows (user decision today: .NET 8 support ended Nov 10, 2026).
  ./tickets/T-001-repo-housekeeping.md:26:- [ ] `rg -n "net8|\.NET 8" .` returns nothing outside history notes
  ./docs/DECISIONS.md:13:## ADR-002: Windows first, C# / .NET 8 + FlaUI
  ./docs/DECISIONS.md:16:**Decision:** Build the v1 recorder in C# / .NET 8 with WPF and FlaUI.UIA3.
  ```
  (Output captured before this handoff was appended. The ticket file now also matches on the lines of this handoff that quote that output; those are history notes too.)
  No hits in README.md, CLAUDE.md, SPEC.md, docs/RECORDER.md, docs/TESTING.md or TASKS.md (TASKS.md had none to begin with).
- [x] SPEC.md §6 example parses: extracting the ```json block under **session.json** and piping it to `python3 -m json.tool` → exit 0. (Same extraction on main @ c376bd3 fails: `Expecting property name enclosed in double quotes: line 12 column 46 (char 385)`.)
- [x] `ls README.md "README copy.md"` → `README.md` exists; `ls: cannot access 'README copy.md': No such file or directory`.
- [ ] PR against main: **not opened.** Branch `t-001-repo-housekeeping` was created on GitHub at c376bd3, but it has no commits yet, so a PR can't be opened.

### Deviations from the ticket
- SPEC.md §5.1: dropped the `[ASSUMPTION]` tag on the language line since .NET 10 is now a user decision. Easy to put back if the PM wants it to stay until the ADR is written.
- AGENTS.md §2 says the Dev must not edit `SPEC.md`. This ticket explicitly asked for SPEC.md §5.1/§6 edits, so I made them and touched nothing else in SPEC.md.

### Blocked / Questions for PM
1. **No way to push commits from the Dev's environment.** The GitHub connector can read files, create branches and open PRs, but it has no create/update/delete-file or push tool. `gh` is not logged in and plain `git push` has no credentials (`fatal: could not read Username for 'https://github.com'`). I tried both routes (connector, then git push); both failed. Options: (a) the user or a Cursor cloud agent with repo write access applies the ready patch (`git am T-001.patch`) and pushes to `t-001-repo-housekeeping`, then the PR opens; (b) the user runs `gh auth login` on the Dev box so future tickets can push directly; (c) the user applies the changes by hand. **Recommend (b)** for future tickets, with (a) for this one.
2. ADR-002 in docs/DECISIONS.md still says .NET 8 (lines 13 and 16). The PM owns that file. Suggest updating ADR-002 or adding a new ADR that replaces it: ".NET 10 (net10.0-windows), user decision 2026-12-07, .NET 8 support ended Nov 10, 2026."

### Suggested follow-ups
- CLAUDE.md still tells the coding agent to tick `TASKS.md` and add ADRs, which contradicts AGENTS.md (PM owns those). A small docs ticket could align them.
- AGENTS.md is not in the repo (it was shared as an attachment). Consider committing it so the roles live with the code.
- README.md's tree calls the root `sop-recorder/`, but the repo is `SOP-BSE`. Rename it, or keep it on purpose as the product name.

### Docs updated
- README.md (renamed), CLAUDE.md, SPEC.md §5.1 and §6, docs/API_AND_DATA.md (Step model), docs/STATUS.md (new template), tickets/T-001-repo-housekeeping.md (new)
