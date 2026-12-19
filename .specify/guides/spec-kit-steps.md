# Spec-kit step details

Moved from `CLAUDE.md`. Read it when you run `/speckit-specify` or `/speckit-plan` on a change to an existing spec.

1. `/speckit-specify <what and why>`: writes the change into the existing spec. For a change to a module spec, keep the current branch, name the module spec as the target and the GitHub issue in the request, and do not let the skill create a directory or overwrite the spec with its template. If it created a `specs/<NNN>-*` directory, delete it. Only when no spec covers the area does it create `specs/<NNN>-<name>/spec.md`, which names its module spec and the GitHub issue.

3. `/speckit-plan <technical approach>`: writes `plan.md` with the Constitution Check, `research.md`, `data-model.md` and `contracts/`. For a change to an existing spec, keep these working artifacts (and `quickstart.md`, `tasks.md` and checklists) in the job's temporary directory, outside the repo, and summarize them in the PR body. When the skill ends, the `after_plan` hook in `.specify/extensions.yml` runs the `spec-review-gate` skill (mode `plan`); if it did not run, run it before `/speckit-tasks` and hand its merged findings to the Revise step.
