import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { test } from "node:test";
import ts from "typescript";

const source = readFileSync(new URL("../src/lib/scheduleTimeline.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ESNext, target: ts.ScriptTarget.ES2022 },
}).outputText;
const timelineLib = await import(
  `data:text/javascript;base64,${Buffer.from(compiled).toString("base64")}`
);
const {
  barPosition,
  buildTimeline,
  dayNumber,
  daysFromPixels,
  durationDays,
  resizeEnd,
  shiftByDays,
} = timelineLib;

const format = { day: (date) => date.toISOString().slice(8, 10), month: () => "m" };

test("a short range names each day and places bars inclusively", () => {
  const timeline = buildTimeline({
    starts: [dayNumber("2026-03-01")],
    ends: [dayNumber("2026-03-10")],
    format,
  });
  assert.equal(timeline.total, 10);
  assert.equal(timeline.days.length, 10);
  assert.deepEqual(barPosition(timeline, dayNumber("2026-03-02"), dayNumber("2026-03-03")), {
    left: 10,
    width: 20,
  });
});

test("a long range names months and years instead", () => {
  const timeline = buildTimeline({
    starts: [dayNumber("2026-11-15")],
    ends: [dayNumber("2027-02-15")],
    format,
  });
  assert.equal(timeline.days.length, 0);
  assert.deepEqual(
    timeline.years.map((year) => year.label),
    ["2026", "2027"],
  );
  assert.equal(timeline.months.length, 4);
});

test("an empty or backwards range has no axis", () => {
  assert.equal(buildTimeline({ starts: [], ends: [], format }), null);
  assert.equal(buildTimeline({ starts: [10], ends: [5], format }), null);
});

test("dragging rounds to whole days and keeps the length", () => {
  assert.equal(daysFromPixels(41, 280, 10), 1);
  assert.deepEqual(shiftByDays({ start: "2026-02-27", end: "2026-02-28" }, 2), {
    start: "2026-03-01",
    end: "2026-03-02",
  });
});

test("resizing never moves the end before the start", () => {
  assert.deepEqual(resizeEnd({ start: "2026-03-05", end: "2026-03-09" }, -10), {
    start: "2026-03-05",
    end: "2026-03-05",
  });
});

test("rowsWithAncestors keeps a match together with its parents, in the original order", () => {
  const rows = [
    { nodeId: "a", parentNodeId: "" },
    { nodeId: "b", parentNodeId: "a" },
    { nodeId: "c", parentNodeId: "b" },
    { nodeId: "d", parentNodeId: "a" },
  ];

  const kept = timelineLib.rowsWithAncestors(rows, (row) => row.nodeId === "c");

  assert.deepEqual(
    kept.map((row) => row.nodeId),
    ["a", "b", "c"],
  );
});

test("duration counts both ends and is null without dates", () => {
  assert.equal(durationDays("2026-06-01", "2026-06-12"), 12);
  assert.equal(durationDays("2026-06-01", "2026-06-01"), 1);
  assert.equal(durationDays("2026-06-01", null), null);
});
