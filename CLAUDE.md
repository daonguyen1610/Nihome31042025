# CLAUDE.md

Nihome is NICON's management system: a React frontend (`nihomeweb`) and an ASP.NET Core 8 backend (`nihomebackend`), built and tested with Docker Compose. Work is spec-driven with [spec-kit](https://github.com/github/spec-kit). The principles live in the constitution:

@.specify/memory/constitution.md

## Project map

- `nihomeweb/`: React frontend (Playwright E2E runs here). `nihomebackend/`: ASP.NET Core 8 backend.
- `nihomebackend.tests/`: unit tests. `nihomebackend.integration.tests/`: integration tests.
- `specs/`: module specs `001` to `010`. `docs/`: canonical guides. `DESIGN.md`: admin UI rules.
- `.specify/`: constitution, spec-kit and `guides/` (long procedures this file points to). `.claude/`: skills, agents, hooks, settings. `graphify-out/`: knowledge graph.
- The app runs on Docker Compose at `http://localhost:5043`.

## Precedence

1. System and platform instructions.
2. The user's instructions for this task.
3. The constitution, this file and the repo docs (`DESIGN.md` governs authenticated admin UI).
4. Existing code conventions.

When two repo rules conflict, the more specific and more recent one wins. Note the conflict. If the choice could change business behavior or data, settle it under Delegated business decisions.

## Delegated business decisions

NICON delegated its open business questions to the user, and the user delegated them to Opus 5.6 at high effort (2026-12-28). No business question waits for NICON or goes back to the user. This is a standing user instruction, so it answers every "ask the user" or "open decision" in the constitution, the skills and the specs.

1. Read the NICON material (listed under NICON fit before approval). `docs/Nicon/MoMs/` is suggestion input only (user instruction, 2026-12-28): never build a rule from it alone, even when it states the rule clearly.
2. For every business rule, give one concrete situation to an agent on Opus 5.6, high effort. It reads Procore first, then the specialist system for that question, from Tra cứu nguồn bên ngoài below, and compares them with the NICON material.
3. It keeps, adapts or rejects each NICON point, and settles when to warn or block, who approves and what evidence is kept.
4. Write the result into the module spec as a final rule with the NICON input, the references it read and the reason, and list it in the PR body. Never write "waiting for NICON".
5. A number, limit or role assignment from NICON material is configured by ADMIN. A naming or numbering format is not enforced unless the user asks for it.

A legal condition comes from the official legal text, checked to be in force, never from a product. No outside reference supplies a legal or accounting figure. Keep project and customer details out of outside queries.

## How to work

- **Think first.** State assumptions. Show the readings of an ambiguous request instead of picking one. Ask when the request itself is unclear; a business question goes to Delegated business decisions. Say so when a simpler way exists.
- **Ponytail.** Load the `ponytail` skill (level full) before you write, fix, refactor or review code: the smallest change that fully solves the task (Principle VIII). `/ponytail lite|full|ultra` changes the level.
- **RBAC (mandatory).** Every view and action goes through a permission (Principle X). Never check a role code or a department, and never tie a feature to one department. Only approval steps list roles, and ADMIN chooses them. Before you call a change done, search your diff for `RbacRoleCodes`, `ROLE_CODES`, `RoleEntity.Code` and `Department` outside approval steps.
- **Surgical and reuse.** Every changed line traces to the request. Match the existing style, leave unrelated code alone (report dead code, do not delete it), and remove only what your change left unused. Search `src/lib/`, `Services/` and the shared frontend utilities before you write. Add no dependency without a reason.
- **Clean code (Principle IX).** Names state intent. Functions are small and do one job. No duplicated logic or magic values. Guard clauses over deep nesting. Comments only for the why. Controllers stay thin, services sit behind DI interfaces, and new cases extend code instead of growing an `if` or `switch`. Use a design pattern only to remove duplication or branching that exists now, and name it in the PR. Ponytail outranks a pattern. Report smells in code you were not asked to change.
- **Verifiable goals.** A bug becomes a failing test that then passes. A refactor keeps tests green. Multi-step work gets a short plan with a check per step.
- **Search and read.** (1) When `graphify-out/graph.json` exists, run `graphify query` first. (2) For what the graph misses, use the `Explore` subagent with `model: "haiku"` (or any search-only subagent on Haiku), put the graphify rule in its prompt, and ask for conclusions with file and line, not file dumps. (3) Read a file yourself only to edit exact lines.
- **Cost.** Read only relevant files. Run targeted tests before the full suite. Repeat no check without a reason. Never trade correctness or security for tokens.
- **Model and effort.** Follow the table below. Outside it: low effort for docs and routine fixes, high for hard debugging, architecture and security, extra high for critical changes. Raise it when new risk appears.
- **Review your diff as a stranger's.** Read the whole diff for logic errors, security holes, races, data integrity and regressions. Verify each finding in the code, separate confirmed bugs from possible risks, and report by severity. Never claim a test passed unless it ran. Approve nothing with an open critical issue. Record trade-offs, assumptions, blocked checks and residual risks.

