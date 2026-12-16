import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/formatPlaceholders.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { formatPlaceholders } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);
const group = (value) => value.toLocaleString("en-US");

test("single and double braces both fill in", () => {
  assert.equal(formatPlaceholders("Xóa “{name}”?", { name: "a.pdf" }, group), "Xóa “a.pdf”?");
  assert.equal(formatPlaceholders("Xóa “{{name}}”?", { name: "a.pdf" }, group), "Xóa “a.pdf”?");
});

test("numbers are grouped and an unknown name stays as written", () => {
  assert.equal(formatPlaceholders("{n} và {{m}}", { n: 1500 }, group), "1,500 và {{m}}");
});

test("a value holding braces or a replacement pattern is kept as typed", () => {
  assert.equal(
    formatPlaceholders("Tệp {name}", { name: "{x} $& {{y}}" }, group),
    "Tệp {x} $& {{y}}",
  );
});
