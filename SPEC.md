# SOP Recorder — Project Spec

> Status: Draft v0.1 · Owner: TBD · Last updated: 2026-12-07
> Items marked **[ASSUMPTION]** are defaults chosen to unblock work. Confirm or change them before Milestone 1 ends.

## 1. Problem

Writing SOPs for desktop software is slow. Someone has to do the task, take screenshots, crop them, and type out every step. The docs go stale quickly and nobody wants to update them.

## 2. Product in one sentence

The user hits **Record**, does the task in any Windows app, and hits **Stop**. They get a step-by-step SOP draft with an annotated screenshot and written instructions for every step, ready to edit and share.

## 3. Goals / Non-goals

**Goals (v1)**
- Record clicks and text entry in any Windows desktop app.
- Identify *what* was clicked by name (e.g. "Post button"), not just where.
- Auto-generate clear step text, then let the user edit it.
- Export to PDF; share via link.

**Non-goals (v1)**
- macOS / Linux recorder.
- Browser extension (desktop recorder covers browsers well enough for v1).
- Video recording, voiceover, playback/automation of SOPs.
- Real-time collaboration in the editor.

## 4. Users

- **Author:** the person who knows the process and records it (e.g. office/admin staff, PMs, field leads).
- **Reader:** the person following the SOP (new hires, crews, other offices).
- **Admin:** manages workspace, users, privacy settings.

## 5. Architecture

```
┌──────────────────────┐     upload (zip)     ┌──────────────┐      ┌──────────────────┐
│  Desktop Recorder    │ ───────────────────▶ │   Backend    │ ◀──▶ │  Web App          │
│  (Windows tray app)  │                      │  API + jobs  │      │  editor / viewer  │
│  hooks + UIA + shots │                      │  DB + files  │      │  export / share   │
└──────────────────────┘                      └──────┬───────┘      └──────────────────┘
                                                     │
                                              ┌──────▼───────┐
                                              │  AI service  │
                                              │ text + vision│
                                              └──────────────┘
```

### 5.1 Desktop Recorder **[ASSUMPTION: Windows only]**
- **Language:** C# / .NET 10 (target framework `net10.0-windows`), confirmed by the user 2026-12-07
- **UI:** System tray app (WPF), with Record / Pause / Stop and a global hotkey (default `Ctrl+Shift+R`).
- **Input capture:** low-level mouse + keyboard hooks (`SetWindowsHookEx`, `WH_MOUSE_LL`, `WH_KEYBOARD_LL`).
- **Element detection:** UI Automation via **FlaUI** (`AutomationElement.FromPoint`).
- **Screenshots:** capture active window (fallback: full monitor containing the click). Start with `Graphics.CopyFromScreen`; move to `Windows.Graphics.Capture` if perf/quality requires.
- **Output:** a local session folder (see §6), zipped and uploaded on Stop.
- Works offline; uploads queue until connected.

### 5.2 Backend
- **Stack:** Next.js API routes (TypeScript) + Postgres + S3-compatible object storage **[ASSUMPTION]**
- Receives session zips, unpacks, stores screenshots, creates SOP + Steps records.
- Runs the **step-generation pipeline** (§7) as a background job.

### 5.3 Web App
- Same Next.js app.
- SOP list, SOP editor (step cards), read-only viewer, PDF export, share links.

## 6. Recording data format

Each recording is a folder:

```
session-<uuid>/
  session.json
  shots/
    0001.png
    0002.png
    ...
```

**session.json**
```json
{
  "schemaVersion": 1,
  "sessionId": "uuid",
  "recorderVersion": "0.1.0",
  "startedAt": "2026-12-07T16:52:00Z",
  "endedAt": "2026-12-07T16:58:12Z",
  "machine": { "os": "Windows 11 23H2", "monitors": [{ "id": 0, "bounds": [0,0,2560,1440], "scale": 1.5 }] },
  "events": [
    {
      "index": 1,
      "t": "2026-12-07T16:52:04.120Z",
      "type": "click",
      "button": "left",
      "screen": { "x": 1204, "y": 388, "monitor": 0 },
      "window": { "title": "Journal Entry - SAP Business One", "process": "SAP Business One.exe", "bounds": [0,0,1920,1080] },
      "element": {
        "name": "Post",
        "controlType": "Button",
        "automationId": "btnPost",
        "className": "Button",
        "bounds": [1170, 372, 80, 30],
        "isPassword": false,
        "parentChain": ["Toolbar", "Journal Entry"]
      },
      "labelSource": "uia",
      "shot": { "file": "shots/0001.png", "click": { "x": 1204, "y": 388 }, "captureBounds": [0,0,1920,1080] },
      "text": null,
      "keys": null
    }
  ]
}
```

Field notes (comments moved out of the example so it is valid JSON). `schemaVersion` stays 1.

