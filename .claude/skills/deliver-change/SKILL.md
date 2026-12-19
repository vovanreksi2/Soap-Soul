---
name: deliver-change
description: Deliver a change end to end with independent checks — plan first, run an architect review for consistency and interactions, implement with tests, open a PR, review it with a separate agent that sees only the PR and the task (fit to task, bugs, over-engineering, maintainability, security), then report the architect's and reviewer's conclusions for the owner to decide. Use for every change or task in this repo, and whenever the owner asks to "plan and implement with architect and reviewer", "перевір архітектором і ревʼюером", or "create a PR and review it with a separate agent".
---

# Deliver a change: architect → implement → PR → independent review

The owner decides; agents advise. Nothing found by the architect or the reviewer that changes the approved design
or the task is applied without the owner's answer.

Every change or task goes through this skill. Exception: a small fix (a typo, a broken link in docs) goes through the
reviewer only, without the architect. Any other skip only when the owner waives it for that task.

## Models

Set per agent (the `Agent` tool's `model` and `effort`), as the owner asked. The effort depends on the risk of the
change; the plan states the risk class and why.

| Role | Agent | model | effort: high-risk change | effort: ordinary change |
|---|---|---|---|---|
| Architect | `subagent_type: Plan` (read-only) | `opus` | `xhigh` | `high` |
| Implementer | `subagent_type: general-purpose` | `sonnet` (`opus` if the architect marks the work subtle) | `high` on `opus`, else default | `high` on `opus`, else default |
| Reviewer | `subagent_type: general-purpose`, fresh (not `fork`) | `opus` | `xhigh` | `high` |
| Lookup (optional) | `subagent_type: Explore` | `haiku` | default | default |

A change is high-risk when it touches any of: the data model or migrations; security (see `CLAUDE.md` § Security);
infra, the deploy pipeline or Key Vault; a new API endpoint; an outbound fetch (`ISiteReader`) or an LLM or MCP path;
the frozen seed and backfill files; the structure of lines or categories (`Categories.Lines`); `Domain` types shared
by client and server; or the save/`409` protocol. Everything else is ordinary. When unsure, treat it as high-risk.

Small fixes (a typo, a broken link in docs) go through the reviewer only, on `opus` with `medium` effort, whatever
their risk.

The architect's report names the implementer's model in «Implementation guidance»: `sonnet`, or `opus` with the
reason when the work is subtle (for example a migration in both projects, or logic the report cannot specify step by
step). The coordinator applies it at the Gate (step 2).

Lookup is for simple, mechanical tasks: finding files, listing the docs a change touches, grepping for a word or a
cited line. Its answer is a pointer, never a conclusion: the coordinator reads what it points to before relying on
it. It is never used for design, review or code changes.

The coordinating session runs on the session model and cannot switch itself (the owner can, with `/model`).
Keep the coordinator to orchestration, verification and reporting.

The owner can override any cell for a task.

## 0. Plan only, then wait

If the owner says «зараз тільки план», reply with the plan and stop. The plan names:

- the scope, as you understood it;
- the docs check (see «Docs at the plan stage» below): which docs the change touches and what must be updated;
- the steps below;
- the blockers, e.g. no .NET SDK (see Environment).

Ask only what changes the work: the scope, the test path, the effort level.

## Docs at the plan stage

Whoever builds the plan (the coordinator, then the architect) checks the documentation before any code:

- find the docs the change touches through `docs/README.md` (the feature's doc, `docs/architecture/*`, the owner
  decisions in `docs/design/*` and `docs/changes/v4-renewal.md`) and read them against the code;
- if a doc is stale, wrong or silent about what the change decides, the plan says what to update, and the update is the
  first commit (docs fixes need no owner answer; a change of an owner decision does);
- a new doc gets a line in `docs/README.md`; `CLAUDE.md` is touched only when a critical rule changes (it stays under
  10 KB).

## 1. Architect

Launch it in the background. Its prompt carries:

- the task: links to the design or task docs;
- the files to read: `CLAUDE.md`, `docs/README.md` (the index of every doc), the relevant docs, the code areas;
- what to check:
  - consistency of the docs with each other, with earlier decisions (`docs/design/v4-ux-review.md`,
    `docs/changes/v4-renewal.md`), with `CLAUDE.md`, README and the actual code;
  - interaction with the components: read the code, cite `file:line`;
  - both product lines (`Categories.Lines`);
  - wording: every new or changed visible string against `docs/design/vocabulary.md`; a new concept needs a row
    there, a replaced word goes to «Retired words»;
  - the docs check above: stale or missing documentation the change needs fixed or added;
  - tests affected;
  - security surface, including `CLAUDE.md` § Security and anything the change adds (endpoints, outbound fetches,
    LLM or MCP paths);
  - new design only (a new screen, component or visual pattern): check the plan with the `ui-ux-pro-max` skill
    (`.claude/skills/ui-ux-pro-max/SKILL.md`): `--domain ux` searches, `references/quick-reference.md` and
    `references/pro-rules.md`; the skill has no Blazor stack; never run its `--persist`, `--preview` or `--page`, which
    write files (`--design-system` only prints, but `--preview` needs it: do not run it here). Only the owner's decisions (recorded in docs as owner decisions, and `docs/design/vocabulary.md`)
    outrank the skill. Anything else (Nocturne, the prototypes, existing conventions in the code) may be departed
    from on the skill's advice, but the plan states the reason for each departure and the owner is told. Not at the
    reviewer stage.
- the output format, at most ~900 words, in these sections:
  - «Must fix in docs before coding»;
  - «Decisions for the owner», each with a recommendation;
  - «Departures on ui-ux-pro-max advice», each with its reason (only when the skill was used; «none» otherwise);
  - «Implementation guidance», with the implementer's model (see «Models»);
  - «Security»: what the change exposes, the `CLAUDE.md` § Security rules that apply, and what the implementer must
    guard and test; may be one line, «none» only after the check above;
  - «Tests to add/change»;
  - «Notes».

Save the report to the scratchpad, e.g. `brief/architect-report.md`: the implementer reads it there, and the final
report quotes it.

## 2. Gate

- Spot-check the architect's key claims in the code: grep the cited lines.
- Put «Decisions for the owner» to the owner with `AskUserQuestion`, recommendation first, and wait. Tell the owner
  every «Departure on ui-ux-pro-max advice» with its reason; the implementer's brief carries them.
- Take the implementer's model from «Implementation guidance»; tell the owner when it is `opus`.
- Documentation fixes do not need the owner's answer: they go into the first commit.

## 3. Implement

Launch the implementer in the background with a self-contained brief:

- `CLAUDE.md` rules to follow;
- the design docs, the path to the architect report and the departures the owner was told about;
- the architect's «Security» section, as requirements the implementer must meet and test;
- **the owner decisions, which override both**;
- visible text uses `docs/design/vocabulary.md` (words, per-line words, toast pattern); new concepts are added there;
- the work as separate commits: docs fixes → each part → tests → docs (the feature's own doc and a new section in
  `docs/changes/v4-renewal.md`; README when the user-facing description changes; `CLAUDE.md` only when a critical rule
  changes, and it stays under 10 KB: details go into a doc with a link);
- the baseline test counts;
- «never skip or weaken a test»;
- the commit attribution lines from the current system reminder;
- «commit locally, do not push»;
- for the final report: the commits, any deviations, the exact test counts.

## 4. Verify yourself

Do not trust the implementer's counts. Build and run the full suite:

```bash
export PATH=/root/.dotnet:$PATH DOTNET_CLI_TELEMETRY_OPTOUT=1
dotnet build                      # warnings are errors
dotnet test --no-build 2>&1 | grep -E "Passed!|Failed!"
```

If anything is red, report it with the output. Do not hide it.

## 5. Pull request

Push the branch with `git push -u origin <branch>`. A branch you create is named `claude/<task number>-<short description>`
(e.g. `claude/42-picker-tag-filters`); a branch the session's Git instructions name is used as given. Then create the PR with
`gh api` (REST only):

```bash
gh api repos/<owner>/<repo>/pulls -f title='…' -f head='<branch>' -f base=main -f body="$(cat body.md)"
```

The body has:

- a summary;
- the owner decisions;
- the tests, with counts;
- what was not verified;
- the PR footer from the system reminder.

Check the CI run for the PR head (`.github/workflows/deploy.yml` builds and tests every PR).

## 6. Independent reviewer

Start a **fresh** agent, not a fork, so it has none of this conversation. Give it only:

- the PR number and the repo;
- the task text: the owner's request, the design docs and the owner decisions.

Tell it to:

- read the change only through `gh api repos/<owner>/<repo>/pulls/<n>/files` and `/pulls/<n>`, and open other
  files only to understand the diff;
- not edit, push or comment.

It checks, each finding with `file:line`, a severity (blocking / should / nit) and a concrete failure scenario:

1. Fit to the task: missing or extra scope.
2. Bugs.
3. Over-engineering and what can be simplified.
4. Maintainability.
5. Security.
6. Wording: every visible string the PR adds or changes against `docs/design/vocabulary.md` (one word per concept,
   actions, toast pattern, «1 шт»); a new concept missing from the vocabulary is a finding.

## 7. Report to the owner

Reply in the owner's language, with:

- **Architect**: what was applied, what the owner decided, what is still open; every departure on ui-ux-pro-max
  advice, with its reason.
- **Reviewer**: findings by severity, each with your verification: confirmed / disputed and why.
- **Security**: whether each requirement from the architect's «Security» section was met.
- **Tests and CI**: the exact counts, and the CI result.
- The PR link.

Do not fix the review findings until the owner says which ones.

## Environment (this repo)

- The .NET 10 SDK installs from `dot.net` / `builds.dotnet.microsoft.com`. The personal environment «Soap-Soul»
  allows these hosts and its setup script installs the SDK. On another environment, propose the hosts with the
  environment tools first.
- Playwright Chromium for the UI tests, after a build:
  `tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/.playwright/node/linux-x64/node tests/SoapAndSoul.UI.Tests/bin/Debug/net10.0/.playwright/package/cli.js install chromium`
  (`pwsh` is not installed).
