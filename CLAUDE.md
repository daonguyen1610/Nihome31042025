# CLAUDE.md

Nihome is NICON's management system: a React frontend (`nihomeweb`) and an ASP.NET Core 8 backend (`nihomebackend`), built and tested with Docker Compose. Work is spec-driven with [spec-kit](https://github.com/github/spec-kit). The project principles live in the constitution, imported here:

@.specify/memory/constitution.md

## Precedence

1. System and platform instructions.
2. The user's instructions for the current task.
3. The constitution, this file and the repository docs. `DESIGN.md` governs all authenticated admin UI.
4. Existing code conventions and local defaults.

When two repository rules conflict, the more specific and more recent one wins. Note the conflict, and ask the user when the choice could change business behavior or data.

## How to work

- **Think first.** State your assumptions. When a request has several readings, show them instead of picking one silently. When something is unclear, name it and ask. When a simpler approach exists, say so.
- **Ponytail.** Use the ponytail skill at level full for all coding and review: the smallest change that fully solves the task (constitution Principle VIII). Load it before you write, fix, refactor or review code. Switch level with `/ponytail lite|full|ultra`.
- **RBAC, always (mandatory).** Every view and action goes through a permission (constitution Principle X). Never check a role code or a department, and never bind a feature to one department. The one exception is an approval step, which lists roles and role groups that ADMIN chooses; the submitter picks one eligible person (constitution Principle X). Before you call a change done, search your diff for `RbacRoleCodes`, `ROLE_CODES`, `RoleEntity.Code` and `Department` checks outside approval steps.
- **Surgical.** Every changed line traces to the request. Match the existing style. Leave unrelated code, comments and formatting alone; mention unrelated dead code instead of deleting it. Remove only the imports, variables and functions your own change left unused.
- **Reuse.** Search before you write, especially `src/lib/`, `Services/` and the shared frontend utilities. Add no dependency without a reason.
- **Clean code, SOLID, patterns.** Code you write or change follows clean-code habits and SOLID (constitution Principle IX binds specs and plans too): names that state intent, small functions with one job, no duplicated logic, no magic values, guard clauses over deep nesting, and comments only for the why. Controllers stay thin, services depend on interfaces injected by DI, and a new case extends existing code instead of editing a growing `if` or `switch` chain. Use a design pattern (strategy, factory, repository and the like) only when it removes real duplication or branching that exists now, and name the pattern in the PR. Never add one for a case that may come later; Principle VIII and ponytail outrank a pattern. Follow the structure the module already uses. Do not restructure code you were not asked to change; report the smell instead.
- **Checkable goals.** Turn each task into a goal you can verify: a bug becomes a failing test that then passes, a refactor keeps the tests green. For multi-step work, write a short plan with a check per step.
- **Cost.** Read only the relevant files. Prefer targeted tests to the full suite, which is slow. Repeat no check without a reason. Never trade correctness or security for tokens.
- **Model and effort.** Use the model and effort that "Model and effort per step" sets for each step. For work outside that table: low effort for docs, formatting and routine fixes; high for hard debugging, architecture and security; extra high for critical changes. Raise it when new risk appears.
- **Review your own diff as a stranger's.** Read the whole relevant diff for logic errors, security holes, races, data integrity and regressions. Verify each finding in the code, separate confirmed bugs from possible risks, and report by severity. Never claim a test passed unless it ran. Approve nothing with an open critical issue.
- Record trade-offs, assumptions, blocked checks and residual risks.

## Spec-driven workflow

Read the module spec (`specs/001-*` to `specs/010-*`) before changing a module. It describes what is delivered today.

**Feature or business-rule change:** reuse the spec that already covers the area. Update it in place, mark new and changed rules `Target`, and flip them to `Implemented` in the same PR when delivered. Create a new `specs/<NNN>-*` directory only when no existing spec covers the area. A feature directory lives only until its PR merges: fold its rules into the module spec, move its API contracts into `docs/application_developer.md`, fix every link to it and delete the directory (constitution, "Spec-driven workflow").

Run the spec-kit skills in order, one at a time, and review each result before the next.

