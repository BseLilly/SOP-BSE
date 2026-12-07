# Backend: data model and API

Stack: Next.js (App Router) route handlers, Prisma + Postgres, S3-compatible storage, background jobs via a Postgres-backed queue (`pg-boss`) **[ASSUMPTION]**.

## Storage layout (S3)

```
recordings/{recordingId}/session.zip           # original upload (kept 30 days)
sops/{sopId}/shots/{stepId}.png                # originals, never modified
sops/{sopId}/exports/{exportId}.pdf
```
Buckets are private. Files are served through signed URLs (15 min expiry).

## Database schema (Prisma)

```prisma
model Workspace {
  id               String   @id @default(cuid())
  name             String
  captureTypedText Boolean  @default(false)
  createdAt        DateTime @default(now())
  members          Member[]
  sops             Sop[]
}

model User {
  id        String   @id @default(cuid())
  email     String   @unique
  name      String?
  members   Member[]
  tokens    ApiToken[]
}

model Member {
  id          String    @id @default(cuid())
  workspaceId String
  userId      String
  role        Role      @default(AUTHOR)
  workspace   Workspace @relation(fields: [workspaceId], references: [id])
  user        User      @relation(fields: [userId], references: [id])
  @@unique([workspaceId, userId])
}

enum Role { ADMIN AUTHOR VIEWER }

model ApiToken {                 // recorder auth
  id         String    @id @default(cuid())
  userId     String
  hash       String    @unique   // sha256 of token; raw token shown once
  label      String
  lastUsedAt DateTime?
  revokedAt  DateTime?
  user       User      @relation(fields: [userId], references: [id])
}

model Recording {
  id          String          @id @default(cuid())
  workspaceId String
  userId      String
  status      RecordingStatus @default(UPLOADING)
  error       String?
  schemaVersion Int?
  sopId       String?         @unique
  createdAt   DateTime        @default(now())
}

enum RecordingStatus { UPLOADING QUEUED PROCESSING READY FAILED }

model Sop {
  id          String    @id @default(cuid())
  workspaceId String
  authorId    String
  title       String
  purpose     String?
  status      SopStatus @default(DRAFT)
  createdAt   DateTime  @default(now())
  updatedAt   DateTime  @updatedAt
  steps       Step[]
  shares      ShareLink[]
  workspace   Workspace @relation(fields: [workspaceId], references: [id])
}

enum SopStatus { DRAFT PUBLISHED ARCHIVED }

model Step {
  id           String   @id @default(cuid())
  sopId        String
  position     Int                       // 1-based display order
  sourceIndex  Int?                      // event index in session.json; null for manual steps
  mergedFrom   Int[]                     // other event indexes merged into this step
  actionType   String                    // click | type | keyCombo | select | note
  text         String                    // current (possibly edited) text
  generatedText String?                  // last AI/rule text, for "reset"
  textSource   String   @default("rule") // rule | ai | human
  element      Json?                     // element block from session.json
  labelSource  String?                   // uia | vision | none
  shotKey      String?                   // S3 key
  shotWidth    Int?
  shotHeight   Int?
  highlight    Json?                     // {x,y,w,h} in screenshot px, editable
  blurs        Json     @default("[]")   // [{x,y,w,h}] in screenshot px
  needsReview  Boolean  @default(false)  // low-confidence or missing label; editor shows "needs review"
  sop          Sop      @relation(fields: [sopId], references: [id], onDelete: Cascade)
  @@index([sopId, position])
}

model ShareLink {
  id        String    @id @default(cuid())
  sopId     String
  token     String    @unique
  expiresAt DateTime?
  revokedAt DateTime?
  sop       Sop       @relation(fields: [sopId], references: [id], onDelete: Cascade)
}
```

Rule: if `textSource = human`, regenerating **never** overwrites `text`. It only updates `generatedText`, and the editor offers "use suggestion".

## HTTP API

All endpoints are JSON. Auth is a session cookie (web) or `Authorization: Bearer <apiToken>` (recorder). All bodies are validated with zod.

### Recorder
| Method | Path | Body / Notes | Returns |
|---|---|---|---|
| GET | `/api/me` | Check the token; returns user, workspace and `captureTypedText` | `{user, workspace, settings}` |
| POST | `/api/recordings` | `{schemaVersion, eventCount, sizeBytes}` | `{recordingId, uploadUrl}` (presigned PUT, 15 min) |
| POST | `/api/recordings/:id/complete` | none | `202 {status:"QUEUED"}` |
| GET | `/api/recordings/:id` | poll | `{status, sopId?, error?}` |

### Web app
| Method | Path | Notes |
|---|---|---|
| GET | `/api/sops` | list, `?q=&status=&cursor=` |
| GET | `/api/sops/:id` | SOP + steps + signed shot URLs |
| PATCH | `/api/sops/:id` | `{title?, purpose?, status?}` |
| DELETE | `/api/sops/:id` | soft delete → ARCHIVED |
| PATCH | `/api/steps/:id` | `{text?, highlight?, blurs?}`; setting text sets `textSource=human` |
| POST | `/api/sops/:id/steps` | add a manual step `{afterStepId, text, actionType:"note"}` |
| DELETE | `/api/steps/:id` | |
| POST | `/api/sops/:id/steps/reorder` | `{stepIds: string[]}` (full order) |
| POST | `/api/steps/:id/merge` | `{withStepId}` → keeps the first one's screenshot |
| POST | `/api/sops/:id/regenerate` | rerun AI polish (respects human edits) |
| POST | `/api/steps/:id/regenerate` | one step |
| POST | `/api/sops/:id/export` | `{format:"pdf"}` → `{exportId}`; poll then download |
| POST | `/api/sops/:id/share` | `{expiresInDays?}` → `{url}` |
| DELETE | `/api/share/:id` | revoke |
| GET | `/s/:token` | public read-only viewer page |

### Errors
`{ "error": { "code": "VALIDATION" | "NOT_FOUND" | "FORBIDDEN" | "CONFLICT" | "INTERNAL", "message": "..." } }`

## Processing job: `process-recording`

1. Download the zip, unzip to a temp dir. Reject if larger than 500 MB or more than 2,000 events.
2. Parse `session.json` with a zod schema for its `schemaVersion`. Unknown version → FAILED.
3. Check for leaked text: if the workspace has `captureTypedText = false`, null out any `text` fields (defense in depth).
4. Run the pipeline from `STEP_GENERATION.md` (clean → label fallback → rule text → AI polish).
5. Upload the screenshots and create the Sop + Steps in one DB transaction.
6. Recording → READY with `sopId`. On error → FAILED with the message; keep the zip for debugging.

## Env vars (`web/.env.example`)

```
DATABASE_URL=
S3_ENDPOINT=
S3_BUCKET=
S3_ACCESS_KEY=
S3_SECRET_KEY=
AI_API_KEY=
AI_TEXT_MODEL=
AI_VISION_MODEL=
APP_BASE_URL=
AUTH_SECRET=
```
