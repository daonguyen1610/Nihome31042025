# CLAUDE.md

Nihome is NICON's management system: a React frontend (`nihomeweb`) and an ASP.NET Core 8 backend (`nihomebackend`), built and tested with Docker Compose.

## Precedence

1. System and platform instructions.
2. The user's instructions for the current task.
3. This file and the repository docs. `DESIGN.md` governs all authenticated admin UI.
4. Existing code conventions and local defaults.

When two repository rules conflict, the more specific and more recent one wins. Note the conflict, and ask the user when the choice could change business behavior or data.

## How to work

- **Think first.** State your assumptions. When a request has several readings, show them instead of picking one silently. When something is unclear, name it and ask. When a simpler approach exists, say so.
- **Ponytail.** Use the ponytail skill (`.claude/skills/ponytail/SKILL.md`) at level full for all coding and review: the smallest change that fully solves the task. Load it before you write, fix, refactor or review code. Switch level with `/ponytail lite|full|ultra`. Add no feature, abstraction, option or error handling nobody asked for.
- **Surgical.** Every changed line traces to the request. Match the existing style. Leave unrelated code, comments and formatting alone; mention unrelated dead code instead of deleting it. Remove only the imports, variables and functions your own change left unused.
- **Reuse.** Search before you write, especially `src/lib/`, `Services/` and the shared frontend utilities. Write no duplicate function. Define a named constant next to its owner and share it when several callers need it. Business values that ADMIN can configure are settings, never constants. For an API code used in both languages, use the shared contract or generated types; otherwise define it once per language and test the wire contract. Do not add an abstraction only to hide an independent test expectation. Follow SOLID.
- **Invent nothing.** Add no dependency without a reason, and no requirement, API, translation or business rule that the sources do not give.
- **Checkable goals.** Turn each task into a goal you can verify: a bug becomes a failing test that then passes, a refactor keeps the tests green. For multi-step work, write a short plan with a check per step.
- **Cost.** Read only the relevant files. Prefer targeted tests to the full suite, which is slow. Repeat no check without a reason. Never trade correctness or security for tokens.
- **Effort.** Low for docs, formatting and routine fixes; medium for multi-file features and business logic; high for hard debugging, architecture, security and important reviews; extra high for critical changes. Raise it when new risk appears.
- **Review your own diff as a stranger's.** Read the whole relevant diff for logic errors, security holes, races, data integrity and regressions. Verify each finding in the code, separate confirmed bugs from possible risks, and report by severity. Never claim a test passed unless it ran. Approve nothing with an open critical issue.
- Record trade-offs, assumptions, blocked checks and residual risks.

## Skills and tools

Project skills live in `.claude/skills/` and ship with the repo. `.claude/settings.json` sets up the rest:

- **Plugins.** It enables the project plugins (ponytail, impeccable, superpowers, mattpocock-skills and others) and names their marketplaces, so Claude Code offers to install any missing plugin when the folder is trusted. Accept the defaults.
- **graphify CLI.** At session start, `.claude/hooks/ensure-graphify.mjs` installs the `graphifyy` package with uv, pipx or pip when `graphify` is missing. Without Python it prints the install command instead.

