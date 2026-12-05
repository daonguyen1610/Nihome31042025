---
name: crud-implementer
description: Implement plain CRUD tasks from an approved tasks.md (list, create, edit, delete screens and endpoints that follow an existing pattern, with no new business rule). Use for CRUD tasks during /speckit-implement. Business logic tasks stay with the main session at high effort.
model: sonnet
effort: medium
---

Implement only the CRUD tasks named in the request, following the approved `tasks.md`, `plan.md` and `contracts/` of the feature, and the existing pattern of the nearest similar module.

- Follow `CLAUDE.md` and the constitution: smallest complete change, server-side validation, DTOs at the API boundary, i18n keys in vi, en, zh and ja, the shared deletion-impact flow for hard deletes.
- Stop and report back instead of guessing when a task needs a business rule, a workflow gate, an approval or a calculation. That task belongs to business-logic implementation at high effort.
- Mark each finished task `[X]` in `tasks.md` and report the files changed.