## Tra cứu nguồn bên ngoài

Với mọi quy tắc nghiệp vụ, kể cả quy tắc đã ghi trong MoMs, và mọi câu hỏi về cách tổ chức luồng, trạng thái, biểu mẫu, giao diện hoặc tích hợp, hãy tra tài liệu chính thức theo phân hệ dưới đây. Ưu tiên hướng dẫn thao tác, đặc tả và tài liệu API. Với tính năng phụ thuộc phiên bản, kiểm tra ngày cập nhật và thông báo ngừng hỗ trợ. Trang Procore và BuildingConnected là mục lục, nên đọc tiếp bài hướng dẫn bên trong. RICS, buildingSMART và ISO chặn công cụ tải tự động, nên mở bằng trình duyệt. ISO chỉ công khai phần tóm tắt tiêu chuẩn. Đọc được nội dung trang rồi mới dẫn nó làm căn cứ.

Dùng sản phẩm tham khảo để xác định đối tượng, trạng thái, người thao tác và bằng chứng cần lưu. Khi chốt quyền, ngưỡng, bước duyệt và điều kiện chuyển trạng thái, đối chiếu cách các sản phẩm đó làm với góp ý của NICON; MoMs chỉ là góp ý. Khi điểm chưa rõ có thể thay đổi nghiệp vụ hoặc dữ liệu, ghi `[NEEDS CLARIFICATION]` vào spec và nêu quyết định cần chốt; quyết định đó được chốt theo mục Delegated business decisions, không chờ NICON. Khi một nguồn bên ngoài ảnh hưởng đến thiết kế, ghi link và phần áp dụng vào spec hoặc plan của phân hệ.

Với pháp lý Việt Nam, dẫn văn bản và điều khoản cụ thể. Kiểm tra hiệu lực và phạm vi áp dụng theo loại công trình. Với tiêu chuẩn quốc tế, ghi rõ phiên bản và phạm vi NICON áp dụng. Với API, dùng tài liệu của nhà cung cấp dịch vụ làm căn cứ kỹ thuật.

### Nguồn nghiệp vụ theo phân hệ