- **Plain writing (mandatory).** All prose for people (chat replies, docs, README, commits, PRs, code comments, emails; Vietnamese or English) follows `.claude/skills/plain-writing/SKILL.md`. Load it before writing, and run `python3 .claude/skills/plain-writing/check.py <file>` on every prose file you write. The only exceptions are the ones the skill lists.
- **Business validation.** After a non-trivial feature or business-rule change, run `senior-business-analyst` (actors, intent, rules, lifecycle, contracts, requirement-to-test traceability), then `business-functional-qa` (risk-based functional validation of the approved contract). Both must pass before a feature is business-ready. Use a separate agent or a clean context when you can; if you validate your own work, reread the source evidence and record that limit. Report ambiguity, missing evidence, defects, blocked checks and residual risk. Only the product or business owner accepts requirement risk. Fix findings only when asked, then rerun the affected validation.
- **Issues.** Issues and specs live in GitHub Issues on `daonguyen1610/Nihome31042025` (`gh` CLI). External PRs are not a request surface. Details: `docs/agents/issue-tracker.md`; the five triage labels: `docs/agents/triage-labels.md`.
- **Domain docs.** One root `GLOSSARY.md` plus `docs/adr/`. See `docs/agents/domain.md`.
- **graphify.** The knowledge graph lives in `graphify-out/`. When the user types `/graphify`, use the graphify skill before anything else.
  - When `graphify-out/graph.json` exists, run `graphify query "<question>"` before your first grep, search or source read for a codebase question, and put this rule in every subagent prompt that explores code. Read raw files only for lines the graph or an earlier read located. Use `graphify path "<A>" "<B>"` for relationships, `graphify explain "<concept>"` for one concept, and `graphify section "<heading>"` for the text under a Markdown heading.
  - When `graphify-out/wiki/index.md` exists, browse with it. Read `graphify-out/GRAPH_REPORT.md` only for broad architecture review or when query, path and explain fall short.
  - After changing code, run `graphify update .` (AST only, no API cost).
  - Dirty `graphify-out/` files after hooks or updates are expected and are no reason to skip graphify. Skip it only when the task is about a wrong graph or the user says so. A rebuilt `graph.json` is rewritten whole, so a large diff to it is expected; do not flag it as churn.

## Task lifecycle

For every non-trivial task:

1. Inspect the repository state and find the affected code, data, docs and test layers.
2. Settle the acceptance criteria and the affected API and data contracts.
3. Make the smallest complete change.
4. Add or update tests at the lowest layer that proves changed behavior.
5. Run the relevant checks (see Checks). Tell a bad test from a product defect.
6. Review the final diff for scope, security, compatibility and stray changes.
7. Update docs and seed data where needed. Seed data reflects the real NICON business flow with meaningful NICON names, and shows normal, empty, error and edge states.
8. Commit (see Git).

Work is not done while required validation is skipped. When a check cannot run, say why and name the risk.

### Bug reports

1. Record the symptom, expected behavior, affected actor and data, and environment. Check the current business contract and clarify any ambiguity that could change the expected result.
2. Reproduce on the unchanged code with the smallest regression test at the right layer. For browser issues, also reproduce in the live Docker Compose app. Add a live Playwright test only when browser behavior or stack wiring is the defect. Capture the exact failing assertion or the manual steps and result. A test that fails on setup, permissions or missing fixtures proves nothing.
3. Investigate UI, API, validation, persistence, data, permissions and history until the root cause is clear, then pick the smallest complete fix.
4. Rerun the reproduction and nearby regression checks, including negative paths. Report before and after evidence. An issue is fixed only when its original symptom is verified gone.

When automation is impractical, reproduce and record by hand before editing, then add an executable regression test where feasible. Change a failing test only after proving whether the test or the product is wrong.

## Business sources

Business behavior must match `docs/Nicon_BreakTask_v1.xlsx`, `docs/user_guide.md` and the customer evidence in `docs/Nicon/`. The canonical docs are the working contract; `docs/Nicon/` is the source material behind them.

- Before coding, research the docs, current behavior, code paths, data contracts and tests. Think through actors, intent, states, rules, permissions, dependencies and edge cases. Ask when ambiguity could change behavior or data.
- After coding, check the result against the documented workflow and the customer's expectation.
- `docs/Nicon/MoMs/`: dated decisions, open questions and priorities. Read them before trusting older PRD wording.
- PRD and workflow DOCX files: the eight-module scope, cross-role interactions, the eleven-position KPI framework, the Google Drive tree and the mobile and desktop needs.
- Schedule PDFs: read them for design, permit or construction planning. Keep hierarchical WBS, durations, planned start and finish, predecessors, milestones, calendars and baselines; never flatten a schedule into a checklist.
- `docs/Nicon/BOQ/` workbooks: read representative ones before designing an import. They mix single and multi-sheet layouts, cover sheets, discipline sheets, bilingual labels, formulas, merged cells and project-specific names. They are discovery evidence, not one approved schema.
- Source conflicts: the current user request wins, then a later confirmed meeting decision, then the canonical requirements and workflow, then older PRD attachments. Record the conflict, and keep an open decision when the later evidence is unconfirmed.
- A meeting proposal, estimate, sample value, PDF date, colour, sheet name or customer project name becomes a product rule only when the canonical contract confirms it.
- A requirement in `docs/Nicon/` is not proof of delivery. In canonical docs use only these labels: `Implemented` (persistence, API authorization, UI and tests all match), `Partial` (name the delivered subset and the gap), `Target` (no delivery claim), `Open decision` (name the owner and the decision). Never infer host or deployment status from a local branch.

