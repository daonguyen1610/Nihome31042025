import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

// Strip the React/axios imports so the date helpers can run under node:test.
const source = (
  await readFile(new URL("../src/lib/displaySettings.ts", import.meta.url), "utf8")
).replace(/^import .*;\n/gm, "");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
globalThis.setActiveCurrency = () => {};
const displaySettingsModule =
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64");
const {
  applyDisplaySettings,
  convertToDisplayCurrency,
  dateTimeLocalToIso,
  daysUntil,
  toDate,
  formatDate,
  formatDateTime,
  DATE_2DIGIT,
  DATE_TIME_2DIGIT,
  getDisplaySettings,
  toDateTimeLocalValue,
} = await import(displaySettingsModule);

test("CSV filenames use the display date across UTC midnight", async (t) => {
  const csv = await readFile(new URL("../src/lib/exportCsv.ts", import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(
    csv.replace("@/lib/displaySettings", displaySettingsModule),
    { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
  );
  const { createCsvFilename } = await import(
    "data:text/javascript;base64," + Buffer.from(outputText).toString("base64")
  );
  t.mock.timers.enable({ apis: ["Date"], now: new Date("2026-03-01T18:00:00Z") });
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });

  assert.equal(createCsvFilename("Project report"), "project-report-2026-03-02.csv");
});

test("datetime-local values are interpreted in the configured zone, not the browser's", () => {
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
  assert.equal(dateTimeLocalToIso("2026-03-02T00:00"), "2026-03-01T17:00:00.000Z");
  assert.equal(toDateTimeLocalValue("2026-03-01T17:00:00.000Z"), "2026-03-02T00:00");
  applyDisplaySettings({ timeZoneId: "America/New_York", currency: "VND" });
  assert.equal(dateTimeLocalToIso("2026-07-01T09:30"), "2026-07-01T13:30:00.000Z");
  assert.equal(toDateTimeLocalValue("2026-07-01T13:30:00Z"), "2026-07-01T09:30");
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});

test("an offsetless UTC timestamp round-trips through a datetime-local input", () => {
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
  const local = toDateTimeLocalValue("2026-12-26T20:00:00");
  assert.equal(local, "2026-12-27T03:00");
  assert.equal(dateTimeLocalToIso(local), "2026-12-26T20:00:00.000Z");
  const original = "2026-12-26T20:00:42.1234567";
  assert.equal(dateTimeLocalToIso(toDateTimeLocalValue(original), original), `${original}Z`);
  assert.equal(dateTimeLocalToIso("2026-12-27T03:01", original), "2026-12-26T20:01:00.000Z");
});

test("an unusable configured zone falls back to the Vietnam default", () => {
  applyDisplaySettings({ timeZoneId: "Not/AZone", currency: "USD" });
  assert.equal(getDisplaySettings().timeZoneId, "Asia/Ho_Chi_Minh");
  assert.equal(dateTimeLocalToIso("2026-03-02T00:00"), "2026-03-01T17:00:00.000Z");
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});

test("field options replace the helper defaults; zone-only options keep them", () => {
  assert.equal(formatDate("2026-03-02", "en", { month: "short", timeZone: "UTC" }), "Mar");
  assert.equal(formatDate("2026-03-02", "en", { timeZone: "UTC" }), "3/2/2026");
  assert.equal(
    formatDate("2026-03-02", "en", { dateStyle: "medium", timeZone: "UTC" }),
    "Mar 2, 2026",
  );
});

test("bare midnight values stay on their calendar date behind UTC", () => {
  applyDisplaySettings({ timeZoneId: "America/New_York", currency: "VND" });
  assert.equal(formatDate("2026-03-02T00:00:00", "en"), "3/2/2026");
  assert.equal(formatDate("2026-03-02T00:00:00Z", "en"), "3/1/2026");
  assert.equal(formatDate("2026-03-02", "en"), "3/2/2026");
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});

test("bare end-of-day values from date pickers stay on their calendar date ahead of UTC", () => {
  // Quote validity and supplier price dates are saved as the chosen day at 23:59:59 UTC.
  assert.equal(formatDate("2026-11-20T23:59:59", "en"), "11/20/2026");
  assert.equal(formatDate("2026-11-20T23:59:59.999", "en"), "11/20/2026");
  // An instant with an explicit zone is still shown in the business time zone.
  assert.equal(formatDate("2026-11-20T23:59:59Z", "en"), "11/21/2026");
  assert.equal(formatDate("2026-11-20T18:30:00", "en"), "11/21/2026");
});

test("recorded amounts convert to the active currency and round to whole units", () => {
  applyDisplaySettings({
    timeZoneId: "Asia/Ho_Chi_Minh",
    currency: "USD",
    usdVndRate: 25_000,
  });
  assert.equal(convertToDisplayCurrency(2_500_000, "VND"), 100);
  assert.equal(convertToDisplayCurrency(2_512_500, "VND"), 101);
  assert.equal(convertToDisplayCurrency(100, "USD"), 100);
  assert.equal(convertToDisplayCurrency(2_500_000, null), 2_500_000);

  applyDisplaySettings({
    timeZoneId: "Asia/Ho_Chi_Minh",
    currency: "VND",
    usdVndRate: 25_000,
  });
  assert.equal(convertToDisplayCurrency(100, "USD"), 2_500_000);
  assert.equal(convertToDisplayCurrency(2_500_000, "VND"), 2_500_000);
});

test("an unusable exchange rate falls back to 25,000", () => {
  applyDisplaySettings({
    timeZoneId: "Asia/Ho_Chi_Minh",
    currency: "USD",
    usdVndRate: 0,
  });
  assert.equal(getDisplaySettings().usdVndRate, 25_000);
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});

test("invalid datetime-local text is rejected instead of silently shifted", () => {
  assert.equal(dateTimeLocalToIso(""), null);
  assert.equal(dateTimeLocalToIso("2026-03-02"), null);
  assert.equal(dateTimeLocalToIso("not a date"), null);
});

test("a deadline is an instant: it is formatted in the zone and overdue from its first minute", () => {
  assert.equal(formatDate(toDate("2026-11-20T23:59:59"), "en"), "11/21/2026");
  assert.equal(daysUntil(new Date(Date.now() - 60_000).toISOString()), -1);
  assert.equal(daysUntil(new Date(Date.now() + 60_000).toISOString()), 1);
});

test("a wall time skipped by daylight saving is refused, not moved (issue #846)", () => {
  applyDisplaySettings({ timeZoneId: "America/New_York", currency: "VND" });
  assert.equal(dateTimeLocalToIso("2026-03-08T02:30"), null);
  assert.equal(dateTimeLocalToIso("2026-03-08T01:30"), "2026-03-08T06:30:00.000Z");
  assert.equal(dateTimeLocalToIso("2026-03-08T03:30"), "2026-03-08T07:30:00.000Z");
  applyDisplaySettings({ timeZoneId: "Europe/Paris", currency: "VND" });
  assert.equal(dateTimeLocalToIso("2026-03-29T02:30"), null);
  assert.equal(dateTimeLocalToIso("2026-03-29T03:30"), "2026-03-29T01:30:00.000Z");
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});

test("a 00:00 UTC timestamp shown with its time uses the company zone (issue #846)", () => {
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
  const time = { hour: "2-digit", minute: "2-digit", hourCycle: "h23" };
  assert.equal(formatDateTime("2026-03-02T00:00:00", "vi", time), "07:00");
  assert.match(formatDateTime("2026-03-02T00:00:00", "vi", DATE_TIME_2DIGIT), /07:00/);
  applyDisplaySettings({ timeZoneId: "America/New_York", currency: "VND" });
  // A date field, shown as a date only, stays the calendar day in every zone.
  assert.equal(formatDate("2026-03-02T00:00:00", "en", DATE_2DIGIT), "03/02/2026");
  assert.equal(formatDate("2026-03-02", "en", DATE_2DIGIT), "03/02/2026");
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh", currency: "VND" });
});
