import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/numberFormat.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const {
  formatVnd,
  groupedCaret,
  groupNumber,
  groupTyped,
  parseVnd,
  parseVndDecimal,
  readTyped,
  setActiveCurrency,
  withTypedSign,
} = await import("data:text/javascript;base64," + Buffer.from(compiled).toString("base64"));

test("price quantities keep three- and four-place decimals", () => {
  for (const [text, expected] of [
    ["0.001", 0.001],
    ["0.0001", 0.0001],
    ["12.345", 12.345],
    ["12,500.1234", 12500.1234],
    ["12.500,1234", 12500.1234],
  ]) {
    assert.equal(parseVndDecimal(text, 4), expected);
  }
});

test("price quantities keep grouped integers and reject invalid precision", () => {
  assert.equal(parseVndDecimal("12,500", 4), 12500);
  assert.equal(parseVndDecimal("0", 4), 0);
  assert.equal(parseVndDecimal("", 4), 0);
  for (const text of ["0.00001", "not a number", "1.23.456", "-1"]) {
    assert.ok(Number.isNaN(parseVndDecimal(text, 4)), text);
  }
});

test("existing currency fields retain their separator interpretation", () => {
  assert.equal(parseVndDecimal("85.000"), 85000);
  assert.equal(parseVndDecimal("85,000"), 85000);
  assert.equal(parseVndDecimal("85.000,50"), 85000.5);
  assert.equal(parseVndDecimal("85,000.50"), 85000.5);
});

test("empty amounts keep the placeholder in every currency", () => {
  for (const currency of ["VND", "USD"]) {
    setActiveCurrency(currency);
    for (const value of ["", "   ", null, undefined, Number.NaN]) {
      assert.equal(formatVnd(value), "—", `${currency} ${String(value)}`);
    }
    assert.equal(formatVnd("1500.5"), currency === "USD" ? "1,501" : "1,500.5");
  }
  setActiveCurrency("VND");
});

test("money fields that allow decreases keep a typed minus sign", () => {
  assert.equal(withTypedSign("-20.000.000", parseVnd("-20.000.000")), -20_000_000);
  assert.equal(withTypedSign("  -45000000 ", parseVnd("  -45000000 ")), -45_000_000);
  assert.equal(withTypedSign("20.000.000", parseVnd("20.000.000")), 20_000_000);
  // A lone minus while typing is still zero, never "-0".
  assert.ok(Object.is(withTypedSign("-", parseVnd("-")), 0));
});

test("typing a long amount digit by digit keeps grouping it", () => {
  for (const scale of [0, 2, 4]) {
    let text = "";
    for (const key of "1234567") text = groupTyped(text, text + key, scale);
    assert.equal(text, "1,234,567", `scale ${scale}`);
    assert.equal(parseVndDecimal(text, scale || 2), 1234567);
  }
});

test("a typed decimal separator is kept", () => {
  let text = "";
  for (const key of "12500.25") text = groupTyped(text, text + key, 2);
  assert.equal(text, "12,500.25");
  text = "";
  for (const key of "0.001") text = groupTyped(text, text + key, 4);
  assert.equal(text, "0.001");
  assert.equal(groupTyped("10,000", "10,00", 2), "1,000");
});

test("a zero never starts a thousands group", () => {
  assert.equal(parseVndDecimal("0,001", 4), 0.001);
  assert.ok(Number.isNaN(parseVndDecimal("0,001", 2)));
});

test("a number field shows grouped values with a dot decimal", () => {
  for (const [value, expected] of [
    [1234567, "1,234,567"],
    ["12500.25", "12,500.25"],
    [-1000, "-1,000"],
    [0, "0"],
    ["", ""],
    [undefined, ""],
    [Number.NaN, ""],
  ]) {
    assert.equal(groupNumber(value), expected);
  }
});

test("a number field hands its owner a plain number string", () => {
  for (const [text, expected] of [
    ["1,234,567", "1234567"],
    ["12,500.", "12500"],
    ["2,5", "2.5"],
    [".5", "0.5"],
    ["12.500", "12.5"],
    ["-1,000", "-1000"],
    ["-", ""],
    ["1.2.3", ""],
  ]) {
    assert.equal(readTyped(text, true), expected, text);
  }
  assert.equal(readTyped("-5", false), "5");
});

test("the integer part stays grouped around a decimal point", () => {
  let text = "";
  for (const key of "1000.5") text = groupTyped(text, text + key, 2);
  assert.equal(text, "1,000.5");
  assert.equal(groupTyped("1,000.5", "1,0000.5", 2), "10,000.5");
});

const typed = (keys, scale) =>
  [...keys].reduce((text, key) => groupTyped(text, text + key, scale), "");

test("a typed dot is a decimal point, never a thousands separator", () => {
  // Digits beyond the field's decimal places are not taken.
  assert.equal(typed("12.345", 2), "12.34");
  assert.equal(typed("12.5", 0), "12.");
  assert.equal(typed("1.2.3", 2), "1.23");
  // The field writes the commas itself, so a typed one changes nothing.
  assert.equal(typed("1,000", 2), "1,000");
});

test("a pasted number in either style is rewritten at once", () => {
  for (const [pasted, scale, shown] of [
    ["85.000,50", 2, "85,000.5"],
    ["3.600.000", 0, "3,600,000"],
    ["85.000", 0, "85,000"],
    ["1,234.5", 2, "1,234.5"],
    ["1234567", 2, "1,234,567"],
    ["2,5", 4, "2.5"],
    ["12.5", 0, ""],
  ]) {
    assert.equal(groupTyped("", pasted, scale), shown, pasted);
  }
  assert.equal(groupTyped("7", "-1.000.000", 0, true), "-1,000,000");
});

test("typing after the zero a field starts with replaces it", () => {
  for (const scale of [0, 20]) {
    let text = "0";
    for (const key of "1000") text = groupTyped(text, text + key, scale);
    assert.equal(text, "1,000", `scale ${scale}`);
  }
  assert.equal(groupTyped("0", "0.", 2), "0.");
  assert.equal(parseVndDecimal("01,000", 2), 1000);
  // Deleting the first digit keeps the zeros behind it for the next one.
  assert.equal(groupTyped("1,000", ",000", 0), "000");
});

test("the caret stays after the character that was just typed", () => {
  // "12,345" with a dot typed after "12," keeps the caret behind the dot.
  assert.equal(groupedCaret("12,.345", "12.345", 4), 3);
  // A zero already there: "1234.|0" regroups to "1,234.|0".
  assert.equal(groupedCaret("1234.0", "1,234.0", 5), 6);
  // Deleting a comma leaves the caret before the comma that comes back.
  assert.equal(groupedCaret("1234,567", "1,234,567", 1), 1);
  // A whole-number field drops the dot, so only digits count.
  assert.equal(groupedCaret("1,2.34", "1,234", 4), 3);
  assert.equal(groupedCaret("-", "-", 1), 1);
});
