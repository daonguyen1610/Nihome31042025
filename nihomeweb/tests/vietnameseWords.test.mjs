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

// Same cases as nihomebackend.tests/Services/VietnameseNumberFormatterTests.cs: the preview and
// the saved quote must read alike.
test("matches the server formatter on shared cases", () => {
  const cases = [
    [10, "Mười đồng"],
    [24, "Hai mươi bốn đồng"],
    [110, "Một trăm mười đồng"],
    [1000050, "Một triệu không trăm năm mươi đồng"],
    [1100000000, "Một tỷ một trăm triệu đồng"],
    [-5, "Âm năm đồng"],
  ];
  for (const [amount, words] of cases) assert.equal(toVietnameseCurrencyWords(amount), words);
});
