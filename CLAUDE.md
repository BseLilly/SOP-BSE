# CLAUDE.md — instructions for AI coding agents

Read this before making any change in this repo.

## Source of truth

- `SPEC.md` defines the product, architecture and the `session.json` format. If code and SPEC disagree, ask; don't silently pick one.
- `docs/*.md` hold the detailed design for each part. Read the relevant one before starting a task.
- `TASKS.md` is the work list. Work one task at a time and tick it off when its "done" check passes.
- Record any new architectural choice in `docs/DECISIONS.md` (new ADR entry).

## Repo parts

| Folder | Stack | Notes |
|---|---|---|
| `recorder/` | C# / .NET 10 (`net10.0-windows`), WPF tray app, FlaUI (UIA3) | Windows only |
| `web/` | Next.js (App Router) + TypeScript, Prisma, Postgres, S3-compatible storage | API + editor in one app |
| `samples/` | session folders | Test fixtures, never real customer data |

## Commands

```bash
# recorder
cd recorder && dotnet build && dotnet test

# web
cd web && npm run lint && npm run typecheck && npm test
npx prisma migrate dev --name <change>
```

Run lint, typecheck and tests for the part you changed before calling a task done.

## Hard rules

1. **Never record or log typed text** unless the workspace setting `captureTypedText` is on. That covers logs, debug output and test fixtures too. Password fields are never captured.
2. **`session.json` schema changes** require bumping `schemaVersion`, updating SPEC §6, the C# models, the TS parser and the sample fixtures in the same change.
3. **Never bake highlights or blurs into original screenshots.** Store originals; render overlays. (Exported PDFs are the exception: they're flattened output.)
4. **Low-level hook callbacks must return fast.** No UI Automation, disk I/O or screenshots inside the hook callback. Enqueue and process on a worker. See `docs/RECORDER.md`.
5. **AI output must keep step IDs.** The polish step may reword and merge, never invent steps or drop IDs without listing them as merged. See `docs/STEP_GENERATION.md`.
6. Don't add dependencies without saying why in the PR/commit message.
7. No secrets in code. Use env vars (`web/.env.example` lists them).

## Conventions

- **C#:** nullable enabled, `async` all the way, one class per file, `record` types for data models matching `session.json`.
- **TypeScript:** strict mode; validate all external input (uploads, API bodies, AI responses) with **zod**.
- Names: the product is "SOP Recorder"; a recording is a **session**; a processed document is an **SOP**; its items are **steps**.
- Tests sit next to code (`*.test.ts`) or in `recorder/tests/`.

## When unsure

Ask a question in the PR/task instead of guessing on anything that touches privacy, the data format, or the AI prompts.
