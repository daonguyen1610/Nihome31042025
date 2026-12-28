---
name: spec-review-gate
description: Run the project's spec and plan review (spec-plan-reviewer plus the EGM goldfish reviewers) in parallel and merge the findings. Runs automatically after /speckit-plan through the after_plan hook in .specify/extensions.yml. Run it with `final` after /speckit-converge, before the PR. Use when asked to review a spec, a plan or a finished feature.
argument-hint: "plan (default) | final"
user-invocable: true
---

# Spec review gate

Two kinds of reviewer find different defects, so run both on the same document before the next step.

- `spec-plan-reviewer` knows the constitution, the module spec and the customer evidence. It is the authority on business rules. It is one pass with the author's own rubric, so it shares the author's blind spots.
- The EGM goldfish reviewers read the document cold, each with one adversarial lens. They find undefined terms, speculative scope, unstated assumptions, plan claims that do not match the code, and steps an implementer could not code without guessing. They know no business rule unless you pass the files.
- `/speckit-analyze` (after tasks) checks that spec, plan and tasks agree. It does not judge design. This gate does not replace it.

## Setup

1. Resolve the feature directory (`specs/<NNN>-*/` from the argument, `.specify/feature.json` or the branch) and the module spec that `spec.md` names. Use absolute paths.
2. Find the EGM plugin root: the newest folder matching `~/.claude/plugins/cache/egm/egm/*/`. The standards are `<root>/resources/document_standards/<name>.md`. If the root or the `egm:egm-*` agent types are missing, run the `spec-plan-reviewer` alone, say that EGM was skipped and why, and tell the user to start a new session so the SessionStart hook installs it.
3. Context costs money: every reviewer reads what you pass. The constitution is about 7,000 tokens and a module spec up to 23,000. Pass each EGM reviewer only the files in its row below, never the whole set, and never the module spec in full (name the section `spec.md` cites).

## Mode `plan` (after /speckit-plan)

Skip the gate for a bug fix, a docs-only change or a change with no behavior change (no spec flow, see CLAUDE.md).

Cost and quality come from the order, not from a cheaper model on judgment work. A reviewer should read a document only once it is worth reading, so the review runs in two rounds, the way EGM orders its own stages (design first, implementation readiness last).

**Round 1: the spec and the design.** Send all calls in ONE message so they run in parallel.

| Reviewer (`subagent_type`) | Model | Target | Standard | Context | Lens |
|---|---|---|---|---|---|
| `spec-plan-reviewer` | Opus 5.6 | `spec.md`, `plan.md`, artifacts | none | reads its own | constitution, module spec, traceability |
| `egm:egm-design` | Opus 5.6 | `spec.md` | `feature-spec-standard` | none | risks, edge cases, flaws (needs judgment) |
| `egm:egm-comprehension` | Sonnet 5.6 | `spec.md` | none | none | a new NICON hire reading it cold (pattern work) |
| `egm:egm-zoom-out` | Sonnet 5.6 | `spec.md`, `plan.md` | `zoom-out-standard` | none | simplicity, reuse, YAGNI (pattern work) |

Merge (see below), then the main session runs the Revise step (Sonnet 5.6, high) on the critical and major findings.

**Round 2: the revised plan.** Reviewing the plan before Round 1's fixes would pay twice for a document that is about to change. Send in ONE message, both on Opus 5.6 because a wrong verdict here sends the implementer the wrong way:

| Reviewer (`subagent_type`) | Target | Standard | Context | Lens |
|---|---|---|---|---|
| `egm:egm-codebase-details` | `plan.md` | `implementation-readiness-standard` | none (it reads the code) | plan claims against the real code, reuse |
| `egm:egm-implementation-readiness` | `plan.md` | `implementation-readiness-standard` | `data-model.md`, `contracts/` | can an implementer code it without guessing |

Merge, then Revise once more. Do not start a third round.

Prompt for each EGM call: `Mode: REVIEW`, `TargetFile: <absolute path>`, `Standard: <absolute path>`, `GoldfishContext: <absolute paths, or none>`, and "Return at most 12 findings, one line each: severity, file, line, problem, fix. Write no file."

Left out on purpose: `egm-structural` and `egm-style` (they would push spec-kit templates toward EGM's template and clash with `plain-writing`), and `egm-inventive-catalyst` (speculative). EGM agents are read-only, so no report file lands in `specs/`.

## Mode `final` (after /speckit-converge, before the PR)

In ONE message:

1. `architecture-reviewer` (Opus 5.6) on the branch diff against `main`.
2. `egm:egm-codebase-details` (Opus 5.6) with `Mode: REVIEW`, the module spec as `TargetFile`, the changed source files as `GoldfishContext`, limited to the sections that `git diff main -- specs/` changed, and the question: does each rule marked `Implemented` and each flowchart match the code?

## Merge rules (every round)

1. Deduplicate. One finding, one line: `severity | source | file:line | problem | fix`.
2. Verify before you pass it on. For each critical or major finding, read the cited lines. Drop a finding the text or code contradicts, and list it under "Dropped" with the reason. A false finding costs a wrong revision, so this check is worth its few tokens.
3. Precedence: constitution, the decisions recorded in the module spec and the user's instructions beat `spec-plan-reviewer`, which beats EGM. Drop an EGM finding that contradicts them. `docs/Nicon/MoMs/` is suggestion input and settles no finding alone.
4. Drop EGM findings about template format or writing style.
5. Never guess a business rule to settle a finding. Mark it `[NEEDS CLARIFICATION]` and ask the user.
6. Report the merged list, ranked critical, major, minor. This gate edits nothing: the Revise step applies the list in `plan` mode, and the author of the diff does in `final` mode.
7. After a revision, re-run only the reviewers that raised a critical finding, once.

## Yield line (for pruning later)

End every report with one line per reviewer: `<reviewer>: <kept> kept, <unique> found by no other reviewer, <dropped> dropped`. Copy the lines into the PR body. After about five features, stop calling a reviewer whose `unique` is 0 every time: that cuts cost from evidence and loses no finding.