1. `/speckit-specify <what and why>`: writes the change into the existing spec. For a change to a module spec, keep the current branch, name the module spec as the target and the GitHub issue in the request, and do not let the skill create a directory or overwrite the spec with its template. If it created a `specs/<NNN>-*` directory, delete it. Only when no spec covers the area does it create `specs/<NNN>-<name>/spec.md`, which names its module spec and the GitHub issue.
2. `/speckit-clarify`: resolves every `[NEEDS CLARIFICATION]`. Ask the user; never guess a business rule.
3. `/speckit-plan <technical approach>`: writes `plan.md` with the Constitution Check, `research.md`, `data-model.md` and `contracts/`. For a change to an existing spec, keep these working artifacts (and `quickstart.md`, `tasks.md` and checklists) in the job's temporary directory, outside the repo, and summarize them in the PR body. When the skill ends, the `after_plan` hook in `.specify/extensions.yml` runs the `spec-review-gate` skill (mode `plan`); if it did not run, run it before `/speckit-tasks` and hand its merged findings to the Revise step.
4. `/speckit-tasks`, then `/speckit-analyze`: fix every critical finding before implementing.
5. `/speckit-implement`, then `/speckit-converge` until no gap is left, then `spec-review-gate` with `final`, which converge does not start by itself.
6. In the same PR, make the spec match the delivered behavior (rules flipped to `Implemented`, flowcharts updated, see "Flowcharts in specs"), and update `docs/user_guide.md` and `docs/application_developer.md` where behavior or contracts changed.

### Flowcharts in specs

Every `specs/<NNN>-*/spec.md` shows its flows as Mermaid diagrams in a `## Sơ đồ luồng` section, placed after the delivery-status table of the module spec. GitHub renders them; add no tool or dependency.

- Draw each status lifecycle as `stateDiagram-v2`, and each multi-step or cross-role process (approval chain, gate, handoff) as `flowchart`. Keep a diagram to about 15 nodes; split it when it grows.
- Draw only delivered behavior, taken from the spec's FRs and scenarios or from the code. Never draw a transition, actor or rule that nobody confirmed. A `Target` or `Open decision` item goes in the text under the diagram, not in the diagram.
- Quote node labels that contain punctuation (`["..."]`). Use ASCII state ids with `state "Tên" as id` for Vietnamese names.
- A change that alters a status, transition, gate or approver updates the diagram in the same PR. Draw the flow in the module spec, never in a feature directory.

**Bug fix, docs-only or no behavior change:** skip the spec flow and follow "Bug reports" below. If the fix changes what the module spec says, update the module spec too.

### Model and effort per step

Each step runs on a fixed model and effort. The speckit skills set theirs in their `SKILL.md` frontmatter, and the agents in `.claude/agents/` set theirs in their own frontmatter. A step without a skill or agent runs in the main session: switch with `/model` and `/effort` before it.

| Step | Model | Effort | Set by |
|---|---|---|---|
| Constitution | Sonnet | High | `speckit-constitution` skill |
| Specify | Sonnet | High | `speckit-specify` skill |
| Clarify | Sonnet | High | `speckit-clarify` skill |
| Plan | Sonnet | High | `speckit-plan` skill |
| Tasks | Sonnet | Medium | `speckit-tasks` skill |
| Review spec and plan | Opus (EGM comprehension and zoom-out: Sonnet) | High | `spec-review-gate` skill (`spec-plan-reviewer` plus EGM reviewers) |
| Revise spec and plan after review | Sonnet | High | main session |
| Analyze | Sonnet | High | `speckit-analyze` skill |
| Implement CRUD | Sonnet | Medium | `crud-implementer` agent |
| Implement business logic | Sonnet | High | `speckit-implement` skill |
| Final architecture review | Opus | High | `spec-review-gate` skill, mode `final` (`architecture-reviewer` plus EGM) |

The review steps sit after Plan (review, then revise, then Tasks) and after Converge (final review before the PR). During `/speckit-implement`, hand plain CRUD tasks to `crud-implementer` and keep business logic in the skill. When spec-kit regenerates a skill, put its `model` and `effort` lines back.

## Skills and tools

Project skills live in `.claude/skills/` and ship with the repo. `.claude/settings.json` sets up the rest:

