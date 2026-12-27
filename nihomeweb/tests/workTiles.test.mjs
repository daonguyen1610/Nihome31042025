import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

async function compileModule(path) {
  const source = await readFile(new URL(path, import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
  });
  return outputText;
}

const dataUrl = (source) => "data:text/javascript;base64," + Buffer.from(source).toString("base64");
const permissionsUrl = dataUrl(await compileModule("../src/lib/adminPermissions.ts"));
const { ADMIN_PERMS } = await import(permissionsUrl);
const dashboard = (await compileModule("../src/components/admin/dashboard/workTiles.ts")).replace(
  "@/lib/adminPermissions",
  permissionsUrl,
);
const { visibleBlocks } = await import(dataUrl(dashboard));

test("work blocks expose only the tiles and panels granted by permission", () => {
  const base = ADMIN_PERMS.dashboard;
  assert.deepEqual(
    visibleBlocks(() => false),
    [],
  );
  assert.deepEqual(
    visibleBlocks((permission) => permission === base),
    [{ id: "approvals" }],
  );

  const cases = [
    [ADMIN_PERMS.workPackages, "attention", []],
    [
      ADMIN_PERMS.operationalProjects,
      "projects",
      ["dash.activeProjects", "dash.work.onHoldProjects"],
    ],
    [ADMIN_PERMS.contracts, "finance", ["dash.work.overdueCollections"]],
    [
      ADMIN_PERMS.financePayments,
      "finance",
      ["dash.work.readyPayments", "dash.work.approvedPayments"],
    ],
    [ADMIN_PERMS.quotes, "sales", ["dash.work.pendingQuotes", "quotes.status.SentToCustomer"]],
    [ADMIN_PERMS.opportunities, "sales", []],
    [
      ADMIN_PERMS.permits,
      "permits",
      ["dash.work.overduePermits", "dash.work.dueSoonPermits", "dash.work.expiringSoonPermits"],
    ],
    [ADMIN_PERMS.constructionTasks, "construction", ["dash.work.overdueTasks"]],
    [ADMIN_PERMS.constructionPunch, "construction", ["dash.work.overduePunch"]],
    [ADMIN_PERMS.constructionAcceptance, "acceptance", ["dash.work.overdueAcceptance"]],
    [ADMIN_PERMS.recruitment, "recruitment", ["openPositions", "totalApplications"]],
  ];

  for (const [grant, id, tiles] of cases) {
    const blocks = visibleBlocks((permission) => permission === base || permission === grant);
    assert.deepEqual(
      blocks.map((block) => block.id),
      ["approvals", id],
    );
    assert.deepEqual(
      (blocks[1].tiles ?? []).map((tile) => tile.labelKey ?? tile.id),
      tiles,
    );
    if (id === "sales") assert.equal(blocks[1].showPanel, grant === ADMIN_PERMS.opportunities);
  }
});
