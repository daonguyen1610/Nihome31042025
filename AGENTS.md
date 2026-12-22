# AGENTS.md

This file guides Antigravity and other non-Claude agents working in Nihome (`nihomeweb` React frontend, `nihomebackend` ASP.NET Core 8 backend, SQL Server, Docker Compose).

## Shared source of truth

Project rules live in two canonical files shared with Claude Code:

- `.specify/memory/constitution.md`: binding principles, domain guardrails, UI, validation, hard-delete, testing and documentation rules.
- `CLAUDE.md`: day-to-day workflow, spec-kit sequence, checks, live UI test procedure and git rules. Its long procedures sit in `.specify/guides/`: `live-ui-test.md`, `git-commits.md`, `bug-reports.md`, `spec-kit-steps.md` and `spec-flowcharts.md`. Read the one that fits the task.
- `DESIGN.md`: visual rules for all authenticated admin UI.

Read the relevant sections of `.specify/memory/constitution.md` and `CLAUDE.md` before changing specs, code or docs. When rules conflict, follow this order: system instructions, current user request, constitution, `CLAUDE.md` and `DESIGN.md`, then existing code conventions.

## Agent-specific notes

- Skip Claude-Code-only controls in `CLAUDE.md` (`/model`, `/effort`, the Sonnet 5.6/Opus 5.6 step table, `.claude/settings.json` plugin installs, `/reload-plugins` and `.claude/hooks/ensure-tools.mjs`).
- Project skills in `.claude/skills/` are loaded through `.agents/skills.json`. Load every skill that applies before acting (`ponytail`, `plain-writing`, `speckit-*`, `senior-business-analyst`, `business-functional-qa`, `senior-designer`, `design-taste-frontend`, `architecture-design`).
- For codebase navigation when `graphify-out/graph.json` exists, query via the `graphify` MCP tools or `graphify query` before broad greps. Run `graphify update .` after editing code.
- For mandatory live UI tests, use the built-in browser agent or Chrome DevTools MCP against the running Docker Compose app (`http://localhost:5043`).

## Non-negotiable project rules

- **Spec-driven workflow:** read the module spec (`specs/001-*` to `specs/010-*`) before changing a module. Update existing module specs in place (`Target` to `Implemented` in the same PR) and keep Mermaid flowcharts in `## Sơ đồ luồng` current. Create a temporary `specs/<NNN>-*` directory only when no module spec covers the area, and fold it back before merge.
- **RBAC always (Principle X):** every view, action and approval checks a permission code. Never gate behavior on role codes or departments. Search your diff for `RbacRoleCodes`, `ROLE_CODES`, `RoleEntity.Code` and `Department` before calling work done.
- **Server authority and ADMIN config (Principles II and III):** enforce validation, authorization, gates and concurrency on the server. Never hardcode values that ADMIN can configure.
- **Four languages (Principle VI):** every user-facing string uses i18n keys in Vietnamese, English, Chinese and Japanese. Add no inline display text.
- **Smallest complete change (Principles VIII and IX):** follow the `ponytail` skill at level full. Change only what the task requires, reuse `src/lib/` and `Services/`, keep controllers thin and inject service interfaces via DI.
- **Plain writing:** all prose for people (replies, docs, specs, commits, PRs) follows `.claude/skills/plain-writing/SKILL.md`. Run `python3 .claude/skills/plain-writing/check.py <file>` (or `uv run --no-project python`) on prose files you write.
- **Business validation:** after non-trivial feature or business-rule changes, run `senior-business-analyst` and `business-functional-qa`.
- **Docs layout:** add no ad-hoc notes or reports under `docs/`. See the allowed `docs/` tree in `.specify/memory/constitution.md`.

## Required checks

- **Backend:** run `dotnet` and EF commands inside the backend Docker container (`docker compose ps` to get its name), including targeted unit/integration tests and `dotnet format --no-restore --verify-no-changes`.
- **Frontend:** in `nihomeweb/`, run `npm run format:check`, `npm run lint` and `npm run build`.
- **Live UI test:** mandatory for screen or business-flow changes. Sign in as the seeded real actor on the live Compose stack, walk the flow by clicking and typing at desktop width and 390px, check console and failed requests, and report steps and results.
- **Docs-only changes:** skip Docker, build, lint and tests; review the diff and run `git diff --check`.

## Working alongside Claude Code