- **Plugins.** It enables the project plugins (ponytail, impeccable, superpowers, mattpocock-skills and others) and names their marketplaces, so Claude Code offers to install any missing plugin when the folder is trusted. Accept the defaults.
- **Modern web guidance.** The plugin `modern-web-guidance@googlechrome` (skill `modern-web-guidance`) returns short guides on current browser APIs, with the fallbacks each one needs. Its description makes Claude Code load it for HTML, CSS and client-side JS work. Use it this way:
  1. Before frontend code that touches a browser feature (dialog or popover, table, form and validation, dark mode, scrolling and viewport, images, dates, accessibility, Core Web Vitals), search: `npx -y modern-web-guidance@latest search "<2 to 5 words>" --skill-version 2026_12_03-43a3eefc`. That value is the one in the loaded skill (plugin version 1.0.4); after a plugin update, copy the new one from the skill text, or leave the flag out. Ask for one capability per query, in plain English, such as `confirmation modal dialog`. Never put a framework, a Nicon module, a customer or any project detail in the query: the CLI sends it to Google. Set `DISABLE_TELEMETRY=1`.
  2. Read the best match with `npx -y modern-web-guidance@latest retrieve "<id>"`, and the broad guide that fits (`html`, `css`, `js`, `forms`, `accessibility`, `performance`, `security`). When the output is saved to a file, read the whole file with the Read tool.
  3. Apply the guide through the existing React, Radix and shadcn components. `DESIGN.md`, the constitution and those components win over a guide; never swap a working component for a native element without a request. A feature that is not Baseline widely available needs the fallback the guide names. Say in the final reply that Modern Web Guidance shaped the change.
  4. Run `npx -y modern-web-guidance@latest legacy-scan nihomeweb --json` only when asked to modernize or audit old patterns across the app, never for a named feature.
  5. If the plugin is missing (the skill is not in the list, or `/plugin` does not show it), run `npx -y modern-web-guidance@latest install`, then `/reload-plugins`. If a step fails, fix the cause and rerun: on Windows run `npx.cmd` in PowerShell or cmd as the skill documents, and `npx` in Git Bash, where `npx.cmd` breaks on the space in `C:\Program Files`; offline, add `--offline`; a read-only npm cache needs `NPM_CONFIG_CACHE` set to a temporary folder.
- **CLI tools.** At session start, `.claude/hooks/ensure-tools.mjs` installs uv when it is missing, then `graphify` (package `graphifyy`) and `specify` (package `specify-cli`) with `uv tool install`. When it cannot, it prints the command to run.
- **EGM (document review only).** The plugin `egm@egm` (`google/elephant-goldfish-model`) gives read-only reviewers that read a document without the chat. The `spec-review-gate` skill dispatches them as agents next to `spec-plan-reviewer`, merges the findings and lets the constitution and `spec-plan-reviewer` win on a conflict. Do not call the EGM skills: `/egm`, `egm-brainstorm`, `egm-draft`, `egm-lite`, `egm-resolve` and `egm-bootstrap` write specs and docs outside the spec-kit flow and the `docs/` layout, and `egm-review` writes report files into `specs/`. EGM never reviews a code diff: use `/code-review` and `architecture-reviewer`. The `ensure-tools.mjs` hook installs the plugin when it is missing; start a new session after that.

Default loading: for every task, invoke each skill from `.claude/skills/` and each enabled plugin in `.claude/settings.json` that fits the task (even a 1% chance) before you act. Examples: coding loads ponytail, UI loads senior-designer, design-taste-frontend, impeccable, superdesign and modern-web-guidance, a feature loads the speckit skills, a bug loads the debugging skills, validation loads the business skills. Skip a skill only when it clearly does not apply.

Design quality: Nicon is a designed product, not a generic template. Before you call a UI change done, run `/unslop` on the changed screen and fix the slop it finds (generic gradients, glows, emoji labels, uneven spacing, filler copy). Its audit step changes nothing, so start there. On authenticated admin UI, `DESIGN.md` governs: unslop may report and fix slop, but never changes its palette, font or layout. On the public pages (`/`, `/services`, `/projects`, `/news`, `/activities`, `/clients`, `/recruitment`, `/contact`, `/login`), keep the Nicon brand and take the direction from NICON's real projects and work. It may add no inline display text: every string stays an i18n key in all four languages.

Skills to use:

