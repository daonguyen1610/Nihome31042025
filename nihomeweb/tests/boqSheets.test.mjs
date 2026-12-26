import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/boqSheets.ts", import.meta.url), "utf8");
const { outputText } = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
});
const { groupBoqLinesBySheet, hasSheetTabs, isUnpriced } = await import(
  `data:text/javascript;base64,${Buffer.from(outputText).toString("base64")}`
);

const line = (sheetName, amount, priceMissing = false) => ({ sheetName, amount, priceMissing });

test("groups lines by sheet in the revision sheet order, then first appearance", () => {
  const groups = groupBoqLinesBySheet(
    [line("Điện", 10), line("Xây", 20), line("VO-1", 5), line("Điện", 30)],
    ["Xây", "Điện"],
  );
  assert.deepEqual(
    groups.map((group) => group.name),
    ["Xây", "Điện", "VO-1"],
  );
  assert.equal(groups[1].lines.length, 2);
});

test("sums totals and counts missing prices per group", () => {
  const groups = groupBoqLinesBySheet(
    [line("A", 10), line("A", 0, true), line("B", 7)],
    ["A", "B"],
  );
  assert.equal(groups[0].total, 10);
  assert.equal(groups[0].missingPriceCount, 1);
  assert.equal(groups[1].total, 7);
});

test("lines without a sheet name form a last group and nothing is lost", () => {
  const lines = [line(null, 1), line("A", 2), line("", 3), line("A", 4)];
  const groups = groupBoqLinesBySheet(lines, ["A"]);
  assert.deepEqual(
    groups.map((group) => group.name),
    ["A", null],
  );
  assert.equal(
    groups.reduce((sum, group) => sum + group.lines.length, 0),
    lines.length,
  );
});

test("sheet names match exactly, case included", () => {
  const groups = groupBoqLinesBySheet([line("Điện", 1), line("điện", 1)]);
  assert.equal(groups.length, 2);
});

// NICON 31/10/2026: every sheet is a work item and all of them must show, none hidden.
test("a sheet listed by the revision but without lines still gets its group", () => {
  const groups = groupBoqLinesBySheet([line("B", 1)], ["A", "B"]);
  assert.deepEqual(
    groups.map((group) => [group.name, group.lines.length]),
    [
      ["A", 0],
      ["B", 1],
    ],
  );
  assert.equal(hasSheetTabs([line("B", 1)], ["A", "B"]), true);
  assert.equal(hasSheetTabs([line("B", 1)]), false);
});

test("a total is missing only when no line has a price", () => {
  assert.equal(isUnpriced([line("A", 0, true), line("A", 0, true)]), true);
  assert.equal(isUnpriced([line("A", 0, true), line("A", 5)]), false);
  assert.equal(isUnpriced([]), true);
});
