# Commits and PR evidence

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

### PR evidence

Every PR body has an Evidence section (`mattpocock-skills:pr` template). For a UI change, post before and after screenshots as a comment on the PR: desktop, 390px wide, and each changed state. Screenshots never go into the repository, and never get a branch or PR of their own.
