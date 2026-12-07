# Step generation pipeline

Input: a validated `session.json` plus screenshots. Output: an SOP draft (title, purpose, ordered steps).

```
events ──▶ 1 Clean ──▶ 2 Label fallback ──▶ 3 Rule text ──▶ 4 AI polish ──▶ steps
```
Every stage is a pure function that's easy to unit-test (except the AI calls, which go through an interface that can be mocked). Each stage must keep `sourceIndex`.

## 1. Clean

Apply in order:
1. Drop `pause` markers.
2. Drop clicks with no element **and** no visual change: the next screenshot is nearly identical (perceptual hash distance < 3) and nothing else happened within 2 s.
3. Collapse a `doubleClick` sent as two clicks on the same element within 500 ms into one `doubleClick`.
4. Drop a click on a text field directly followed by a `type` event in the same field. The type step covers it ("Enter X in Y").
5. Drop a click that just focuses a window (title bar or empty area), unless it switches to a different app. Then keep it as "Switch to {app}".
6. Collapse repeated scroll-bar or spinner clicks on the same element into one.

## 2. Label fallback (vision)

For events where `labelSource == "none"` or `element.name` is empty or generic ("", "Pane", "Custom"):

- Crop 400×300 px centered on the click (clamped to the image). Draw a 2 px red circle at the click point **on the crop only**.
- Call the vision model:

```
System: You identify user-interface elements in screenshots of business software.
User: [image] The user clicked inside the red circle in the app "{process}" (window: "{windowTitle}").
Reply with JSON only:
{"label": "<visible text or short description of the element>",
 "controlType": "Button|MenuItem|Tab|TextField|Checkbox|Dropdown|ListItem|Link|Icon|Other",
 "confidence": 0.0-1.0}
If there is no visible text, describe the icon briefly, e.g. "Save icon (floppy disk)".
```
- Validate with zod. If `confidence < 0.5`, keep the label but flag the step `needsReview = true` (shown in the editor).
- Batch with limited concurrency (5 parallel calls). Cache by the image hash.

## 3. Rule-based text

Use `element.name` (or the vision label), `controlType` and `parentChain[0]`. Bold UI labels with `**`.

| Event / control | Template |
|---|---|
| click Button / Hyperlink | `Click **{name}**.` |
| click MenuItem | `Select **{name}** from the **{parent}** menu.` (if no parent: `Click **{name}** in the menu.`) |
| click TabItem | `Open the **{name}** tab.` |
| click CheckBox | `Check **{name}**.` (or `Uncheck` if the toggle state is known) |
| click RadioButton | `Select **{name}**.` |
| click ComboBox, then ListItem | merge: `In **{combo}**, select **{item}**.` |
| click ListItem / TreeItem / DataItem | `Select **{name}** in the **{parent}** list.` |
| doubleClick | `Double-click **{name}**.` |
| rightClick | `Right-click **{name}**.` |
| type (Edit) | `Enter the {name lowercased} in the **{name}** field.` (if the text is captured: `Type "{text}" in the **{name}** field.`) |
| keyCombo | `Press **{keys}**.` (with known meanings: `Press **Ctrl+S** to save.`) |
| app switch | `Switch to **{app display name}**.` |
| no label at all | `Click the highlighted area.` + `needsReview = true` |

App display names: map process → friendly name (`EXCEL.EXE` → "Excel"); use the window title suffix as a fallback.

## 4. AI polish

One call per SOP with text and metadata only (no images, to keep it cheap and private).

**Input to the model**
```json
{
  "apps": ["SAP Business One", "Excel"],
  "steps": [
    {"id": 3, "text": "Click **Journal Entry**.", "action": "click", "control": "MenuItem", "parent": "Financials", "window": "SAP Business One"},
    {"id": 4, "text": "Enter the posting date in the **Posting Date** field.", "action": "type", ...}
  ]
}
```

**Prompt**
```
System: You turn recorded user actions into a clear standard operating procedure for a coworker.
Rules:
- Keep every step's "id". Never invent actions that are not in the input.
- Rewrite "text" to be short, imperative and specific. Keep UI labels in **bold** exactly as given.
- You may merge consecutive steps that are one logical action (e.g. open menu + pick item).
  Put the merged ids in "mergedIds" on the surviving step. Every input id must appear exactly once,
  either as an "id" or inside a "mergedIds".
- Do not add warnings, tips or explanations unless the action obviously needs one (e.g. "Post" is irreversible).
- Write a title (max 8 words, starting with a verb) and a one-paragraph purpose (max 40 words).
Reply with JSON only:
{"title": "...", "purpose": "...", "steps": [{"id": 3, "text": "...", "mergedIds": []}]}
```

**Validation (required)**
- zod schema check.
- Every input id is accounted for exactly once; no new ids. Otherwise retry once, then fall back to the rule text.
- No step text longer than 200 characters.
- Bold labels in the output must exist in the input (prevents made-up UI names). If not, use the rule text for that step.

## Regeneration rules

- Steps with `textSource = human` are sent to the model as fixed context, marked `"locked": true`, and their text is never replaced.
- "Regenerate one step" sends that step plus 2 neighbors on each side for context.

## Model configuration

The model names come from `AI_TEXT_MODEL` and `AI_VISION_MODEL`. Keep provider-specific code behind one `AiClient` interface (`labelElement(crop, ctx)`, `polishSteps(input)`) so the provider can be swapped.

## Evaluation

Keep `web/test/fixtures/sessions/` with recorded sessions and hand-written expected SOPs. `npm run eval` runs the pipeline and reports:
- label accuracy (vision vs. a hand label),
- id-integrity failures (must be 0),
- made-up label rate (must be 0),
- human rating of the steps, 1–5 (manual, recorded in `eval-results.md`).
