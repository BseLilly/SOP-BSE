# TASKS

Tick items off as they pass their check. Each milestone's "done" check is in SPEC §10.

## M0 — Setup
- [ ] Answer the open questions in SPEC §11 (at least 1–3)
- [ ] Create git repo; add these docs
- [ ] Pick 3–5 real apps for the test matrix (`docs/TESTING.md`)
- [ ] Order a code-signing certificate (it takes days to issue)

## M1 — Recorder proof (weeks 1–2)
- [ ] Scaffold `recorder/` solution: `SopRecorder.App` (WPF tray), `SopRecorder.Core` (capture logic), `SopRecorder.Tests`
- [ ] App manifest: Per-Monitor DPI Aware v2
- [ ] Tray icon with Record / Pause / Stop, global hotkey `Ctrl+Shift+R`
- [ ] On-screen "Recording" badge (click-through window, excluded from capture)
- [ ] Low-level mouse hook → event queue
- [ ] Worker: UIA `FromPoint` → element info (name, controlType, automationId, className, bounds, isPassword, parentChain)
- [ ] Screenshot on mouse-down (active window, with monitor fallback)
- [ ] Keyboard hook → typing aggregation per focused element; key combos
- [ ] Ignore clicks on the recorder's own windows
- [ ] Process blocklist (config)
- [ ] Write `session-<uuid>/session.json` + `shots/*.png` per SPEC §6
- [ ] Unit tests: typing aggregation, coordinate conversion, JSON serialization
- [ ] Add 3 sample sessions to `samples/` (Notepad, Excel, File Explorer)
- [ ] ✅ Check: ≥90% of clicks named in the 3 sample sessions

## M2 — Upload + basic editor (week 3)
- [ ] Scaffold `web/` (Next.js, Prisma, zod, auth)
- [ ] DB schema from `docs/API_AND_DATA.md`; first migration
- [ ] Recorder sign-in (device code / API token) and upload queue
- [ ] `POST /api/recordings` → presigned upload → `/complete`
- [ ] Job: unzip, validate `session.json`, store shots, create SOP + steps
- [ ] Rule-based step text (`docs/STEP_GENERATION.md` §3)
- [ ] SOP list page
- [ ] Editor: step cards, screenshot + highlight overlay, edit text, delete, reorder
- [ ] ✅ Check: a sample session shows up as an editable SOP

## M3 — AI + export (week 4)
- [ ] Vision fallback for unlabeled steps
- [ ] AI polish (title, purpose, step wording, merges)
- [ ] "Regenerate text" button per step and per SOP
- [ ] Read-only viewer + share links
- [ ] PDF export
- [ ] Editor blur tool (manual)
- [ ] ✅ Check: a Citrix/RDP session produces labeled steps; PDF approved by one real reader

## Later
- [ ] Auto-blur PII (emails, phone numbers, account numbers) via OCR
- [ ] Team workspaces + roles
- [ ] Version history
- [ ] Word export / branded templates
- [ ] MSI installer + Intune deployment notes
- [ ] macOS recorder
- [ ] Browser extension
