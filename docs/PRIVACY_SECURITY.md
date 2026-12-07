# Privacy & security

A recorder that hooks the keyboard and takes screenshots is sensitive by nature. These rules are product requirements, not nice-to-haves. Several companies will decide whether they allow the tool based on this page.

## What is captured

| Data | Captured? | Notes |
|---|---|---|
| Click position, button, time | Yes | |
| Element name/type/ID from UI Automation | Yes | |
| Window title, process name | Yes | Titles can contain file or customer names; the user can edit them out later |
| Screenshot per click (active window) | Yes | Not the whole desktop unless a fallback is needed |
| Key combos (Ctrl+S, Enter, Tab…) | Yes | |
| Typed text | **No** by default | Admin-only workspace setting `captureTypedText` |
| Text in password fields | **Never** | Enforced in the recorder **and** on the server |
| Anything while paused or in blocklisted apps | No | |
| Audio, video, clipboard | No | |

## Recorder requirements

- Visible indicator for the whole time hooks are active: a red tray icon plus an always-on-top badge "● Recording" (excluded from screenshots).
- Hooks are installed only while recording or paused. Never at idle.
- Pause hotkey and process blocklist (`RECORDER.md`).
- Password fields: the text is never stored, and the field's bounds are added to the step's `blurs` automatically.
- Local session data lives under `%LOCALAPPDATA%` (per user), deleted N days after upload.
- Signed binaries and installer (Authenticode). The installer is published with a SHA-256 checksum.
- No auto-start at Windows login by default.
- Logs never contain typed text, screenshots or window titles at default log level.

## Server requirements

- TLS everywhere. Private S3 buckets; signed URLs with a short expiry.
- API tokens are stored hashed (SHA-256); shown once; revocable; `lastUsedAt` tracked.
- The server **re-strips** typed text if the workspace setting is off (don't trust the client).
- Access control: every query is scoped by `workspaceId`; tests cover cross-workspace access.
- Share links: unguessable tokens, optional expiry, revocable, `noindex`.
- Blurs are flattened into exported images/PDFs (no recoverable pixels).
- Deleting an SOP removes its screenshots within 24 h (background job).
- Original upload zips are deleted after 30 days.

## AI providers

- The text polish sends **no images**, only step metadata.
- The vision fallback sends **cropped** screenshots (400×300 around the click), not full screens.
- Use an AI provider/plan that doesn't train on API data and supports the data-residency the customer needs. Document the provider in `DECISIONS.md`.
- Workspace setting `aiEnabled` (default on). When it's off, only rule-based text is used and no data goes to the AI provider.

## Threats to test

- Token theft from the recorder's settings file → store the token with Windows DPAPI (`ProtectedData`), not in plain JSON.
- Upload of a malicious zip (zip-slip, zip bomb) → validate paths, cap the unzipped size and file count.
- Crafted `session.json` → strict zod parsing; images re-encoded on the server (strips metadata, defeats malformed files).
- XSS through window titles or element names → render all captured text as text, never HTML.
