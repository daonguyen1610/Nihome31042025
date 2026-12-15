import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/quoteActions.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { quoteActionButtons } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const nobody = {
  canApprove: false,
  decides: false,
  canManage: false,
  canSend: false,
  reaches: true,
};
const pending = ["approve", "rejectInternal"];
const approved = ["send", "cancel"];

test("without the right the button is not drawn", () => {
  assert.deepEqual(quoteActionButtons([...pending, ...approved], nobody), []);
});

test("an approve-right holder who is not asked to decide sees it greyed with a reason", () => {
  assert.deepEqual(quoteActionButtons(pending, { ...nobody, canApprove: true }), [
    { action: "approve", blocked: "notApprover" },
    { action: "rejectInternal", blocked: "notApprover" },
  ]);
  assert.deepEqual(
    quoteActionButtons(["approve"], { ...nobody, canApprove: true, decides: true }),
    [{ action: "approve", blocked: null }],
  );
});

test("a send or manage right outside the quote's scope is greyed with a reason", () => {
  const sender = { ...nobody, canSend: true, canManage: true };
  assert.deepEqual(quoteActionButtons(approved, sender), [
    { action: "send", blocked: null },
    { action: "cancel", blocked: null },
  ]);
  assert.deepEqual(quoteActionButtons(approved, { ...sender, reaches: false }), [
    { action: "send", blocked: "notOwner" },
    { action: "cancel", blocked: "notOwner" },
  ]);
});

test("an active pending approver does not see cancel even with manage rights", () => {
  const actions = ["approve", "rejectInternal", "cancel"];
  assert.deepEqual(
    quoteActionButtons(actions, {
      ...nobody,
      canApprove: true,
      decides: true,
      canManage: true,
      reaches: true,
    }),
    [
      { action: "approve", blocked: null },
      { action: "rejectInternal", blocked: null },
    ],
  );
  assert.deepEqual(
    quoteActionButtons(actions, {
      ...nobody,
      canApprove: true,
      decides: false,
      canManage: true,
      reaches: true,
    }),
    [
      { action: "approve", blocked: "notApprover" },
      { action: "rejectInternal", blocked: "notApprover" },
      { action: "cancel", blocked: null },
    ],
  );
});