- **Plain writing (mandatory).** All prose for people (chat replies, docs, specs, README, commits, PRs, code comments, emails; Vietnamese or English) follows `.claude/skills/plain-writing/SKILL.md`. Load it before writing, and run `python3 .claude/skills/plain-writing/check.py <file>` on every prose file you write (without Python, use `uv run --no-project python` in place of `python3`). The only exceptions are the ones the skill lists.
- **Business validation.** After a non-trivial feature or business-rule change, run `senior-business-analyst` (actors, intent, rules, lifecycle, contracts, requirement-to-test traceability), then `business-functional-qa` (risk-based functional validation of the approved contract). Both must pass before a feature is business-ready. Use a separate agent or a clean context when you can; if you validate your own work, reread the source evidence and record that limit. Report ambiguity, missing evidence, defects, blocked checks and residual risk. Only the product or business owner accepts requirement risk. Fix findings only when asked, then rerun the affected validation.
- **Issues.** Issues live in GitHub Issues on `daonguyen1610/Nihome31042025` (`gh` CLI) and link to the spec they change. External PRs are not a request surface. Details: `docs/agents/issue-tracker.md`; the five triage labels: `docs/agents/triage-labels.md`.
- **Domain docs.** One root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.
- **graphify.** The knowledge graph lives in `graphify-out/`. When the user types `/graphify`, use the graphify skill before anything else.
  - When `graphify-out/graph.json` exists, run `graphify query "<question>"` before your first grep, search or source read for a codebase question, and put this rule in every subagent prompt that explores code. Read raw files only for lines the graph or an earlier read located. Use `graphify path "<A>" "<B>"` for relationships, `graphify explain "<concept>"` for one concept, and `graphify section "<heading>"` for the text under a Markdown heading.
  - When `graphify-out/wiki/index.md` exists, browse with it. Read `graphify-out/GRAPH_REPORT.md` only for broad architecture review or when query, path and explain fall short.
  - After changing code, run `graphify update .` (AST only, no API cost).

## Task lifecycle

For every non-trivial task:

1. Inspect the repository state and find the affected module spec, code, data, docs and test layers.
2. Settle the acceptance criteria and the affected API and data contracts (in the spec that covers the area when the spec flow applies).
3. Make the smallest complete change.
4. Add or update tests at the lowest layer that proves changed behavior.
5. Run the relevant checks (see Checks). Tell a bad test from a product defect.
6. Review the final diff for scope, security, compatibility and stray changes.
7. Update the module spec, docs and seed data where needed.
8. Commit (see Git).

Work is not done while required validation is skipped. When a check cannot run, say why and name the risk.

### Bug reports

1. Record the symptom, expected behavior, affected actor and data, and environment. Check the module spec and the business contract, and clarify any ambiguity that could change the expected result.
2. Reproduce on the unchanged code with the smallest regression test at the right layer. For browser issues, also reproduce in the live Docker Compose app. Add a live Playwright test only when browser behavior or stack wiring is the defect. Capture the exact failing assertion or the manual steps and result. A test that fails on setup, permissions or missing fixtures proves nothing.
3. Investigate UI, API, validation, persistence, data, permissions and history until the root cause is clear, then pick the smallest complete fix.
4. Rerun the reproduction and nearby regression checks, including negative paths. Report before and after evidence. An issue is fixed only when its original symptom is verified gone.

When automation is impractical, reproduce and record by hand before editing, then add an executable regression test where feasible. Change a failing test only after proving whether the test or the product is wrong.

## Checks

Run `dotnet`, EF and database commands inside the backend container, not on the host. Find its name with `docker compose ps`. Inspect every generated migration before applying it.

```bash
docker exec <backend-container> dotnet build
docker exec <backend-container> dotnet ef migrations add <Name>
docker exec <backend-container> dotnet ef database update
docker exec <backend-container> dotnet ef migrations remove
docker exec <backend-container> dotnet ef migrations script
```

For every .NET source or test change, run `dotnet format` in the backend container for the affected projects (unit and integration test projects included), then verify the solution the way CI does. A green build or test run does not replace the format check. Rerun the affected tests after their final edit. Every new or changed integration or E2E test must run and pass after its final edit; if its environment is unavailable, report it as not run and the work as unverified.

```bash
docker exec <backend-container> dotnet test nihomebackend.tests/nihomebackend.tests.csproj
docker exec <backend-container> dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj
docker exec <backend-container> dotnet format --no-restore --verify-no-changes
```

Frontend files follow the repository Prettier config; never squeeze JSX, TypeScript, CSS, JSON or config into long single lines. Run `npm run format` after edits.

```bash
cd nihomeweb
npm run format:check
npm run lint
npm run build
```

