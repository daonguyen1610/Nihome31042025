import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

async function compile(path) {
  const source = await readFile(new URL(path, import.meta.url), "utf8");
  return ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
  }).outputText;
}

const dataUrl = (source) => "data:text/javascript;base64," + Buffer.from(source).toString("base64");
const permsUrl = dataUrl(await compile("../src/lib/adminPermissions.ts"));
const { ADMIN_PERMS } = await import(permsUrl);
const navigation = await compile("../src/pages/admin/construction/bchNavigation.ts");
const { bchSections, bchTabs, activeBchTab, legacyBchRoutes, legacyBchHref } = await import(
  dataUrl(navigation.replace("@/lib/adminPermissions", permsUrl))
);

test("BCH sections and the available operations and quality tabs follow spec order", () => {
  assert.deepEqual(Object.keys(bchSections), [
    "operations",
    "schedule",
    "commercial",
    "quality",
    "safety",
  ]);
  assert.deepEqual(
    bchTabs("operations", () => true).map(({ value }) => value),
    ["organization", "rollingPlan", "diary", "resources", "payments"],
  );
  assert.deepEqual(
    bchTabs("safety", (code) => code === ADMIN_PERMS.constructionHse).map(({ value }) => value),
    ["safetyPlan", "hse"],
  );
  assert.deepEqual(
    bchTabs("quality", () => true).map(({ value }) => value),
    ["dossiers", "punchlist", "acceptance", "materialSamples", "siteSubmittals", "rfis"],
  );
});

test("each tab is accessible by its own view permission alone", () => {
  for (const [section, { tabs }] of Object.entries(bchSections)) {
    assert.deepEqual(
      bchTabs(section, () => false),
      [],
    );
    for (const { value, permission } of tabs) {
      const allowed = bchTabs(section, (code) => code === permission);
      assert.equal(activeBchTab(allowed, value), value);
      assert.equal(activeBchTab(allowed, "unknown"), allowed[0].value);
    }
  }
});

test("CM access hides only the duplicate BCH schedule tabs", () => {
  for (const cmPermission of [
    ADMIN_PERMS.constructionCmPreparation,
    ADMIN_PERMS.constructionTasksManage,
  ]) {
    const permissions = new Set([ADMIN_PERMS.constructionTasks, cmPermission]);
    assert.deepEqual(
      bchTabs("schedule", (code) => permissions.has(code)),
      [],
    );
    permissions.add(ADMIN_PERMS.scheduleExtensions);
    assert.equal(
      activeBchTab(
        bchTabs("schedule", (code) => permissions.has(code)),
        "plan",
      ),
      "scheduleExtensions",
    );
  }
});

test("record redirects replace only tab and retain repeated filters and the fragment", () => {
  for (const { path, tab } of [...legacyBchRoutes, { path: bchSections.safety.path, tab: "hse" }]) {
    assert.deepEqual(
      legacyBchHref(
        path,
        tab,
        "?tab=old&projectId=5&id=19&status=Open&status=Late&area=test",
        "#record",
      ),
      {
        pathname: path,
        search: `tab=${tab}&projectId=5&id=19&status=Open&status=Late&area=test`,
        hash: "#record",
      },
    );
  }
});
