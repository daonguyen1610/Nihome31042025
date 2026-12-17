import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(
    new URL("../src/pages/admin/construction/qaQcTemplateGroups.ts", import.meta.url),
    "utf8",
  ),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { groupQaQcTemplates } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const row = (id, code, version, isPublished, nameVi = `Mẫu ${code}`) => ({
  id,
  code,
  nameVi,
  version,
  isPublished,
});

test("versions of one code form one group, newest first", () => {
  const [group] = groupQaQcTemplates([
    row(1, "BB07-I010-02", 1, true),
    row(2, "BB07-I010-02", 2, true),
  ]);
  assert.deepEqual(
    group.versions.map((v) => v.version),
    [2, 1],
  );
  assert.equal(group.latest.version, 2);
  assert.equal(group.inUse.version, 2);
  assert.equal(group.pendingDraft, null);
});

test("a draft newer than the published version waits to be published", () => {
  const [group] = groupQaQcTemplates([row(1, "BB06-01", 1, true), row(2, "BB06-01", 2, false)]);
  assert.equal(group.inUse.version, 1);
  assert.equal(group.pendingDraft.version, 2);
});

test("a template with only a draft has nothing in use", () => {
  const [group] = groupQaQcTemplates([row(1, "BB06-02", 1, false)]);
  assert.equal(group.inUse, null);
  assert.equal(group.pendingDraft.version, 1);
});

test("groups sort by code with numbers in order, and the name follows the newest version", () => {
  const groups = groupQaQcTemplates([
    row(1, "BB07-I010-10", 1, true),
    row(2, "BB07-I010-02", 1, true, "Tên cũ"),
    row(3, "BB07-I010-02", 2, true, "Tên mới"),
  ]);
  assert.deepEqual(
    groups.map((g) => g.code),
    ["BB07-I010-02", "BB07-I010-10"],
  );
  assert.equal(groups[0].name, "Tên mới");
});