| Field | Allowed values / meaning |
|---|---|
| `events[].type` | `click` \| `doubleClick` \| `rightClick` \| `type` \| `keyCombo` \| `select` |
| `events[].labelSource` | `uia` \| `vision` \| `none` |
| `events[].text` | Always `null` in a recording. A key combo does not use this field; see `keys`. See §8 |
| `events[].keys` | `keyCombo` only, otherwise `null`. A shortcut: zero or more of `Ctrl`, `Alt`, `Shift`, `Win` in that order, then one key. Examples: `Ctrl+S`, `Ctrl+Shift+N`, `F5`, `Alt+F4`. `F1`–`F24`, `Enter`, `Esc`, and `Tab` may stand alone. A letter or digit requires `Ctrl`, `Alt`, or `Win`. `A`, `Shift+A`, and `Shift+1` are not valid |

Rules:
- Coordinates are stored in **physical pixels**, plus the monitor scale factor. The click point is also stored *relative to the screenshot* so highlights render correctly.
- Highlights are drawn at render time, never baked into the PNG.
- Consecutive keystrokes into the same element collapse into one `type` event.
- A `keyCombo` event stores the shortcut in `keys` and leaves `text` null. No `keyCombo` is written while capture is paused for a blocklisted app, or when the focused field is a password (`isPassword`).

## 7. Step-generation pipeline

1. **Clean:** drop no-op events (clicks on empty space or window chrome with no element), dedupe rapid double-captures, merge typing.
2. **Label fallback:** for events where `element.name` is empty or `labelSource = none`, crop ~400×300 px around the click and ask a vision model: *"What UI element was clicked? Reply with label and type."* Set `labelSource = vision`.
3. **Rule-based text:** template per event type, e.g.
   - click Button → `Click **{name}**.`
   - click MenuItem → `Select **{name}** from the **{parent}** menu.`
   - type Edit → `Enter the {name} in the **{name}** field.`
   - keyCombo → `Press **{keys}**.`
4. **AI polish:** send the ordered step list (text + metadata, no images) to an LLM to produce a title, a one-paragraph purpose and improved step wording, and to merge trivial steps. The output must keep step IDs so edits map back to screenshots.
5. Save as the SOP draft. The author reviews it in the editor.

## 8. Privacy & security (v1 requirements)

- **Never** record raw keystrokes by default. `type` events store *that* typing happened and in which field, not the text. Admins may enable text capture per workspace.
- Password fields (`isPassword = true`): no text, and the field is auto-blurred in the screenshot.
- Visible recording indicator (tray icon + small on-screen badge) at all times while recording.
- Pause hotkey; per-app blocklist (e.g. password managers, banking).
- Signed installer (code signing cert) to avoid SmartScreen/AV flags.
- Uploads over HTTPS; screenshots stored private, served via signed URLs.

## 9. Known technical risks

| Risk | Impact | Mitigation |
|---|---|---|
| App exposes no UIA info (Citrix, RDP, custom-drawn) | Steps say "Click here" | Vision fallback (§7.2) |
| Elevated (admin) target apps block hooks/UIA | Missing events | Detect and warn; optional "run recorder as admin" |
| DPI scaling / multi-monitor coordinate mismatch | Highlights in wrong place | Store physical px + scale; test matrix (100/125/150%, 2 monitors) |
| Java apps | No labels | Document enabling Java Access Bridge; vision fallback |
| AV flags keyboard hook | Install blocked | Code signing; MSI for IT deployment |

## 10. Milestones

**M1 — Recorder proof (wk 1–2)**
- Tray app: Record / Stop.
- Captures clicks with UIA element info and a screenshot per click.
- Writes the `session-<uuid>/` folder per §6.
- ✅ Done when: recording a 10-step task in Notepad, Excel and File Explorer produces a correct `session.json` with names for ≥90% of clicks.

**M2 — Upload + basic editor (wk 3)**
- Upload zip → backend → SOP with step cards (screenshot + highlight + rule-based text).
- Edit text, delete/reorder steps.
- ✅ Done when: the recording from M1 appears as an editable SOP in the browser.

**M3 — AI + export (wk 4)**
- Vision fallback and AI polish (§7).
- PDF export; share link (view-only).
- ✅ Done when: a recording in a Citrix/remote-desktop app produces labeled steps, and the PDF is good enough to hand to a new hire.

**Later:** blur tool in editor, auto-blur PII, team workspaces, version history, macOS recorder, browser extension, Word export.

## 11. Open questions

1. Which specific apps will SOPs cover first? (Drives the test matrix and whether vision fallback is primary.)
2. Any Citrix / remote desktop usage?
3. Windows only for v1? **[ASSUMPTION: yes]**
4. Internal tool or product for sale? (Affects auth, billing, multi-tenancy.)
5. Hosting: cloud or on-premises?
6. Which AI provider / any data-residency requirements for screenshots sent to a model?
7. Export formats beyond PDF (Word? your own template/branding)?
