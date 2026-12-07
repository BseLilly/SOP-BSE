# SOP Recorder

Record a task in any Windows app → get a step-by-step SOP with annotated screenshots and written instructions.

## How it works

1. **Record:** the Windows tray app captures each click, what was clicked (via UI Automation), and a screenshot.
2. **Upload:** on Stop, the session is zipped and uploaded.
3. **Generate:** the backend cleans the events, labels unknown elements with a vision model, and writes step text.
4. **Edit & share:** the author fixes anything in the web editor, then exports a PDF or shares a link.

## Repo layout

```
sop-recorder/
├── README.md              ← you are here
├── SPEC.md                ← product + architecture source of truth
├── CLAUDE.md              ← rules for AI coding agents working in this repo
├── TASKS.md               ← milestone task checklist
├── docs/
│   ├── RECORDER.md        ← Windows recorder design
│   ├── API_AND_DATA.md    ← database schema + HTTP API
│   ├── STEP_GENERATION.md ← cleaning, templates, AI prompts
│   ├── WEB_APP.md         ← editor, viewer, export
│   ├── PRIVACY_SECURITY.md
│   ├── TESTING.md         ← test matrix + fixtures
│   └── DECISIONS.md       ← architecture decision log
├── recorder/              ← C# / .NET 10 tray app           (to be created, M1)
├── web/                   ← Next.js app: API + editor       (to be created, M2)
└── samples/               ← example session folders for tests (to be created, M1)
```

## Read in this order

1. `SPEC.md`
2. `TASKS.md`
3. The `docs/` file for the part you're building.

## Quickstart (once code exists)

**Recorder** (Windows, .NET 10 SDK)
```powershell
cd recorder
dotnet build
dotnet run --project src/SopRecorder.App
```

**Web** (Node 20+, Postgres, S3-compatible storage such as MinIO for local work)
```bash
cd web
cp .env.example .env.local   # fill in DATABASE_URL, S3_*, AI_API_KEY
npm install
npx prisma migrate dev
npm run dev
```

## Status

Planning. See `TASKS.md` for progress.
