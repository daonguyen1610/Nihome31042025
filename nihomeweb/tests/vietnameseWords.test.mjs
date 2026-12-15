import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/vietnameseWords.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { toVietnameseCurrencyWords } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("reads zero and core Vietnamese number edge cases", () => {
  assert.equal(toVietnameseCurrencyWords(0), "Không đồng");
  assert.equal(toVietnameseCurrencyWords(Number.NaN), "Không đồng");
  assert.equal(toVietnameseCurrencyWords(15), "Mười lăm đồng");
  assert.equal(toVietnameseCurrencyWords(21), "Hai mươi mốt đồng");
  assert.equal(toVietnameseCurrencyWords(105), "Một trăm lẻ năm đồng");
  assert.equal(toVietnameseCurrencyWords(1005), "Một nghìn không trăm lẻ năm đồng");
});

test("reads large quote totals, decimals and USD suffix", () => {
  assert.equal(
    toVietnameseCurrencyWords(630864720),
    "Sáu trăm ba mươi triệu tám trăm sáu mươi bốn nghìn bảy trăm hai mươi đồng",
  );
  assert.equal(toVietnameseCurrencyWords(1500.75), "Một nghìn năm trăm đồng");
  assert.equal(toVietnameseCurrencyWords(2500, "USD"), "Hai nghìn năm trăm đô la Mỹ");
  assert.equal(toVietnameseCurrencyWords(2500, "usd"), "Hai nghìn năm trăm đô la Mỹ");
});
