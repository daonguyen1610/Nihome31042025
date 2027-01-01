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

const item = (status, extra = {}) => ({
  isRequired: true,
  status,
  ownerUserId: 1,
  internalDeadline: "2026-12-20",
  ...extra,
});
const doneItem = () =>
  item("Submitted", {
    verifiedAt: "2026-12-01",
    verifiedByUserId: 1,
    filePath: "a.pdf",
    originalFileName: "a.pdf",
    capabilityDocumentId: null,
  });
const pkg = (status, extra = {}) => ({ status, operationalProjectId: 9, ...extra });
const approvedFinance = pkg("x", { financeReview: { status: "Approved" } });
const tender = (checklistItems, status = "Preparing", extra = {}) => ({
  status,
  checklistItems,
  operationalProjectId: 9,
  gateTwoApprovedAt: null,
  ...extra,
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

test("the first unmet condition is the only active one, in the order the work happens", () => {
  const items = [doneItem()];
  const key = (t, plan, finance, estimate) =>
    activeKey(getTenderReadiness(t, plan, finance, estimate));
  assert.equal(key(tender(items), [], [], false), "finance");
  assert.equal(key(tender([item("Preparing", { ownerUserId: null })]), [], [], false), "planning");
  assert.equal(key(tender([]), [], [], false), "planning");
  assert.equal(key(tender(items), [pkg("Cancelled")], [], false), "finance");
  assert.equal(key(tender(items), [pkg("InProgress")], [], false), "planning");
  assert.equal(key(tender([item("Preparing")]), [pkg("Completed")], [], false), "dossier");
  assert.equal(key(tender(items), [pkg("Completed")], [], false), "finance");
  assert.equal(key(tender(items), [pkg("Completed")], [approvedFinance], false), "estimate");
  assert.equal(key(tender(items), [pkg("Completed")], [approvedFinance], true), "gate");
  assert.equal(
    key(
      tender(items, "Preparing", { gateTwoApprovedAt: "2026-12-12T10:00:00Z" }),
      [pkg("Completed")],
      [approvedFinance],
      true,
    ),
    "submit",
  );
});

test("an unknown estimate state claims no waiting step", () => {
  const steps = getTenderReadiness(
    tender([doneItem()]),
    [pkg("Completed")],
    [approvedFinance],
    null,
  );
  assert.equal(activeKey(steps), undefined);
  assert.equal(steps.find((step) => step.key === "estimate").done, false);
});

test("a submitted or cancelled tender waits on nothing", () => {
  assert.equal(activeKey(getTenderReadiness(tender([], "Submitted"), [], [], false)), undefined);
  assert.equal(activeKey(getTenderReadiness(tender([], "Cancelled"), [], [], false)), undefined);
  assert.ok(getTenderReadiness(tender([], "Won"), [], [], false).every((step) => step.done));
});
