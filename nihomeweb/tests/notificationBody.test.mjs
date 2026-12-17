import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/notificationBody.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { notificationBodyText } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("the trailing open-link line is dropped in every language", () => {
  assert.equal(
    notificationBodyText(
      "Hạn hoàn thành: 20/12/2026. Mở nhóm việc: http://localhost/admin/work-packages/5",
    ),
    "Hạn hoàn thành: 20/12/2026.",
  );
  assert.equal(
    notificationBodyText("Due: 20/12. Open the work package: https://x.vn/a/5"),
    "Due: 20/12.",
  );
  assert.equal(notificationBodyText("截止：20/12。打开工作包：https://x.vn/a/5"), "截止：20/12。");
});

test("a body without a link is kept as it is", () => {
  const body = "Hạn hoàn thành: 20/12/2026. Người duyệt: Lan.";
  assert.equal(notificationBodyText(body), body);
});