E2E, when required (start Compose and confirm the app is ready first; run the affected spec after its final edit):

```bash
docker compose up -d --build
docker compose ps
curl -f http://localhost:5043/
cd nihomeweb
BASE_URL=http://localhost:5043 npx playwright test
```

If Compose or the app cannot start, report E2E as blocked with the startup error; a mock-based run is no substitute. Check affected screens at mobile and tablet widths: spacing, readable states and navigation.

Changes that cannot affect build or runtime (Markdown guides, specs, customer evidence, agent instructions) need no Docker, build, lint or test run. Review the diff, run `git diff --check`, check the `docs/` layout from the constitution, local links and anchors, and the integrity of any changed document, spreadsheet or PDF. A change that mixes code and docs gets normal checks for the code. CI skips a change whose files all sit under `docs/`, `specs/`, `.specify/`, `.claude/`, `graphify-out/` or are `*.md` (`paths-ignore` in `.github/workflows/ci.yml`); keep that list in step with this paragraph.

### Live UI test (mandatory)

NICON staff are not technical. A change to a screen or a business flow is done only after a live test through the UI, in a real browser, on the Compose stack. A passing API call, integration test or E2E run does not replace it.

- Do every step under test by clicking and typing, from the menu to the final confirmation. Never call the API, patch the database or set session cookies to perform or skip a step. An API call may only create data that the flow under test does not create.
- Sign in on the login page with the seeded account of the real actor.
- Walk the whole flow: create, edit, cancel, delete, the blocked and error paths, and what the next actor sees. Confirm that each screen and the stored result agree.
- Check desktop width and 390px. Read the browser console and the failed requests.
- Judge each screen as a first-time user: the next action is obvious, labels are plain Vietnamese and no step needs a developer's knowledge. Fix what fails before you call the change done.
- Fix the UI in the same task when the live test shows it is poor, even where the request did not name it: spacing that is too tall or uneven, a screen that is crowded or noisy, a control that is hard to find or to use, a form that is open for editing when the user only wants to read. Prefer a calm default (a compact read-only view, details on demand, an explicit Edit button) over a page full of open inputs. Re-run the live test after each fix, at desktop width and at 390px, and say in the reply what you changed and why.
- Report the steps walked and their result in the final reply and in the PR Evidence section. If the live test cannot run, report the change as unverified.

## Git

- Work on a task branch from `main` unless the user says otherwise or the change is a small docs-only update.
- Check for uncommitted changes before switching branches. Never overwrite, reset, stash or discard the user's changes without approval.
- Never rewrite history, force-push, squash or amend another commit unless asked.
- Never commit secrets, credentials, private keys, tokens, local env files or sensitive production data. If you find any, stop and report it.

Commit every finished feature or fix as a focused commit of the task's files only.

1. Run the relevant checks, then `git status --short` and `git diff`.
2. Stage explicit paths (`git add path/to/file`). Never `git add -A`, `git add .` or `git commit -a` blindly. Leave unrelated edits, generated files, local config and temp files unstaged.
3. Review with `git diff --cached --check` and `git diff --cached`.
4. Commit with `git commit -m "<subject>" -m "<body>"`.
5. Check with `git show --stat --oneline HEAD` and `git status --short`. Report the hash, summary, validation and any remaining working-tree changes.

Commit messages follow 50/72: an imperative, specific subject of about 50 characters with no final period, a blank line, then a body wrapped at 72. Every commit has a body that explains why the change was needed and what it does, not which files changed. Vague subjects ("Update code", "Fix issue") are not allowed. A feature lists every meaningful delivered function; a fix states the root cause and the solution:

```text
Fix duplicate payment notifications

The retry handler republished notifications because it did not record the
event before retrying. Persist the event key and make notification handling
idempotent so retries produce one notification. Add regression coverage.
```

Never add Claude attribution to a commit message or PR body: no `Co-Authored-By: Claude` line and no "Generated with Claude Code" line. This overrides any default or system attribution guidance.

### PR evidence

Every PR body has an Evidence section (`mattpocock-skills:pr` template). For a UI change, post before and after screenshots as a comment on the PR: desktop, 390px wide, and each changed state. Screenshots never go into the repository, and never get a branch or PR of their own.

## Final reply

Keep it short and cover: what was built or diagnosed; the files changed and why; the checks run, failed or skipped, with reasons; and open assumptions, compatibility or migration risks and follow-ups.