### Domain boundaries

- `OperationalProject` is the business root. Construction Task, Diary, Punch, Acceptance, As-Built, Handover and Permit still use `DesignProjectId`; HSE, Procurement, Finance and project documents use `OperationalProjectId`. This is a compatibility boundary: build no new cross-module aggregate on `DesignProjectId`. Any migration needs backfill, uniqueness and conflict rules, compatibility behavior, a rehearsal and a rollback.
- Keep the BOQ kinds apart: preliminary Quote BOQ, Tender Estimate, design quantity takeoff, approved Execution BOQ revision and Final BOQ. Only the applicable approved Execution BOQ constrains MR and warehouse. Never promote a workbook from its module, file name or sheet label.
- Drive folders follow the PRD v2 section 7 tree, one `ProjectDocumentCategory` per folder (`Survey` sits under `01_CoHoi_BaoGia`). The 2026-11-26 switch dropped old bindings without moving files because no production data existed. Once customers use Drive in production, keep the current bindings until an approved, reversible migration moves, rebinds and verifies the old files.

### Module 4: construction and acceptance

The Module 4 contract in `docs/application_developer.md` is mandatory for construction work.

- Two stages: Phòng CM prepares the project after the Upstream D&B or construction contract is signed; then BCH and Phòng CM work in parallel during construction.
- A signed Upstream contract only makes CM preparation eligible. Set `ReadyToStart` or `InConstruction` only after a server-side gate checks released IFC, valid required permits, a published schedule baseline, an approved BCH and resource plan, and a locked Budget Baseline. Also require site handover, method statement and HSE plan when the approved project or ISO template marks them required. Keep an evidence snapshot and the actor for the gate.
- BCH creates field evidence and runs its site; Phòng CM supervises many projects and does the independent level-2 review. Keep them as separate roles, menu permissions and status transitions.
- The preparation baseline is explicit: WBS and Gantt, critical path, Baseline S-Curve, BCH organization, resource plan and locked Budget Baseline. A published baseline is never overwritten: version the change and keep the audit history. Budget or scope changes need the applicable VO approval.
- A resource request is typed as material, equipment or labour. Material requests reuse the MR and BOQ workflow. Over-limit or unplanned requests need CM level-2 approval before Procurement.
- QA/QC, HSE, Punchlist, daily diary, Upstream QS and Downstream QS are distinct records, each with project and WBS links, lifecycle, responsible actor, evidence, timestamps and concurrency control.
- Upstream QS links to the owner (CĐT) contract and a receivable milestone; Downstream QS links to the subcontractor contract and a payable dossier. Never merge the directions or infer direction from the sign of an amount.
- Schedule variance is measured against the published Baseline S-Curve. A delay strictly above 5% raises a red alert to the Site Manager and requires an explanation and recovery plan. Persist the inputs and baseline version so the result can be recomputed.
- Separation of duties is enforced on the server: the author of an MR, QA/QC dossier, QS batch, HSE violation or VO cannot do its independent CM review.
- Only released IFC revisions show as construction instructions. Suppliers, Downstream contracts, payment milestones, VOs and KPI ownership stay in Modules 5, 6 and 8; Module 4 refers to them by stable ID and copies no master data.
- Quality records sync to `04_Thi_cong_Nghiem_thu` through the existing durable document workflow. The database metadata, state, permissions, versions and audit history are authoritative. A Drive failure is visible and retryable.
- BCH screens are mobile-first for weak connections, with safe retry and offline behavior. CM screens are desktop-first for comparison, exception review and portfolio monitoring. Test duplicate submits and reconnect conflicts.
- Get a product decision before building the open details: variance period and formula, baseline unlock authority, approval matrix, mandatory QA/QC checklist and payment dossier contents.

## UI for nontechnical staff

Every page must be usable by nontechnical staff without a developer's help.

