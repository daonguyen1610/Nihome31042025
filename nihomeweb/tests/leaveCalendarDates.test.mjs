import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const path = new URL("../src/pages/admin/hr-requests/leaveCalendarDates.ts", import.meta.url);
const compiled = ts.transpileModule(await readFile(path, "utf8"), {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { calendarMonth, isCalendarDate, leaveRangeChunks, shiftCalendarMonth } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("lays out a leap month Monday first, leaving unused cells blank", () => {
  const { from, to, weeks } = calendarMonth("2024-02-12");
  assert.equal(from, "2024-02-01");
  assert.equal(to, "2024-02-29");
  assert.deepEqual(weeks[0], [
    null,
    null,
    null,
    "2024-02-01",
    "2024-02-02",
    "2024-02-03",
    "2024-02-04",
  ]);
  assert.deepEqual(weeks.at(-1), [
    "2024-02-26",
    "2024-02-27",
    "2024-02-28",
    "2024-02-29",
    null,
    null,
    null,
  ]);
  assert.equal(calendarMonth("2021-02-01").weeks.length, 4);
  assert.equal(calendarMonth("2026-03-01").weeks.length, 6);
});

test("moves between months without carrying the day of month", () => {
  assert.equal(shiftCalendarMonth("2026-01-31", 1), "2026-02-01");
  assert.equal(shiftCalendarMonth("2026-01-31", -1), "2025-12-01");
  assert.equal(shiftCalendarMonth("2026-12-31", 1), "2027-01-01");
  assert.equal(shiftCalendarMonth("0001-01-01", -1), "0001-01-01");
  assert.equal(shiftCalendarMonth("9999-12-01", 1), "9999-12-01");
});

test("counts inclusive API spans in chunks of at most 62 days", () => {
  assert.deepEqual(leaveRangeChunks("2024-01-01", "2024-03-03"), [
    { from: "2024-01-01", to: "2024-03-02" },
    { from: "2024-03-03", to: "2024-03-03" },
  ]);
  assert.equal(leaveRangeChunks("2024-01-01", "2024-12-31").length, 6);
  assert.deepEqual(leaveRangeChunks("2024-01-01", "2025-01-01"), []);
  assert.deepEqual(leaveRangeChunks("2024-02-01", "2024-01-01"), []);
  assert.deepEqual(leaveRangeChunks("2024-02-01", ""), []);
  assert.equal(isCalendarDate("2023-02-29"), false);
  assert.equal(isCalendarDate("2024-02-29"), true);
});