- **Isolate workspaces:** run each agent in its own `git worktree` and task branch. Never let two agents edit files in the same working directory at the same time.
- **Docker Compose lock:** run `docker compose up` and live UI tests from one worktree at a time unless `COMPOSE_PROJECT_NAME` and ports are isolated.
- **Git hygiene:** stage explicit file paths (`git add path/to/file`), follow 50/72 commit messages with a body explaining why and what, and never add AI attribution (`Co-Authored-By` or generated-by lines) to commits or PRs.
- **Handoff:** pass state between agents through commits, the module spec and the GitHub Issue or PR body. Include what changed, checks run or skipped, open assumptions and next steps.

## Cross-check workflow using Claude CLI

When `claude` is installed and has available quota, Antigravity can invoke Claude Code CLI in non-interactive mode (`claude -p`) for cross-model verification while keeping Antigravity as the primary owner of file edits and browser verification.

### Strengths split in this repository

- **Antigravity leads:** end-to-end feature delivery with Orchestrator (Gemini 4 Neon/Carbon planner plus Gemini 4 Hydrogen executor), large-context codebase edits, Docker and npm checks, `graphify` and `context7` MCP lookups, parallel subagents or workflows, and mandatory live UI testing (built-in browser subagent and Chrome DevTools MCP for desktop and 390px flows, console, network, accessibility and LCP).
- **Claude CLI (`claude -p`) leads:** independent second-opinion reviews using a different model family (Claude Opus 5.6/Sonnet 5.6), reusing the repository's read-only review agents in `.claude/agents/` (`spec-plan-reviewer` and `architecture-reviewer`), and Claude-only plugins in `.claude/settings.json` (`unslop`, `impeccable`, `mattpocock-skills`) when requested.

### When Antigravity calls Claude CLI automatically

Invoke Claude CLI read-only at these checkpoints on non-trivial tasks (skip for small docs-only, copy or trivial fixes):

1. **After planning a feature or business-rule change:** run `--agent spec-plan-reviewer` against the updated module spec and plan before starting implementation.
2. **Before committing or opening a PR:** run `--agent architecture-reviewer` against the branch diff (`git diff main...HEAD` or staged/unstaged changes) to check constitution compliance, RBAC, server authority, migrations, transactions and hard-delete rules.
3. **When stuck on a bug after two failed fix attempts:** send the symptom, reproduction evidence and relevant file paths to Claude CLI (read-only) for an independent root-cause diagnosis.
4. **Only when the user explicitly requests a Claude-only edit or plugin task** (such as `crud-implementer` or `/unslop`): run it in an isolated worktree or pause Antigravity edits until the command finishes, then inspect `git diff`.

### Safe read-only invocation (Windows PowerShell)

First check `Get-Command claude -ErrorAction SilentlyContinue`. Run read-only reviews so Claude CLI never blocks on prompts, never edits files and never pollutes interactive session history:

```powershell
# Spec and plan review
claude -p "Review the updated spec and plan for <scope> against .specify/memory/constitution.md and CLAUDE.md. Report confirmed gaps by severity." --agent spec-plan-reviewer --permission-mode plan --permission-prompts none --no-session-persistence --output-format text --fallback-model sonnet

# Final diff and architecture review
claude -p "Review the current branch diff against main for <scope>. Check RBAC, server authority, migrations, transactions, i18n and scope. Report confirmed defects by severity." --agent architecture-reviewer --permission-mode plan --permission-prompts none --no-session-persistence --output-format text --fallback-model sonnet

# General read-only second opinion (debugging)
claude -p "<concise problem statement and file paths>" --permission-mode plan --permission-prompts none --disallowed-tools "Edit,Write,NotebookEdit" --no-session-persistence --output-format text --fallback-model sonnet
```

Always verify every Claude CLI finding against the actual code before changing files. Never apply an unverified suggestion blindly.

### Limit detection and fallback

Claude CLI has no pre-flight quota API. Treat Claude CLI as unavailable for the rest of the current turn if `claude` is missing, times out, or exits non-zero with errors matching `rate limit`, `usage limit`, `hit your limit`, `limit reached`, `overloaded`, `429`, `not logged in` or authentication failures.

When that happens:

1. **Stop retrying Claude CLI** in the current task (do not loop or sleep waiting for reset).
2. **Fall back immediately to Antigravity:** spawn a fresh-context review subagent (`invoke_subagent`) to perform the same independent review against `.specify/memory/constitution.md`, `CLAUDE.md`, `DESIGN.md` and the RBAC grep check.
3. **Record the fallback** in the final reply (for example: `Claude CLI cross-check: skipped (usage limit reached); completed via fresh Antigravity review subagent`).