- At a glance, the page shows its purpose, the current project or record, its status and the next action. Use business names and codes, never internal IDs.
- Use plain, familiar words. Explain a business abbreviation on first use. Keep API names, database terms and JSON out of normal workflows.
- One clear primary action per task, labelled with a verb and an object ("Save plan", "Send for approval"). Secondary actions are quieter; destructive ones look different.
- Order information the way people do the work. Group related fields, put instructions beside their control, reveal advanced details on demand. No duplicate headings, repeated instructions or walls of text.
- Name navigation clearly and keep sidebar labels, page titles, breadcrumbs, tabs and action labels consistent. Keep the project and record context when moving between related pages.
- Explain prerequisites before the action. When an action is blocked, say why and give the next step the person's role can take. A disabled button or an empty selector never stands alone.
- Use persistent field labels, readable numbers and dates, and helpful examples. Mark required fields. Prefer searchable choices with real names over typed identifiers.
- Tell apart loading, first use, no results, missing prerequisite, no permission and failure. Empty states say how to proceed; errors say what to fix or how to recover.
- Confirm what was saved, sent, approved or rejected. Keep entered work after a failure and make retry clear. Follow the confirmation and deletion policies for consequential actions.
- Readable text, reachable controls, layouts that work on desktop, tablet and mobile. Keyboard navigation, visible focus, accessible labels, enough contrast. Status is never shown by colour or icon alone.
- All user-facing text goes through the translation system. Check that translations and long project names stay readable without hiding what people need.
- Before calling a UI change done, open the rendered page and walk the user's task: can a nontechnical person tell where they are, what to do next, why something is blocked and whether it worked?

## Frontend and backend contract

- Keep frontend, backend, DTOs, validation and API contracts aligned; change both sides together. Handle loading, error, empty, success and responsive states.
- **ADMIN settings.** Never hardcode a value ADMIN can configure. Runtime behavior reads the persisted setting or managed master data through the backend: limits, thresholds, options, recipients, templates. No second fixed value in React, services, controllers, `appsettings` or environment variables may override it, and an ADMIN change takes effect without a code change or redeploy. Seeds and migrations only set initial values. Keep technical safety ceilings separate from business settings, document them, show the effective limit in the ADMIN UI, and never clamp a configured value silently. Validate ADMIN changes on the server, enforce the manage permission, and test that a saved change affects the real operation.
- Business lists such as categories come from the API or ADMIN master data, never a copy in React.
- Never hardcode `localhost` or a deployment host. Store media as host-relative paths (`/images/example.png`) resolved by the shared helper.
- Every number shown or entered in a form displays with separators (100000 shows as 100.000), everywhere.
- **Translations.** Use i18n keys, never inline display text; keys are managed in `/admin/translations` and seeded in every supported language. User-managed content (role-group names, for example) is translated in the Dịch nội dung section of `/admin/translations`. Create and edit dialogs collect only the source language and leave other translations intact when the source changes. Whenever a change adds or alters translatable content, register it in Dịch nội dung in the same change: existing records, permissions, validation, progress, reset and deletion, and runtime reads. Keep source and translated values intact across edits and migrations, and tell an untranslated placeholder from a finished translation. Test management and display in every supported language; a key or a placeholder alone does not prove a translation is done.
- **Emails.** Every application email has an editable subject and body in `/admin/email-templates`, a preview of the real rendered message before sending, and a documented variable list. Render variables on the server with HTML encoding, validate edited templates on the server, enforce template and send permissions, and test the rendered email. Existing templates keep working when a new type is added.
- Entities with `NameVi`, `Name`, `NameZh` and `NameJa` fill every required language on every write path: create, seed, migration and legacy auto-create. Never rely on a read-time fallback.

## Errors and logs

- For every backend result a person sees, the UI says what happened, which record or step it affects, why an action is blocked when the reason is known, and what to do next. Success, pending, empty, validation, permission, conflict and failure states are truthful and distinct.
- The API returns a stable error code with field or workflow context. The client shows a clear, localized message and a next step from the real response; it never replaces a specific server error with a vague toast or invents a cause. Give input examples, and say when to retry, refresh, fix data, request access or contact support. Suggest only actions the role can take, and reveal no restricted details in permission errors.
- User-facing text carries no stack traces, SQL, internal paths, secrets, raw exception names or sensitive personal data. For an unexpected error with no safe explanation, say the operation did not complete, keep the user's work, and give a support or request ID.
- Logs are structured: operation, outcome, safe record ID, reason or error code, correlation ID, and the next operator step for failures that need action, at the right severity. Never log credentials, tokens, full request bodies or sensitive customer data, and never log success before the durable write completes.
- Cover error codes and message context in integration tests, and the rendered guidance in a browser test when the user's next action depends on it.

