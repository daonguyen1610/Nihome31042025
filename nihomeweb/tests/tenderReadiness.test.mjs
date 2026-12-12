import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/pages/admin/tenderChecklist.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { countOpenChecklistItems, getTenderReadiness } = await import(
  `data:text/javascript;base64,${Buffer.from(compiled).toString("base64")}`
);

const item = (status, extra = {}) => ({ isRequired: true, status, ...extra });
const doneItem = () =>
  item("Submitted", {
    verifiedAt: "2026-12-01",
    verifiedByUserId: 1,
    filePath: "a.pdf",
    originalFileName: "a.pdf",
    capabilityDocumentId: null,
  });
const pkg = (status, extra = {}) => ({ status, operationalProjectId: 9, ...extra });
const tender = (checklistItems, status = "Preparing") => ({
  status,
  checklistItems,
  operationalProjectId: 9,
});
const activeKey = (steps) => steps.find((step) => step.active)?.key;

test("counts only required documents that are not started or still being prepared", () => {
  assert.equal(
    countOpenChecklistItems([
      item("NotStarted"),
      item("Preparing"),
      item("Done"),
      item("Submitted"),
      item("NotApplicable"),
      item("NotStarted", { isRequired: false }),
    ]),
    2,
  );
});

test("the first unmet condition is the only active one", () => {
  const items = [doneItem()];
  assert.equal(activeKey(getTenderReadiness(tender(items), [], [])), "planning");
  assert.equal(activeKey(getTenderReadiness(tender(items), [pkg("InProgress")], [])), "planning");
  assert.equal(
    activeKey(getTenderReadiness(tender([item("Preparing")]), [pkg("Completed")], [])),
    "dossier",
  );
  assert.equal(activeKey(getTenderReadiness(tender(items), [pkg("Completed")], [])), "finance");
  assert.equal(
    activeKey(
      getTenderReadiness(
        tender(items),
        [pkg("Completed")],
        [pkg("x", { financeReview: { status: "Approved" } })],
      ),
    ),
    "submit",
  );
});

test("a submitted or cancelled tender waits on nothing", () => {
  assert.equal(activeKey(getTenderReadiness(tender([], "Submitted"), [], [])), undefined);
  assert.equal(activeKey(getTenderReadiness(tender([], "Cancelled"), [], [])), undefined);
  assert.ok(getTenderReadiness(tender([], "Won"), [], []).every((step) => step.done));
});