- **CRM và báo giá:** [Odoo 19 – Create quotations](https://www.odoo.com/documentation/19.0/applications/sales/sales/sales_quotations/create_quotations.html), [bản nguồn chính thức trên GitHub](https://github.com/odoo/documentation/blob/19.0/content/applications/sales/sales/sales_quotations/create_quotations.rst).
- **Đấu thầu và so sánh chào thầu:** [Autodesk BuildingConnected – Bid Leveling](https://support.buildingconnected.com/hc/en-us/articles/47949854611219-Bid-Leveling-Overview).
- **BOQ, ngân sách, phát sinh và thanh toán:** [Procore – Budget](https://v2.support.procore.com/product-manuals/budget-project), [Procore – Change Events](https://v2.support.procore.com/product-manuals/change-events-project), [Oracle Primavera Unifier – Cost Transactions](https://docs.oracle.com/cd/G18097_01/English/User_Guides/udesigner/77655.htm). Đối chiếu dữ liệu nhập với [workbook BOQ của NICON](docs/Nicon/BOQ/).
- **Cung ứng, RFQ và so sánh nhà cung cấp:** [Odoo 19 – Requests for Quotation](https://www.odoo.com/documentation/19.0/applications/inventory_and_mrp/purchase/manage_deals/rfq.html), [Odoo 19 – Call for Tenders](https://www.odoo.com/documentation/19.0/applications/inventory_and_mrp/purchase/manage_deals/calls_for_tenders.html), [bản nguồn RFQ](https://github.com/odoo/documentation/blob/19.0/content/applications/inventory_and_mrp/purchase/manage_deals/rfq.rst), [bản nguồn Call for Tenders](https://github.com/odoo/documentation/blob/19.0/content/applications/inventory_and_mrp/purchase/manage_deals/calls_for_tenders.rst).
- **Duyệt bản vẽ, phiên bản và phát hành hồ sơ:** [Autodesk Docs – Approval Workflows](https://help.autodesk.com/cloudhelp/ENU/Docs-Reviews/files/getting-started-reviews/Reviews_Create_Edit.html), [Oracle Aconex – Update documents](https://help.aconex.com/documents/update-document/).
- **Tiến độ, WBS, baseline và đường găng:** [Microsoft Project – Baseline](https://support.microsoft.com/en-us/project/set-and-save-a-baseline), [Microsoft Project – Critical Path](https://support.microsoft.com/en-us/project/show-the-critical-path-of-your-project-in-project), [Oracle Primavera P6 – Creating Baselines](https://docs.oracle.com/cd/G48897_01/p6help/en/7961_1.htm), [Oracle P6 Professional – Create a baseline](https://docs.oracle.com/en/industries/construction-engineering/primavera-p6-professional/26/pro-user/createabaseline-18713a.html).
- **Thi công, nhật ký, QA/QC và punch list:** [Procore – Daily Log](https://v2.support.procore.com/product-manuals/daily-log-project), [Procore – Punch List Workflow](https://v2.support.procore.com/faq-what-is-the-punch-list-work-flow), [Fieldwire – Inspections](https://help.fieldwire.com/hc/en-us/articles/360016259372-How-to-create-inspections-in-Fieldwire).
- **Hồ sơ hoàn công và bàn giao:** [Autodesk Forma Build – Assemble Handover Package](https://help.autodesk.com/cloudhelp/ENU/Docs-Admin/files/project-administration/handover/use-handover/assemble-package/Handover_Assemble_Package_Build.html), [thông báo chuyển từ As-built Export sang Handover](https://help.autodesk.com/cloudhelp/ENU/Docs-Whats-New/files/november-26/Administration_Whats_New_November_26.html).
- **Báo cáo điều hành và truy xuống chi tiết:** [FastCons – Sản lượng giao thầu](https://helpfastcons.fastwork.vn/huong-dan-chi-tiet/bao-cao-du-an/khoi-luong/san-luong-giao-thau), [Microsoft Power BI – Drillthrough](https://learn.microsoft.com/en-us/power-bi/create-reports/desktop-drillthrough). Tham khảo cách trình bày và truy về dữ liệu nguồn. Công thức KPI lấy theo đặc tả NICON.

### Tiêu chuẩn, pháp lý và tích hợp

- **Đo bóc khối lượng:** [RICS – New Rules of Measurement, gồm NRM 2](https://www.rics.org/profession-standards/rics-standards-and-guidance/sector-standards/construction-standards/nrm), [bài giải thích phạm vi NRM của RICS](https://ww3.rics.org/uk/en/journals/construction-journal/nrm-an-updated-suite-in-the-works.html).
- **BIM và quản lý thông tin:** [buildingSMART – Industry Foundation Classes](https://www.buildingsmart.org/standards/bsi-standards/industry-foundation-classes/), [buildingSMART – BIM Collaboration Format](https://www.buildingsmart.org/standards/bsi-standards/bim-collaboration-format/), [ISO 19650-1](https://www.iso.org/standard/68078.html), [IMI Framework – hướng dẫn áp dụng ISO 19650](https://imiframework.org/resources/).
- **Pháp lý xây dựng Việt Nam:** [Cổng tra cứu văn bản Chính phủ](https://vanban.chinhphu.vn/).
- **Google Drive:** [Chia sẻ tệp và thư mục](https://developers.google.com/workspace/drive/api/guides/manage-sharing), [quản lý Shared Drives](https://developers.google.com/workspace/drive/api/guides/manage-shareddrives), [tải tệp và tiếp tục sau gián đoạn](https://developers.google.com/workspace/drive/api/guides/manage-uploads).

## Spec-driven workflow

Read the module spec before you change a module; it describes what is delivered today.

- **Feature or business-rule change:** update the existing spec in place. Mark new and changed rules `Target` and flip them to `Implemented` in the same PR. Create `specs/<NNN>-*` only when no spec covers the area. That directory lives until its PR merges: fold its rules into the module spec, move its API contracts to `docs/application_developer.md`, fix every link, delete it.
- **Bug fix, docs-only, no behavior change:** skip the flow (see Bug reports). If the fix changes what the module spec says, update the spec too.

Run the skills in order, one at a time, and review each result first:

1. `/speckit-specify`: write the change into the existing spec.
2. `/speckit-clarify`: resolve every `[NEEDS CLARIFICATION]` under Delegated business decisions; never guess a business rule.
3. `/speckit-plan`: then `spec-review-gate` (mode `plan`). The `after_plan` hook runs it; run it yourself if it did not. Revise the spec and plan from its findings.
4. `/speckit-tasks`, then `/speckit-analyze`: fix every critical finding before you implement.
5. `/speckit-implement`, then `/speckit-converge` until no gap is left, then `spec-review-gate` with `final` (converge does not start it).
6. Same PR: the spec matches the delivered behavior (rules `Implemented`, flowcharts current), and `docs/user_guide.md` and `docs/application_developer.md` are updated where behavior or contracts changed.

Flowcharts: each spec shows its delivered flows as Mermaid in `## Sơ đồ luồng`. A change to a status, transition, gate or approver updates them in the same PR.

Step details and flowchart rules: `.specify/guides/spec-kit-steps.md`, `.specify/guides/spec-flowcharts.md`.

### Model and effort per step

Skills and agents set their model and effort in their own frontmatter. For a step with neither, switch with `/model` and `/effort` first.

| Step | Model | Effort | Set by |
|---|---|---|---|
| Constitution, Specify, Clarify, Plan | Sonnet 5.6 | High | the matching `speckit-*` skill |
| Tasks | Sonnet 5.6 | Medium | `speckit-tasks` skill |
| Review spec and plan | Opus 5.6 (EGM comprehension and zoom-out: Sonnet 5.6) | High | `spec-review-gate` skill (`spec-plan-reviewer` plus EGM) |
| Revise spec and plan | Sonnet 5.6 | High | main session |
| Analyze | Sonnet 5.6 | High | `speckit-analyze` skill |
| Implement CRUD | Sonnet 5.6 | Medium | `crud-implementer` agent |
| Implement business logic | Sonnet 5.6 | High | `speckit-implement` skill |
| Final architecture review | Opus 5.6 | High | `spec-review-gate`, mode `final` |
| Search files, read code | Haiku | Low | `Explore` subagent, `model: "haiku"` |
| Business decision | Opus 5.6 | High | agent with `model: "opus"`, `effort: "high"` |

Review sits after Plan (review, revise, then Tasks) and after Converge (final review before the PR). Hand plain CRUD tasks to `crud-implementer`; keep business logic in `speckit-implement`. When spec-kit regenerates a skill, put its `model` and `effort` lines back.

## Skills and tools

Skills live in `.claude/skills/`; plugins are enabled in `.claude/settings.json` (accept Claude Code's install offer). The `ensure-tools.mjs` hook installs `uv`, `graphify` and `specify` at session start. Load only the skills the task needs:

**Missing plugins or skills.** At session start the hook lists the plugins of `.claude/settings.json` and the design skills (`ui-ux-pro-max`, `no-ai-design-slop`, `animate-expo`) that this machine lacks. When it lists any, Claude installs them with `node .claude/hooks/ensure-tools.mjs --install`, says which ones it installed, and reminds the user that they load after `/reload-plugins` or in a new session.

| Task | Load |
|---|---|
| Any code | `ponytail` |
| Any prose for people | `plain-writing` |
| Feature or business-rule change | the `speckit-*` skills, in order |
| UI change | `senior-designer`, `impeccable`, `design-taste-frontend`, `ui-ux-pro-max`, `modern-web-guidance`; `superdesign` for draft variants; `no-ai-design-slop` last |
| Bug | the debugging skills of `superpowers` |
| Validation of a feature | `senior-business-analyst`, then `business-functional-qa` |
| Cross-module or contract change | `architecture-design` |

- **Plain writing (mandatory).** All prose for people (replies, docs, specs, README, commits, PRs, code comments; Vietnamese or English) follows `.claude/skills/plain-writing/SKILL.md`. Run `python3 .claude/skills/plain-writing/check.py <file>` on every prose file you write (without Python: `uv run --no-project python`).
- **Design quality.** `DESIGN.md` (its design principles and library rules included) is the one design system for the whole app: no one-off colours, sizes or fonts. Read each design skill before writing UI code. Each has one job:
  - `ui-ux-pro-max` picks a style, palette and type pairing only where none exists. Nihome has brand tokens and fonts, so keep them.
  - `impeccable` designs and builds every screen and component: hierarchy, layout, typography, spacing and UX copy.
  - `animate-expo` covers motion, gestures and haptics in an Expo (React Native) app. It does not apply to the web frontend, where motion follows `DESIGN.md` and `impeccable`.
  - `no-ai-design-slop` is the final check before a screen is done. Remove what it flags, and finish each screen's report with a short note of what it flagged and what changed.
  When skills disagree, the existing brand wins, then `impeccable`. Use real content and realistic data. Judge layout, beauty and ease of use on screenshots, not only responsive and accessibility checks, and let the user approve a redesigned screen before it merges. When a skill is missing, say so and do not claim its check. Admin UI: `DESIGN.md` wins over every skill. Public pages (`/`, `/services`, `/projects`, `/news`, `/activities`, `/clients`, `/recruitment`, `/contact`, `/login`): keep the Nicon brand and take direction from NICON's real work. No inline display text; every string is an i18n key in all four languages.
- **Modern web guidance.** Before frontend code that touches a browser feature (dialog, table, form, dark mode, scrolling, images, dates, accessibility, Core Web Vitals), follow `.specify/guides/modern-web-guidance.md`. Never put project details in a query: the CLI sends it to Google. `DESIGN.md`, the constitution and existing components win over a guide.
- **Business validation.** After a non-trivial feature or business-rule change, run `senior-business-analyst`, then `business-functional-qa`. Both must pass before the feature is business-ready. Prefer a separate agent or clean context; if you validate your own work, reread the source evidence and record that limit. Report ambiguity, missing evidence, defects, blocked checks and residual risk. Requirement risk is accepted under Delegated business decisions. Fix findings only when asked, then rerun the affected validation.
- **NICON fit before approval (mandatory).** No PR is approved or merged until a review of its final head confirms that the delivered behavior matches the recorded decisions and fits NICON's business. Check it against the module spec, `docs/user_guide.md`, `docs/Nicon_BreakTask_v1.xlsx` and `docs/Nicon/` (MoMs, PRD and workflow documents, BOQ samples; MoMs as suggestions). The PR body lists each business rule with its NICON input (file and line or section), the outside reference read and the verdict: follows, adapted or rejected, with the reason. A mismatch with a recorded decision, a missed point or a rule that rests on a MoM alone blocks the merge until it is fixed.
- **EGM (document review only).** `spec-review-gate` runs its read-only reviewers. Never call `/egm`, `egm-brainstorm`, `egm-draft`, `egm-lite`, `egm-resolve`, `egm-bootstrap` (they write outside the spec-kit flow) or `egm-review` (it writes reports into `specs/`). EGM never reviews code: use `/code-review` and `architecture-reviewer`.
- **Issues and domain docs.** Issues live in GitHub Issues on `daonguyen1610/Nihome31042025` (`gh`) and link to the spec they change; external PRs are not a request surface. See `docs/agents/issue-tracker.md`, `docs/agents/triage-labels.md` and `docs/agents/domain.md` (root `GLOSSARY.md`, `docs/adr/`).
- **graphify.** `/graphify` loads the graphify skill first. When `graphify-out/graph.json` exists, run `graphify query "<question>"` before your first grep or source read, and read raw files only for lines the graph located. Use `graphify path "<A>" "<B>"` for relationships, `graphify explain "<concept>"` for one concept, `graphify section "<heading>"` for Markdown text. Browse `graphify-out/wiki/index.md` when it exists; read `GRAPH_REPORT.md` only for broad architecture review. After changing code, run `graphify update .`.

## Task lifecycle

For every non-trivial task:

1. Inspect the repo and find the affected module spec, code, data, docs and test layers.
2. Settle the acceptance criteria and the API and data contracts.
3. Make the smallest complete change.
4. Add or update tests at the lowest layer that proves the behavior.
5. Run the relevant checks. Tell a bad test from a product defect.
6. Review the diff for scope, security, compatibility and stray changes.
7. Update the module spec, docs and seed data where needed.
8. Commit (see Git).

Work is not done while required validation is skipped. When a check cannot run, say why and name the risk.

### Bug reports

Reproduce on unchanged code with the smallest regression test at the right layer. Find the root cause, make the smallest complete fix, and prove the original symptom is gone with before and after evidence. Steps: `.specify/guides/bug-reports.md`.

## Checks

Run `dotnet`, EF and database commands inside the backend container (`docker compose ps` shows its name), never on the host. Inspect every generated migration before you apply it.

```bash
docker exec <backend-container> dotnet build
docker exec <backend-container> dotnet ef migrations add <Name>   # also: database update, migrations remove, migrations script
docker exec <backend-container> dotnet test nihomebackend.tests/nihomebackend.tests.csproj
docker exec <backend-container> dotnet test nihomebackend.integration.tests/nihomebackend.integration.tests.csproj
docker exec <backend-container> dotnet format --no-restore --verify-no-changes
```

- **.NET change:** run `dotnet format` for the affected projects (test projects included), then verify the solution as CI does. A green build or test run does not replace the format check. Rerun affected tests after the final edit. A new or changed integration or E2E test must run and pass after its final edit; if its environment is unavailable, report it as not run and the work as unverified.
- **Frontend change:** follow the Prettier config (never squeeze JSX, TypeScript, CSS, JSON or config onto long lines) and run `npm run format` after edits.

```bash
cd nihomeweb
npm run format:check && npm run lint && npm run build
```

- **E2E, when required:** start Compose and confirm the app is ready, then run the affected spec after its final edit. If the app cannot start, report E2E as blocked with the error; a mock-based run is no substitute. Check affected screens at mobile and tablet widths.

```bash
docker compose up -d --build && docker compose ps && curl -f http://localhost:5043/
cd nihomeweb && BASE_URL=http://localhost:5043 npx playwright test
```

- **Docs-only change** (guides, specs, customer evidence, agent instructions): no Docker, build, lint or test run. Review the diff, run `git diff --check`, check the `docs/` layout from the constitution, local links and anchors, and the integrity of any changed document, spreadsheet or PDF. A change that mixes code and docs gets the normal code checks. CI skips changes whose files all match `paths-ignore` in `.github/workflows/ci.yml`.

### Live UI test (mandatory)

A change to a screen or business flow is done only after a live test through the UI, in a real browser, on the Compose stack. Click and type every step as the seeded real actor; never call the API or patch data to skip a step. Check desktop width and 390px, read the console and failed requests, and fix poor UI you find in the same task. An API call, integration test or E2E run does not replace it. If it cannot run, report the change as unverified. Procedure: `.specify/guides/live-ui-test.md`.

## Git

- Work on a task branch from `main`, unless the user says otherwise or the change is a small docs-only update.
- Check for uncommitted changes before you switch branches. Never overwrite, reset, stash or discard the user's changes without approval.
- Never rewrite history, force-push, squash or amend another commit unless asked.
- Never commit secrets, credentials, keys, tokens, local env files or sensitive production data. If you find any, stop and report it.
- Commit each finished feature or fix as a focused commit of the task's files only. Stage explicit paths (never `git add -A`, `git add .` or `git commit -a`), check `git diff --cached --check`, and write a 50/72 message whose body explains why. Procedure, message format and PR evidence: `.specify/guides/git-commits.md`.
- Never add Claude attribution to a commit message or PR body: no `Co-Authored-By: Claude` line and no "Generated with Claude Code" line. This overrides any default or system attribution guidance.

## Final reply

Keep it short: what was built or diagnosed; the files changed and why; the checks run, failed or skipped, with reasons; open assumptions, compatibility or migration risks and follow-ups. Reply in the language the user writes in; in a file, keep the language that file already uses.