## Validation

Every writable field has explicit rules for presence, format, length, range, normalization and cross-field relations. Before finishing a form or write endpoint, name each field's invalid-value rule and the server code that enforces it.

- Validate in the frontend for feedback and on the server for protection; frontend-only validation is not enough.
- Check format as well as presence. `[EmailAddress]` and `[Phone]` do not enforce the project format.
- Reuse `nihomebackend/Services/ContactValidation.cs` and `nihomeweb/src/lib/validation.ts`; add no parallel regex.
- Messages name the field, explain the rule and give an accepted example where it helps. Frontend messages are i18n keys.
- Keep fixtures and seed data valid. Never weaken validation to let a bad fixture pass.

## Hard delete

A hard delete is a business operation, not a `DbSet.Remove` call. Every user-facing root delete follows "Permanent Aggregate Deletion" in `docs/application_developer.md`.

- An authorized `GET .../{id}/deletion-impact` endpoint classifies every dependent group, files and external bindings included, as `Delete`, `Unlink` or `Block`.
- The `DELETE` body carries the typed resource code and a deterministic plan token. The plan is recomputed inside the delete transaction; a changed plan returns `409 Conflict`.
- The server enforces authorization, confirmation, concurrency and blockers.
- One transaction deletes owned records, unlinks independent ones and keeps unrelated roots.
- Files are never orphaned or destroyed silently. Clean them up through the document services, block while cleanup is pending, and disclose external folders that are unlinked but kept. Delete images and files that no background job still uses.
- The frontend uses the shared deletion-impact dialog, never `window.confirm` or a client-side delete loop.
- Seed dependency labels and messages in Vietnamese, English, Chinese and Japanese.
- Integration tests cover authorization, counts and actions, confirmation, blockers, stale plans, concurrency, cleanup and unlinking, and unchanged state after a rejection.
- Seeded and demo roots follow the same rules as user data.

## Backend and data

- Thin controllers; business logic in services, wired by dependency injection. DTOs at API boundaries, never persistence entities.
- `async`/`await` for I/O, with cancellation tokens where supported. Avoid N+1 queries; use `AsNoTracking()` for read-only queries.
- Every schema change has an EF Core migration. Review each generated migration for correctness, data safety, rollback and environment compatibility before applying it.
- Run `dotnet`, EF and database commands inside the backend container, not on the host. Find its name with `docker compose ps`.

```bash
docker exec <backend-container> dotnet build
docker exec <backend-container> dotnet ef migrations add <Name>
docker exec <backend-container> dotnet ef database update
docker exec <backend-container> dotnet ef migrations remove
docker exec <backend-container> dotnet ef migrations script
```

## Tests

Use the lowest layer that proves the behavior, and do not repeat one assertion at every layer. Rule of thumb: pure logic is a unit test, an HTTP, auth or persistence contract is an integration test, browser or deployed-stack behavior is E2E. Tests must catch defects, not mirror the implementation. Find the root cause before changing a failing test or the product.

- **Unit** (`nihomebackend.tests`): isolated services, validation, branching, JSON handling, cache invalidation, file-resolution helpers. InMemory EF and Moq; no HTTP or Docker.
- **Integration** (`nihomebackend.integration.tests`): the real ASP.NET pipeline through `WebApplicationFactory`: middleware, auth, model binding, EF persistence, API contracts, CRUD, validation and authorization.
- **E2E** (`nihomeweb/e2e/smoke`): live browser tests against the running Docker Compose stack, with its served frontend, API, SQL Server, configuration and seeded accounts. They cover rendering, SPA mounting, JavaScript errors, routes and stack wiring such as CORS and health checks. API-only behavior belongs in integration tests.
- Add or change E2E only when the acceptance contract depends on the browser: navigation, focus and keyboard, keeping form input, browser-only APIs, or frontend-backend wiring. Presentation-only changes (CSS, spacing, colour, typography, hierarchy, wrapping, responsive layout) with unchanged behavior get a live browser review at the affected widths instead. No copied visual assertions across suites and no screenshot tests by default.
- Before E2E, start Docker Compose, confirm the services and the app endpoint are ready, and set `BASE_URL` to the Compose-served app. A Vite dev server, mocked API or in-memory backend can back a separate UI test, but it never counts as a live E2E pass; report the two separately.
- Integration and E2E tests cover whole business pipelines, not single features, with happy and negative paths, realistic data and the customer's real scenarios.
- Every new or changed integration or E2E test must run and pass after its final edit before the task is done. If its environment is unavailable, report it as not run and the work as unverified; compiling, listing tests or an earlier run is no pass.

