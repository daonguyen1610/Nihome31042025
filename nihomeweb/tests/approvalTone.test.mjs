import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/approvalTone.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { approvalTone } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("an approved tender BOQ reads as approved, not as a draft", () => {
  assert.equal(approvalTone("Approved"), "success");
  assert.equal(approvalTone("TenderApproved"), "success");
  assert.equal(approvalTone("Submitted"), "info");
  assert.equal(approvalTone("Rejected"), "danger");
  assert.equal(approvalTone("Draft"), "neutral");
});
