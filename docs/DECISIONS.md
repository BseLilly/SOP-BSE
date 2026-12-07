# Architecture decision log

Add new entries at the bottom. Format: context → decision → consequences. Don't edit accepted entries; add a new one that replaces them.

---

## ADR-001: Desktop recorder, not a browser extension
**Status:** Accepted · 2026-12-07
**Context:** The SOPs cover desktop software, not only web apps.
**Decision:** The core capture tool is a native desktop recorder. A browser extension is deferred.
**Consequences:** We need OS hooks, an installer, code signing and IT deployment. Browsers are still covered through UI Automation, with fewer details than an extension would get.

## ADR-002: Windows first, C# / .NET 8 + FlaUI
**Status:** Proposed (confirm with SPEC §11 Q3)
**Context:** The target users are mostly on Windows. UI Automation is the best way to identify clicked elements, and FlaUI is a mature .NET wrapper for it.
**Decision:** Build the v1 recorder in C# / .NET 8 with WPF and FlaUI.UIA3.
**Consequences:** A Mac version would be a separate codebase later. Alternatives considered: Tauri/Rust (cross-platform but more native plumbing), Electron (larger app, still needs native modules), Python (prototype only).

## ADR-003: Vision model as fallback for element labels
**Status:** Accepted · 2026-12-07
**Context:** Citrix/RDP, custom-drawn and some legacy apps expose no UI Automation data.
**Decision:** When UIA gives no usable name, send a cropped screenshot to a vision model to label the element.
**Consequences:** It costs money per unlabeled click, and some screenshot data goes to the AI provider (see PRIVACY_SECURITY.md). The workspace setting `aiEnabled` can turn it off.

## ADR-004: Keep screenshots original; overlays rendered
**Status:** Accepted · 2026-12-07
**Decision:** Highlights, blurs and crops are stored as boxes and rendered on top. Flattening happens only in exports.
**Consequences:** Edits are non-destructive and can be redone. Exports must flatten blurs reliably.

## ADR-005: One Next.js app for API and editor
**Status:** Proposed
**Context:** A small team; v1 scope is modest.
**Decision:** One Next.js app (route handlers for the API, pages for the UI), Postgres via Prisma, S3-compatible storage, pg-boss for jobs.
**Consequences:** Simple to deploy. If processing gets heavy, the job worker can move to its own service without API changes.

## ADR-006: AI provider
**Status:** Open
**Decision:** TBD. Requirements: no training on API data, vision support, acceptable data residency. Code goes behind the `AiClient` interface.