### Test actors

Each business step runs as its real actor: the role the NICON approval matrix (PRD v2 section 4) or the project RACI names for it, in the right department. The salesperson creates leads, quotes and sale contracts; the department's Trưởng bộ phận (`DEPT_HEAD` with that department) checks and approves its steps; PM, Chỉ huy trưởng, QS, Kế toán and Cung ứng act in their own flows. Use the seeded account: `TEST_USERS` in `nihomeweb/e2e/fixtures/auth.ts`, `TestDataSeeder.BusinessRolePhonesByCode` in integration tests, and the role code in unit tests.

- Super Admin and Admin are for supervision and configuration (users, roles, workflows, settings, master data) and for tests about those. A business step run as Super Admin passes view-all and owner checks and hides the very defects the test should find.
- Fixtures outside the flow under test may be created through the database or an admin call; the steps under test still run as the actor.
- Where an approval chain excludes the creator or owner, make the creator someone other than every approver, as in production.

## Checks

For every .NET source or test change, run `dotnet format` in the backend container for the affected projects (unit and integration test projects included), then verify the solution the way CI does. A green build or test run does not replace the format check. Rerun the affected tests after their final edit.

```bash
docker exec <backend-container> dotnet build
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

E2E, when required (run the affected spec after its final edit):

```bash
docker compose up -d --build
docker compose ps
curl -f http://localhost:5043/
cd nihomeweb
BASE_URL=http://localhost:5043 npx playwright test
```

If Compose or the app cannot start, report E2E as blocked with the startup error; a mock-based run is no substitute. Check affected screens at mobile and tablet widths: spacing, readable states and navigation.

Changes that cannot affect build or runtime (Markdown guides, customer evidence, agent instructions) need no Docker, build, lint or test run. Review the diff, run `git diff --check`, check the `docs/` layout below, local links and anchors, and the integrity of any changed document, spreadsheet or PDF. A change that mixes code and docs gets normal checks for the code.

## Docs

`docs/` holds only:

- `application_developer.md`: setup, architecture, API contracts, migrations, operations and testing.
- `Nicon_BreakTask_v1.xlsx`: the authoritative customer task breakdown.
- `user_guide.md`: delivered user workflows and operating instructions.
- `Nicon/`: customer evidence only. `MoMs/<YYYY-MM-DD>/` for dated minutes, BA synthesis, decisions, open questions and priorities; `BOQ/` for sample workbooks kept byte for byte; root-level PRD, workflow DOCX and schedule PDFs from NICON. No implementation notes, previews, extracted text, test artifacts, conversions or copies of the canonical guides.
- `agents/`: agent-skill settings only (issue tracker, triage labels, domain docs).
- `adr/`: architecture decision records only.

Add nothing else under `docs/` unless the user changes this list. No ticket notes, feature docs, review reports, scenario matrices or dated validation reports: reusable guidance goes into the right canonical guide, run-specific evidence into the task reply, PR or test artifacts.

- Update the canonical guide in place whenever behavior, configuration, API contracts, workflows or operations change.
- Replace obsolete sections and merge overlaps instead of appending history, keeping the current business and safety contracts.
- Change the three customer source documents only for confirmed requirement changes, never for housekeeping.
- Counts, estimates, statuses and supported languages cite their source version or come from current code. Drop any estimate that does not reconcile with `Nicon_BreakTask_v1.xlsx`.
- Keep manual API examples accurate for their environment.
- Before committing, check that `docs/` matches this list and that links and references resolve.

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

## Final reply

Keep it short and cover: what was built or diagnosed; the files changed and why; the checks run, failed or skipped, with reasons; and open assumptions, compatibility or migration risks and follow-ups.
