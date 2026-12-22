import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/contentDate.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { formatContentDate, recentPostMonths } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("shows the dotted form date as dd/mm/yyyy", () => {
  assert.equal(formatContentDate("5.1.2026"), "05/01/2026");
  assert.equal(formatContentDate("15.12.2025"), "15/12/2025");
});

test("shows the Vietnamese month words as dd/mm/yyyy", () => {
  assert.equal(formatContentDate("15 Tháng Mười Hai 2025"), "15/12/2025");
  assert.equal(formatContentDate("08 Tháng Mười Một 2025"), "08/11/2025");
  assert.equal(formatContentDate("17 Tháng Tám 2024"), "17/08/2024");
});

test("reads month words stored with decomposed accents", () => {
  assert.equal(formatContentDate("15 Tha\u0301ng Mười Hai 2025".normalize("NFD")), "15/12/2025");
});

test("leaves text it does not know and empty values alone", () => {
  assert.equal(formatContentDate("Mùa xuân 2025"), "Mùa xuân 2025");
  assert.equal(formatContentDate(""), "");
});

test("dashboard groups legacy and form dates into the same month across years", () => {
  assert.deepEqual(
    recentPostMonths([
      { date: "1.1.2026" },
      { date: "15/12/2025" },
      { date: "08 Tháng Mười Hai 2025" },
      { date: "" },
      { date: "12/13/2025" },
      { date: "unpublished" },
    ]),
    [
      { month: "12/2025", count: 2 },
      { month: "01/2026", count: 1 },
    ],
  );
});

test("dashboard displays only the latest twelve populated months", () => {
  const months = recentPostMonths(
    Array.from({ length: 13 }, (_, i) => ({ date: `01.01.${2026 - i}` })),
  );
  assert.equal(months.length, 12);
  assert.equal(months[0].month, "01/2015");
  assert.equal(months[11].month, "01/2026");
});
