import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/quoteActions.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { allowedQuoteActions } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const nobody = { decides: false, canManage: false, canSend: false, reaches: true };
const approved = ["send", "cancel"];

test("an approver without the send right sees no send or cancel after approving", () => {
  assert.deepEqual(allowedQuoteActions(approved, { ...nobody, decides: false }), []);
});

test("only the person asked to decide sees approve and return", () => {
  const pending = ["approve", "rejectInternal", "cancel"];
  assert.deepEqual(allowedQuoteActions(pending, { ...nobody, decides: true }), [
    "approve",
    "rejectInternal",
  ]);
  assert.deepEqual(allowedQuoteActions(pending, { ...nobody, canManage: true }), ["cancel"]);
});

test("send and manage actions also need the quote to be in the viewer's scope", () => {
  const sender = { ...nobody, canSend: true, canManage: true };
  assert.deepEqual(allowedQuoteActions(approved, sender), ["send", "cancel"]);
  assert.deepEqual(allowedQuoteActions(approved, { ...sender, reaches: false }), []);
});
