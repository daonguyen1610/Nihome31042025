import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/leadActivity.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { leadActivityText } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);
const texts = {
  "leads.activity.converted": "Đã chuyển đổi thành khách hàng.",
  "leads.activity.convertedWithOpportunity": "Đã chuyển đổi thành khách hàng và cơ hội.",
  "leads.unconvert.done.UnlinkedOnly": "Đã hoàn tác liên kết.",
};
const t = (key) => texts[key] ?? key;

test("a convert line reads as a sentence and keeps the staff note", () => {
  assert.equal(
    leadActivityText("[Convert] customerId=7, opportunityId=8", t),
    texts["leads.activity.convertedWithOpportunity"],
  );
  assert.equal(
    leadActivityText("[Convert] customerId=7, opportunityId=8 — khách ký hôm nay", t),
    `${texts["leads.activity.convertedWithOpportunity"]} khách ký hôm nay`,
  );
  assert.equal(
    leadActivityText("[Convert] customerId=7, opportunityId=", t),
    texts["leads.activity.converted"],
  );
});

test("an undo line reads as a sentence; an unknown outcome and a plain note stay as written", () => {
  assert.equal(
    leadActivityText("[Unconvert] outcome=UnlinkedOnly", t),
    texts["leads.unconvert.done.UnlinkedOnly"],
  );
  assert.equal(leadActivityText("[Unconvert] outcome=Other", t), "[Unconvert] outcome=Other");
  assert.equal(leadActivityText("Gọi lần 2, hẹn thứ ba", t), "Gọi lần 2, hẹn thứ ba");
});
