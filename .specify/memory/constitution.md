<!--
Sync Impact Report
- Version: 2.1.2 -> 3.0.0 (MAJOR: Principle I redefines the weight of sources; docs/Nicon/MoMs is suggestion input and every business rule is checked against outside systems, by the user's instruction of 2026-12-28)
- Earlier: 2.1.1 -> 2.1.2 (PATCH: the Module 4 open details are settled in 005-construction)
- Earlier: 2.1.0 -> 2.1.1 (PATCH: the list of outside sources moved into CLAUDE.md)
- Earlier: 2.0.0 -> 2.1.0 (MINOR: Principle I gains the delegated business decision rule, by the user's instruction of 2026-12-28; no business question waits for NICON)
- Earlier: 1.4.1 -> 2.0.0 (MAJOR: Principle X redefined; approval steps name roles and role groups, not permissions, 2026-12-18)
- Earlier: 1.2.0 -> 1.3.0 (MINOR: a feature spec directory is temporary and folds into its module spec when its PR merges; was 1.0.0 at first ratification)
- Source: the project rules that lived in CLAUDE.md (formerly AGENTS.md); moved here unchanged in meaning.
- Templates: plan-template.md "Constitution Check" reads the principles below; spec, tasks and checklist templates need no change.
- Follow-up: none.
-->

# Nihome (NICON Platform) Constitution

Nihome is NICON's management system: a React frontend (`nihomeweb`) and an ASP.NET Core 8 backend (`nihomebackend`) on SQL Server, built and tested with Docker Compose. Every spec, plan, task list and change follows these principles. The plan's Constitution Check lists each principle a change touches and how the change meets it.

## Core Principles

### I. The business contract comes first

Business behavior matches the user's decisions, the module specs, `docs/user_guide.md` and `docs/Nicon_BreakTask_v1.xlsx`. The canonical docs are the working contract; `docs/Nicon/` is input material. The module specs in `specs/001-*` to `specs/010-*` describe what is delivered today.

- Research the docs, the module spec, current behavior, code paths, data contracts and tests before specifying or coding. Think through actors, intent, states, rules, permissions, dependencies and edge cases.
- Invent no requirement, API, translation or business rule. When ambiguity could change behavior or data, mark it `[NEEDS CLARIFICATION]` and settle it by the delegated decision rule below.
- MoMs are suggestions. Everything in `docs/Nicon/MoMs/` (minutes, BA synthesis, PRD v2, process set, feedback notes) shows what NICON discussed and wants. It is not a confirmed rule, and no rule is built from it alone, even when it states the rule clearly.
- Source conflicts: the current user request wins, then a delegated decision recorded in the module spec, then the canonical requirements and workflow. MoMs and PRD attachments rank as input: a later one replaces an earlier suggestion, never a recorded decision.
- Delegated business decisions: NICON delegated its open business questions to the user, and the user delegated them to Opus 5.6 at high effort (2026-12-28). No business question waits for NICON or goes back to the user. Every business rule, including one a MoM already states, is checked against how established products handle the concrete situation, Procore first, then the specialist system (`CLAUDE.md`, Tra cứu nguồn bên ngoài). The decision keeps, adapts or rejects the NICON point and records in the module spec the final rule, the NICON input, the references read and the reason. A legal condition cites the official text: document number, article, effective date and scope. No product or outside reference supplies a legal or accounting figure.
- A meeting proposal, estimate, sample value, PDF date, colour, sheet name or customer project name becomes a rule only when a delegated decision confirms it. A number, limit or role assignment from NICON material is configured by ADMIN (Principle III); a naming or numbering format is not enforced unless the user asks for it.
- Delivery status uses only these labels: `Implemented` (persistence, API authorization, UI and tests all match), `Partial` (name the delivered subset and the gap), `Target` (no delivery claim), `Open decision` (name the owner and the decision). A requirement in `docs/Nicon/` is not proof of delivery, and a local branch says nothing about host or deployment status.
- After building, check the result against the rules recorded in the module spec and the user's expectation.

### II. The server is the authority

Every rule that protects data or a business process is enforced on the server: validation, permissions, record scope, workflow gates, concurrency and separation of duties. The UI explains these rules; hiding or disabling a control never replaces them. Each writable field has explicit rules for presence, format, length, range, normalization and cross-field relations, and each rule has a named place in server code.

### III. ADMIN configures business values

A value that ADMIN can configure is never hardcoded. Runtime behavior reads the persisted setting or managed master data through the backend: limits, thresholds, options, recipients, templates. No second fixed value in React, services, controllers, `appsettings` or environment variables overrides it, and an ADMIN change takes effect without a code change or redeploy. Seeds and migrations only set initial values.

### IV. Data integrity and history

Data is never lost, orphaned or silently rewritten. Schema changes go through reviewed EF Core migrations. Published baselines are versioned, not overwritten. Multi-record changes run in one transaction with concurrency control. Hard delete is a planned, confirmed business operation. Audit history and evidence snapshots are kept for gates and approvals.

### V. Usable by nontechnical staff

Every page is usable by NICON staff without a developer's help: it shows where they are, what to do next, why something is blocked and whether their action worked. Every backend result a person sees is truthful, specific and actionable.

### VI. Four languages

All user-facing text exists in Vietnamese, English, Chinese and Japanese, through the translation system. Business content that users manage is translatable without code changes.

### VII. Tested as the real actor, at the lowest layer that proves it

Tests catch defects; they do not mirror the implementation. Each behavior is proven at the lowest layer that can prove it, each business step runs as the actor that performs it in production, and a test counts only when it ran and passed after its final edit.

### VIII. The smallest complete change

Each change does what its spec asks with the least new code: reuse what exists, add no speculative option or abstraction, touch nothing unrelated. Completeness is not optional: callers, tests, fixtures, seeds, translations and docs that the change affects are part of it.

### IX. Clean code, SOLID and fitting patterns

New and changed code is clean code that follows SOLID: names that state intent, small functions with one job, no duplicated logic, no magic values, and dependencies on interfaces injected by DI. A new case extends existing code instead of growing an `if` or `switch` chain. A design pattern (strategy, factory, repository and the like) is used only when it removes duplication or branching that exists now; never for a case that may come later (Principle VIII wins). The spec states any rule that forces a pattern. The plan's Constitution Check lists the responsibilities, the interfaces and the patterns it chooses, each with the reason, and the plan names no pattern it cannot justify. Code you were not asked to change stays as it is; report the smell instead. `/speckit-analyze` flags a plan or task that breaks this principle as critical.

### X. Access goes through RBAC

Every view and action is granted by a permission in the role matrix, never by a role name or a department. Approval steps are the one exception (see the last two bullets).

- Server code, UI and settings check permission codes. No role code, role name, department code or department match decides who may see, do or receive something. Roles and departments only label people and group grants for ADMIN.
- A new action adds its permission to the catalog, seeds the default grants, and shows in the role matrix with a plain Vietnamese label.
- A role code may appear in seed data for initial grants, in the rules that protect the system accounts (SUPER_ADMIN and ADMIN cannot be removed or stripped of their rights), and in approval steps.
- An approval step in a workflow (Cấu hình, Luồng duyệt) names the roles and role groups that may approve it, chosen by ADMIN (several allowed, system roles not selectable). Submitting lists the active people in those roles or groups who also hold the permissions that open the record; the submitter picks one of them, and only that person or their active delegate decides. That person's approval completes the step. The submitter and the author of the record can never be picked, and nobody is picked for the submitter.
- When nobody can be picked, submitting is blocked, and the message names the step whose roles ADMIN must fix.

## Domain guardrails

### Business root and boundaries

- `OperationalProject` is the business root. Construction Task, Diary, Punch, Acceptance, As-Built, Handover and Permit still use `DesignProjectId`; HSE, Procurement, Finance and project documents use `OperationalProjectId`. This is a compatibility boundary: build no new cross-module aggregate on `DesignProjectId`. Any migration needs backfill, uniqueness and conflict rules, compatibility behavior, a rehearsal and a rollback.
- Keep the BOQ kinds apart: preliminary Quote BOQ, Tender Estimate, design quantity takeoff, approved Execution BOQ revision and Final BOQ. Only the applicable approved Execution BOQ constrains MR and warehouse. Never promote a workbook from its module, file name or sheet label.
- Drive folders follow the PRD v2 section 7 tree, one `ProjectDocumentCategory` per folder (`Survey` sits under `01_CoHoi_BaoGia`). The 2026-11-26 switch dropped old bindings without moving files because no production data existed. Once customers use Drive in production, keep the current bindings until an approved, reversible migration moves, rebinds and verifies the old files.

### Customer evidence in docs/Nicon

- `docs/Nicon/MoMs/`: suggestions, open questions and priorities (Principle I). Check each point against outside systems before it becomes a rule.
- PRD and workflow DOCX files: the eight-module scope, cross-role interactions, the eleven-position KPI framework, the Google Drive tree and the mobile and desktop needs.
- Schedule PDFs: read them for design, permit or construction planning. Keep hierarchical WBS, durations, planned start and finish, predecessors, milestones, calendars and baselines; never flatten a schedule into a checklist.
- `docs/Nicon/BOQ/` workbooks: read representative ones before designing an import. They mix single and multi-sheet layouts, cover sheets, discipline sheets, bilingual labels, formulas, merged cells and project-specific names. They are discovery evidence, not one approved schema.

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
- The author of an MR, QA/QC dossier, QS batch, HSE violation or VO cannot do its independent CM review; the server enforces this.
- Only released IFC revisions show as construction instructions. Suppliers, Downstream contracts, payment milestones, VOs and KPI ownership stay in Modules 5, 6 and 8; Module 4 refers to them by stable ID and copies no master data.
- Quality records sync to `04_Thi_cong_Nghiem_thu` through the existing durable document workflow. The database metadata, state, permissions, versions and audit history are authoritative. A Drive failure is visible and retryable.
- BCH screens are mobile-first for weak connections, with safe retry and offline behavior. CM screens are desktop-first for comparison, exception review and portfolio monitoring. Test duplicate submits and reconnect conflicts.
- Settle these open details by a delegated business decision (Principle I) before building them: payment dossier contents (issue #867). Variance period and formula, locked baselines, the QS, HSE and supplier approval matrix and mandatory QA/QC templates are settled in `005-construction`.

## Engineering standards

### UI for nontechnical staff

- At a glance, the page shows its purpose, the current project or record, its status and the next action. Use business names and codes, never internal IDs. `DESIGN.md` governs all authenticated admin UI.
- Use plain, familiar words. Explain a business abbreviation on first use. Keep API names, database terms and JSON out of normal workflows.
- One clear primary action per task, labelled with a verb and an object ("Save plan", "Send for approval"). Secondary actions are quieter; destructive ones look different.
- Order information the way people do the work. Group related fields, put instructions beside their control, reveal advanced details on demand. No duplicate headings, repeated instructions or walls of text.
- Name navigation clearly and keep sidebar labels, page titles, breadcrumbs, tabs and action labels consistent. Keep the project and record context when moving between related pages.
- Explain prerequisites before the action. When an action is blocked, say why and give the next step the person's role can take. A disabled button or an empty selector never stands alone.
- Use persistent field labels, readable numbers and dates, and helpful examples. Mark required fields. Prefer searchable choices with real names over typed identifiers. Every number shown or entered displays with a comma between thousands and a dot for decimals, in every language (100000 shows as 100,000; 1500.5 shows as 1,500.5).
- Tell apart loading, first use, no results, missing prerequisite, no permission and failure. Empty states say how to proceed; errors say what to fix or how to recover.
- Confirm what was saved, sent, approved or rejected. Keep entered work after a failure and make retry clear. Follow the confirmation and deletion policies for consequential actions.
- Readable text, reachable controls, layouts that work on desktop, tablet and mobile. Keyboard navigation, visible focus, accessible labels, enough contrast. Status is never shown by colour or icon alone.
- Check that translations and long project names stay readable without hiding what people need.
- Before a UI change is done, open the rendered page and walk the user's task.

### Frontend and backend contract

- Keep frontend, backend, DTOs, validation and API contracts aligned; change both sides together. Handle loading, error, empty, success and responsive states.
- ADMIN settings (Principle III): keep technical safety ceilings separate from business settings, document them, show the effective limit in the ADMIN UI, and never clamp a configured value silently. Validate ADMIN changes on the server, enforce the manage permission, and test that a saved change affects the real operation.
- Business lists such as categories come from the API or ADMIN master data, never a copy in React.
- Never hardcode `localhost` or a deployment host. Store media as host-relative paths (`/images/example.png`) resolved by the shared helper.
- Translations (Principle VI): use i18n keys, never inline display text; keys are managed in `/admin/translations` and seeded in every supported language. User-managed content (role-group names, for example) is translated in the Dịch nội dung section of `/admin/translations`. Create and edit dialogs collect only the source language and leave other translations intact when the source changes. A change that adds or alters translatable content registers it in Dịch nội dung in the same change: existing records, permissions, validation, progress, reset and deletion, and runtime reads. Keep source and translated values intact across edits and migrations, and tell an untranslated placeholder from a finished translation. Test management and display in every supported language; a key or a placeholder alone does not prove a translation is done.
- Entities with `NameVi`, `Name`, `NameZh` and `NameJa` fill every required language on every write path: create, seed, migration and legacy auto-create. Never rely on a read-time fallback.
- Emails: every application email has an editable subject and body in `/admin/email-templates`, a preview of the real rendered message before sending, and a documented variable list. Render variables on the server with HTML encoding, validate edited templates on the server, enforce template and send permissions, and test the rendered email. Existing templates keep working when a new type is added.

### Errors and logs

- For every backend result a person sees, the UI says what happened, which record or step it affects, why an action is blocked when the reason is known, and what to do next. Success, pending, empty, validation, permission, conflict and failure states are truthful and distinct.
- The API returns a stable error code with field or workflow context. The client shows a clear, localized message and a next step from the real response; it never replaces a specific server error with a vague toast or invents a cause. Give input examples, and say when to retry, refresh, fix data, request access or contact support. Suggest only actions the role can take, and reveal no restricted details in permission errors.
- User-facing text carries no stack traces, SQL, internal paths, secrets, raw exception names or sensitive personal data. For an unexpected error with no safe explanation, say the operation did not complete, keep the user's work, and give a support or request ID.
- Logs are structured: operation, outcome, safe record ID, reason or error code, correlation ID, and the next operator step for failures that need action, at the right severity. Never log credentials, tokens, full request bodies or sensitive customer data, and never log success before the durable write completes.
- Cover error codes and message context in integration tests, and the rendered guidance in a browser test when the user's next action depends on it.

### Validation

- Validate in the frontend for feedback and on the server for protection (Principle II).
- Check format as well as presence. `[EmailAddress]` and `[Phone]` do not enforce the project format.
- Reuse `nihomebackend/Services/ContactValidation.cs` and `nihomeweb/src/lib/validation.ts`; add no parallel regex.
- Messages name the field, explain the rule and give an accepted example where it helps. Frontend messages are i18n keys.
- Keep fixtures and seed data valid. Never weaken validation to let a bad fixture pass.

### Hard delete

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

### Backend and data

- Thin controllers; business logic in services, wired by dependency injection. DTOs at API boundaries, never persistence entities.
- `async`/`await` for I/O, with cancellation tokens where supported. Avoid N+1 queries; use `AsNoTracking()` for read-only queries.
- Every schema change has an EF Core migration, reviewed for correctness, data safety, rollback and environment compatibility before it is applied.
- Write no duplicate function. Define a named constant next to its owner and share it when several callers need it. For an API code used in both languages, use the shared contract or generated types; otherwise define it once per language and test the wire contract. Follow SOLID.
- Seed data reflects the real NICON business flow with meaningful NICON names, and shows normal, empty, error and edge states.

### Tests

- Pure logic is a unit test (`nihomebackend.tests`: InMemory EF and Moq, no HTTP or Docker). An HTTP, auth or persistence contract is an integration test (`nihomebackend.integration.tests`: the real pipeline through `WebApplicationFactory`). Browser or deployed-stack behavior is E2E (`nihomeweb/e2e/smoke`: the live Docker Compose stack with seeded accounts). Do not repeat one assertion at every layer.
- E2E covers rendering, SPA mounting, JavaScript errors, routes and stack wiring such as CORS and health checks. Add or change E2E only when the acceptance contract depends on the browser: navigation, focus and keyboard, keeping form input, browser-only APIs, or frontend-backend wiring. Presentation-only changes with unchanged behavior get a live browser review at the affected widths, not an E2E test. No copied visual assertions across suites and no screenshot tests by default.
- A live E2E pass runs against the Compose-served app (`BASE_URL`). A Vite dev server, mocked API or in-memory backend can back a separate UI test, but it never counts as a live E2E pass.
- Integration and E2E tests cover whole business pipelines, with happy and negative paths, realistic data and the customer's real scenarios.
- Each business step runs as its real actor: a user who holds that step's permission or role through the seeded grants, which follow the NICON approval matrix (PRD v2 section 4) and the project RACI (Principle X). The salesperson creates leads, quotes and sale contracts; Trưởng bộ phận, PM, Chỉ huy trưởng, QS, Kế toán and Cung ứng act in their own flows. Use the seeded account: `TEST_USERS` in `nihomeweb/e2e/fixtures/auth.ts`, `TestDataSeeder.BusinessRolePhonesByCode` in integration tests, and the role code in unit tests.
- Super Admin and Admin are for supervision and configuration (users, roles, workflows, settings, master data) and for tests about those. A business step run as Super Admin passes view-all and owner checks and hides the very defects the test should find.
- Fixtures outside the flow under test may be created through the database or an admin call; the steps under test still run as the actor. Where an approval chain excludes the creator or owner, make the creator someone other than every approver.
- Find the root cause before changing a failing test or the product.

### Documentation

`docs/` holds only:

- `application_developer.md`: setup, architecture, API contracts, migrations, operations and testing.
- `Nicon_BreakTask_v1.xlsx`: the authoritative customer task breakdown.
- `user_guide.md`: delivered user workflows and operating instructions.
- `Nicon/`: customer evidence only. `MoMs/<YYYY-MM-DD>/` for dated minutes, BA synthesis, suggestions, open questions and priorities; `BOQ/` for sample workbooks kept byte for byte; root-level PRD, workflow DOCX and schedule PDFs from NICON. No implementation notes, previews, extracted text, test artifacts, conversions or copies of the canonical guides.
- `agents/`: agent-skill settings only (issue tracker, triage labels, domain docs).
- `adr/`: architecture decision records only.

Add nothing else under `docs/` unless the user changes this list. Specs live in `specs/` at the repository root (see Spec-driven workflow). No ticket notes, review reports, scenario matrices or dated validation reports: reusable guidance goes into the right canonical guide, run-specific evidence into the PR or test artifacts.

- Update the canonical guide in place whenever behavior, configuration, API contracts, workflows or operations change. Replace obsolete sections and merge overlaps instead of appending history.
- Change the three customer source documents only for confirmed requirement changes.
- Counts, estimates, statuses and supported languages cite their source version or come from current code. Drop any estimate that does not reconcile with `Nicon_BreakTask_v1.xlsx`.
- Keep manual API examples accurate for their environment.

## Spec-driven workflow

- **Reuse the existing spec.** When a module spec (`specs/001-*` to `specs/010-*`) or another existing spec already covers the area, a feature or business-rule change updates that spec in place. Mark each new or changed rule `Target`, and flip it to `Implemented` in the same PR when the change delivers it. Open a new `specs/<NNN>-*` directory only when no existing spec covers the area.
- **Module specs** are living specs: one per module, describing delivered behavior with the status labels of Principle I. They are the first place to read before changing a module.
- **Feature directories are temporary.** A new feature directory (any `specs/<NNN>-*` that is not a module spec) exists only while its feature is in progress. In the PR that delivers it, move its user stories, requirements and success criteria into the module spec that covers the area, mark them `Implemented`, move API contracts into `docs/application_developer.md`, delete the directory, and fix every link to it.
- **Spec-kit steps.** A change follows `/speckit-specify`, `/speckit-clarify`, `/speckit-plan`, `/speckit-tasks`, `/speckit-analyze`, `/speckit-implement`, `/speckit-converge`. Specify and clarify write into the existing spec. A new feature spec names its module spec and its GitHub issue.
- **Working artifacts stay out of the repo.** For a change to an existing spec, `plan.md`, `research.md`, `data-model.md`, `contracts/`, `quickstart.md`, `tasks.md` and checklists live in the job's temporary directory, not in `specs/`. The PR body summarizes them: the Constitution Check, the key decisions, the contract changes and the task outcome. Only a new feature directory keeps them in the repo, until it is folded into its module spec.
- **On merge**, the PR leaves the module spec true to the delivered behavior: statuses, flowcharts and requirements.
- Any feature or business-rule change uses the full flow. Bug fixes, docs-only changes and changes with no behavior change skip it, but still follow this constitution.
- GitHub Issues stay the tracker: an issue links to the spec section it changes (a new feature directory when one exists), and that spec links back.

## Governance

This constitution overrides other project guidance where they conflict; `CLAUDE.md` holds the day-to-day working method and imports this file. Amend it with `/speckit-constitution` in a reviewed PR that states the reason. Versioning: MAJOR when a principle is removed or redefined, MINOR when one is added or materially expanded, PATCH for wording. `/speckit-plan` checks each plan against these principles, `/speckit-analyze` flags violations as critical, and reviewers check PRs against them. A justified exception is recorded in the plan's Complexity Tracking table, or in the PR body when the plan stays out of the repo.

**Version**: 3.0.0 | **Ratified**: 2026-12-04 | **Last Amended**: 2026-12-28
