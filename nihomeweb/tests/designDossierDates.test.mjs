import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/designDossierDates.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { datesFromContract } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const contractA = {
  startDate: "2026-11-06T08:40:39.1213091",
  endDate: "2027-05-05T08:40:39.1213091",
};
const contractB = { startDate: "2026-12-01T00:00:00", endDate: "2027-07-04T00:00:00" };

test("an empty form takes the chosen contract's dates as UTC midnights", () => {
  assert.deepEqual(datesFromContract({ startDate: null, deadline: null }, undefined, contractA), {
    startDate: "2026-11-06T00:00:00.000Z",
    deadline: "2027-05-05T00:00:00.000Z",
  });
});

// NICON feedback row 33: switching contracts kept the first contract's dates while the hint
// said they came from the new one.
test("dates taken from the previous contract follow the newly chosen contract", () => {
  const fromA = datesFromContract({ startDate: null, deadline: null }, undefined, contractA);
  assert.deepEqual(datesFromContract(fromA, contractA, contractB), {
    startDate: "2026-12-01T00:00:00.000Z",
    deadline: "2027-07-04T00:00:00.000Z",
  });
});

test("a date the user typed stays when the contract changes", () => {
  const typed = { startDate: "2026-11-20T00:00:00.000Z", deadline: "2027-05-05T00:00:00.000Z" };
  assert.deepEqual(datesFromContract(typed, contractA, contractB), {
    startDate: "2026-11-20T00:00:00.000Z",
    deadline: "2027-07-04T00:00:00.000Z",
  });
});

test("clearing the contract keeps whatever dates are in the form", () => {
  const fromA = { startDate: "2026-11-06T00:00:00.000Z", deadline: "2027-05-05T00:00:00.000Z" };
  assert.deepEqual(datesFromContract(fromA, contractA, undefined), fromA);
});

test("a contract without dates leaves the form's dates alone", () => {
  const fromA = { startDate: "2026-11-06T00:00:00.000Z", deadline: "2027-05-05T00:00:00.000Z" };
  assert.deepEqual(datesFromContract(fromA, contractA, { startDate: null, endDate: null }), fromA);
});

test("an edited dossier whose dates came from the API still follows a newly chosen contract", () => {
  const saved = { startDate: "2026-12-01T00:00:00", deadline: "2027-03-31T00:00:00" };
  const a = { startDate: "2026-12-01", endDate: "2027-03-31" };
  const b = { startDate: "2027-01-05", endDate: "2027-06-30" };
  assert.deepEqual(datesFromContract(saved, a, b), {
    startDate: "2027-01-05T00:00:00.000Z",
    deadline: "2027-06-30T00:00:00.000Z",
  });
});
