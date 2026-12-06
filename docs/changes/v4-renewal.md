# v4 renewal — what changes and why

The app is being updated to the owner's "Soap and Soul v4" prototype
([`docs/design/soap-and-soul-v4.html`](../design/soap-and-soul-v4.html)), which is built around two scenarios:
**brew a batch** of an existing recipe and **invent a new recipe**. The main device is a tablet in the workshop;
the phone layout keeps working.

The work goes in stages. Every stage ends with an architecture review (how the change interacts with the rest of
the system), tests, updated documentation, a section in this file, and the owner's approval before the next stage.

| Stage | Scope | Status |
|---|---|---|
| 1 | UX/UI review of v4: consistency, clarity, simplicity | Waiting for approval |
| 2 | Data model and API | Planned |
| 3 | Recipe list | Planned |
| 4 | Recipe screen | Planned |
| 5 | Brewing mode | Planned |
| 6 | Final review: independent check for scope, over-engineering and bugs; happy-path testing | Planned |

Baseline before the renewal: `dotnet build` with 0 warnings; 104 tests green (Domain 40, API 51, UI 13).

## Stage 1 — UX/UI review

### Owner decisions

- The recipe list keeps the swipe actions; there is no «⋯» on list cards (the recipe screen gets «⋯»).
- Per-line vocabulary: soap «Зварити / Варіння / Варили / Партію зварено», perfume «Змішати / Змішування /
  Змішували / Партію змішано». Kept in one place so a future line (e.g. candles) adds its own words there.
- No manual draft switch: «Чернетка» is cleared by the first recorded batch only.
- No «Новий рецепт» chooser sheet: «Новий рецепт» creates an empty recipe; variants come from the swipe «Варіант»
  and from «⋯» → «Створити варіант» on the recipe screen.
- The «Дорожчі спершу» sort is dropped; «Дублювати» becomes «Варіант» (a draft copy named «… — варіант», without the
  photo and batch history).

### What was done

- **Design review** ([`docs/design/v4-ux-review.md`](../design/v4-ux-review.md)): v4 was rendered on the three target
  screens and compared with the running app. Verdict: build both scenarios, but with fewer concepts — one stock flag
  instead of `inStock` + `ranOut`, an automatic «Чернетка» tag instead of a manual status, one name for the copy
  («Варіант»), one vocabulary (about 15 near-synonyms dropped). It also lists defects of v4 to fix while
  implementing: the phone list header overflows, cards are twice as tall as today, a failed «Партію зварено» loses
  the batch, brewing progress is lost on exit, the mold is treated as a consumable, toasts cover controls on phones,
  several targets are below 44 px.
- **Architecture review** ([`v4-technical-plan.md`](v4-technical-plan.md)): how each recommendation interacts with
  Domain, Data (both database providers), API, MCP, voice drafts and the client state. Main decisions: batches are
  separate records, so brewing never changes the recipe's `Version` (no conflict with the open editor); recording a
  batch is an idempotent `PUT` with a client id (safe retry on workshop Wi-Fi); recipe delete is undone through a
  restore endpoint on top of the existing soft delete. The «Зварити» entry points move to stage 5, where the brewing
  screen they open is built.
- **Docs**: the v4 prototype is in `docs/design/`; README and CLAUDE.md point to it, the review and this log.

### Tests

No code changed in this stage. Baseline run: `dotnet build` with 0 warnings, 104 tests green
(Domain 40, API 51, UI 13).
