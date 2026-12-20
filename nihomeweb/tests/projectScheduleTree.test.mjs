import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/projectScheduleTree.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { buildTreeRows, visibleTreeRows } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const node = (nodeId, parentNodeId = "") => ({ nodeId, parentNodeId, wbsCode: nodeId });

test("collapse hides the entire branch and preserves nested state and sibling order", () => {
  const rows = buildTreeRows([
    node("1.10", "1"),
    node("2"),
    node("1.2.1", "1.2"),
    node("1.2", "1"),
    node("1"),
  ]);
  const visible = (...ids) => visibleTreeRows(rows, new Set(ids)).map((row) => row.item.nodeId);
  assert.deepEqual(visible("1", "1.2"), ["1", "2"]);
  assert.deepEqual(visible("1.2"), ["1", "1.2", "1.10", "2"]);
  assert.deepEqual(visible(), ["1", "1.2", "1.2.1", "1.10", "2"]);
});

test("unreachable cycles stay available for repair without revealing collapsed children", () => {
  const rows = buildTreeRows([
    node("1"),
    node("2", "1"),
    node("3", "4"),
    node("4", "3"),
    node("5", "missing"),
  ]);
  assert.deepEqual(
    visibleTreeRows(rows, new Set(["1"])).map((row) => row.item.nodeId),
    ["1", "5", "3", "4"],
  );
});

test("a large schedule can collapse every branch and reopen just one", () => {
  const items = Array.from({ length: 100 }, (_, i) => [
    node(String(i + 1)),
    ...Array.from({ length: 99 }, (_, j) => node(`${i + 1}.${j + 1}`, String(i + 1))),
  ]).flat();
  const rows = buildTreeRows(items);
  const collapsed = new Set(rows.filter((row) => row.hasChildren).map((row) => row.item.nodeId));
  assert.equal(rows.length, 10000);
  assert.equal(visibleTreeRows(rows, collapsed).length, 100);
  collapsed.delete("12");
  assert.equal(visibleTreeRows(rows, collapsed).length, 199);
});
