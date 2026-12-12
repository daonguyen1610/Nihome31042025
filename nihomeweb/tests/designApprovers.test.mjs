import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/designApprovers.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { canApproveDesignTask } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const now = new Date("2026-12-12T00:00:00Z");
const role = (overrides = {}) => ({
  roleCode: "DesignLead",
  scope: "Project",
  scopeValue: null,
  startedAt: "2026-01-01T00:00:00Z",
  endedAt: null,
  ...overrides,
});
const member = (roles, userId = 7) => ({ userId, roles });

test("a Design Lead of the project, the Design module or a discipline can approve", () => {
  assert.equal(canApproveDesignTask(member([role()]), null, now), true);
  assert.equal(
    canApproveDesignTask(member([role({ scope: "Module", scopeValue: "Design" })]), null, now),
    true,
  );
  assert.equal(
    canApproveDesignTask(member([role({ scope: "Discipline", scopeValue: "arch" })]), null, now),
    true,
  );
});

test("the user assigned as Design Lead of the dossier can approve without a team role", () => {
  assert.equal(canApproveDesignTask(member([], 7), 7, now), true);
});

test("other members cannot approve", () => {
  assert.equal(canApproveDesignTask(member([], 7), 9, now), false);
  assert.equal(
    canApproveDesignTask(member([role({ roleCode: "ProjectManager" })]), null, now),
    false,
  );
  assert.equal(
    canApproveDesignTask(member([role({ scope: "Module", scopeValue: "Procurement" })]), null, now),
    false,
  );
});

test("a Design Lead role that has ended does not count", () => {
  assert.equal(
    canApproveDesignTask(member([role({ endedAt: "2026-06-01T00:00:00Z" })]), null, now),
    false,
  );
});
