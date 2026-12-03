import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/rbacPermissionSets.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { buildPermissionSets, reconcileDrafts, permissionSetKey, copyIntoDraft } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const roles = [
  { id: 3, code: "SALE" },
  { id: 12, code: "DEPT_HEAD", grantsByDepartment: true },
];
const codes = ["HR", "FINANCE", "SALES", "TECH", "CONSTRUCTION", "ADMIN"];
const groups = codes.map((code, index) => ({ id: index + 1, code, sortOrder: 60 - index * 10 }));

test("each department gives DEPT_HEAD its own set, ordered by sortOrder", () => {
  const sets = buildPermissionSets(roles, groups);
  assert.deepEqual(
    sets.map((set) => set.key),
    ["3", "12:6", "12:5", "12:4", "12:3", "12:2", "12:1"],
  );
  assert.equal(sets.filter((set) => set.group).length, 6);
  assert.equal(sets[1].group.code, "ADMIN");
  assert.equal(sets[0].group, null);
});

test("a new department adds one set", () => {
  const sets = buildPermissionSets(roles, [...groups, { id: 9, code: "QA", sortOrder: 99 }]);
  assert.equal(sets.filter((set) => set.group).length, 7);
  assert.ok(sets.some((set) => set.key === permissionSetKey(12, 9)));
});

test("a FINANCE draft survives an HR reload and stays on FINANCE", () => {
  const prev = { "12:2": new Set(["a"]), "12:1": new Set(["a"]) };
  const draft = { "12:2": new Set(["a", "crm.leads.view"]), "12:1": new Set(["a"]) };
  const server = { "12:2": new Set(["a"]), "12:1": new Set(["a", "hr.view"]) };
  const next = reconcileDrafts(prev, server, draft, ["12:2", "12:1"]);
  assert.deepEqual([...next["12:2"]].sort(), ["a", "crm.leads.view"]);
  assert.deepEqual([...next["12:1"]].sort(), ["a", "hr.view"]);
});

test("an untouched set takes fresh server data, a new set starts from the server", () => {
  const next = reconcileDrafts(
    { 3: new Set(["x"]) },
    { 3: new Set(["y"]), "12:9": new Set() },
    { 3: new Set(["x"]) },
    ["3", "12:9"],
  );
  assert.deepEqual([...next["3"]], ["y"]);
  assert.equal(next["12:9"].size, 0);
});

test("a copy into a set that is still loading is kept", () => {
  const draft = copyIntoDraft({}, "12:9", new Set(["crm.leads.view"]));
  const next = reconcileDrafts({}, { 3: new Set() }, draft, ["3", "12:9"]);
  assert.deepEqual([...next["12:9"]], ["crm.leads.view"]);
});

test("deleting a department drops its draft", () => {
  const prev = { "12:1": new Set(), "12:2": new Set() };
  const draft = { "12:1": new Set(["x"]), "12:2": new Set(["y"]) };
  const next = reconcileDrafts(prev, { "12:1": new Set() }, draft, ["12:1"]);
  assert.deepEqual(Object.keys(next), ["12:1"]);
});

test("copying a template fills only the draft and keeps no link to the template", () => {
  const template = new Set(["crm.leads.view"]);
  const draft = copyIntoDraft({ 3: new Set(["x"]) }, "12:9", template);
  template.add("later.change");
  assert.deepEqual([...draft["12:9"]], ["crm.leads.view"]);
  assert.deepEqual([...draft["3"]], ["x"]);
  // The new set's server data arrives empty; the copied draft stays unsaved.
  const next = reconcileDrafts({}, { 3: new Set(["x"]), "12:9": new Set() }, draft, ["3", "12:9"]);
  assert.deepEqual([...next["12:9"]], ["crm.leads.view"]);
});
