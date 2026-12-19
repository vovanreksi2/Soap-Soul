# Documentation index

Everything that is not a critical rule lives here, not in [`CLAUDE.md`](../CLAUDE.md), which is loaded whole into
every session and stays small. A detail that is needed more than once goes into one of these pages, with a link.
English only; the UI words are Ukrainian.

## Rules and how to work

- [`CLAUDE.md`](../CLAUDE.md): the critical rules, with links here.
- [`../README.md`](../README.md): what the app does, the domain rules and the architecture decisions, for a person.
- [`testing.md`](testing.md): test infrastructure and how to run it.
- [`design/vocabulary.md`](design/vocabulary.md): every word a person sees; wins over any prototype.
- [`../.claude/skills/deliver-change/SKILL.md`](../.claude/skills/deliver-change/SKILL.md): how a change is delivered (plan, architect, tests, PR, reviewer).

## Architecture (what cuts across features)

- [`architecture/domain.md`](architecture/domain.md): lines, categories, selection, costing, brewing, validation, and a checklist for a new line.
- [`architecture/server.md`](architecture/server.md): data, API, the ingredient query, MCP, language models, photos, seeding.
- [`architecture/client.md`](architecture/client.md): services, state, pages, keyboard, layout, line colours.

## Features (design and «In the code»)

- [`design/packs.md`](design/packs.md): ingredient packs («Фасовка») and «Ціни з сайтів»; «In the code» has the supplier sites.
- [`design/ingredients-screen.md`](design/ingredients-screen.md): «Комора»; «I. In the code» has its paging.
- [`design/v4-picker.md`](design/v4-picker.md): the ingredient picker, the photo-first form and tag filters; «In the code» has the picker.
- [`design/v4-recipe-landscape.md`](design/v4-recipe-landscape.md): the recipe screen from 1024 px.
- [`design/v4-brewing-art.md`](design/v4-brewing-art.md): the brewing picture.
- [`design/nocturne-design-system.md`](design/nocturne-design-system.md): the design tokens and the app's departures from them.
- [`deploy/azure.md`](deploy/azure.md): infrastructure and deployment.

## Design sources

Design reference: `docs/design/soap-and-soul-v4.html` (target prototype) and `docs/design/soap-and-soul-v4-brewing.html` (the page «Soap and Soul v4 Brewing»,
exported the same way; notes and what is not ported in `docs/design/v4-brewing-art.md`) with the agreed changes in `docs/design/v4-ux-review.md`;
the app is moving from v2/v3 to it in stages (`docs/changes/v4-renewal.md`, plan in `docs/changes/v4-technical-plan.md`).
The prototypes are exports of pages of the Claude Design canvas: a link to it means its current version, so read it again and
compare before working from a page (`docs/design/README.md`: how, the page list, what is exported). The prototype shows the gradient look,
the landscape tiles and the phone/tablet scheme, but keeps some of v4's wording («Перевірений», «Бракує: …»): `docs/design/vocabulary.md` wins over it.
Built from them: the picker (the look of «Комора»; footer, 60 + «Показати ще», no `Virtualize`, «Новий інгредієнт» as the first entry) and the photo-first ingredient form
(`PhotoPicker Inline`) at every width (`docs/design/v4-picker.md`); from 1024 px the recipe screen shows photo tiles with the left
column fixed and only the ingredients scrolling, CSS only on the same markup (`docs/design/v4-recipe-landscape.md`).

The pages and exports are listed in [`design/README.md`](design/README.md).

## History (what was decided and done; not rules)

- [`changes/v4-renewal.md`](changes/v4-renewal.md): the log of the renewal, stage by stage, with the owner's decisions; the status table is at the top.
- [`changes/v4-technical-plan.md`](changes/v4-technical-plan.md): the technical plan of stages 2–5.
- [`changes/ingredients-rework.md`](changes/ingredients-rework.md): the ingredients specification, with what is done and open.
- [`changes/line-colours-audit.md`](changes/line-colours-audit.md): the audit behind the line colours.
- [`design/v4-ux-review.md`](design/v4-ux-review.md): the agreed changes to the v4 prototype.
- [`design/design-chat-v2.md`](design/design-chat-v2.md): the first design conversation (v2); `design/soap-and-soul-mobile-v2.html` is its prototype.
- `design/soap-and-soul-v4*.html`: exports of the design canvas pages ([`design/README.md`](design/README.md)).
