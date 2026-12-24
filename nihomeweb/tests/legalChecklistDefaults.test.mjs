import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(
    new URL("../src/components/admin/legalChecklistDefaults.ts", import.meta.url),
    "utf8",
  ),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const {
  checklistChanges,
  matchTemplates,
  needsTemplate,
  permitLocked,
  suggestedTemplate,
  tickedByDefault,
} = await import(`data:text/javascript;base64,${Buffer.from(compiled).toString("base64")}`);

const template = {
  id: 77,
  status: "Published",
  priority: 0,
  items: [
    { permitTypeCode: "gpxd", isRequired: true },
    { permitTypeCode: "pccc", isRequired: false },
  ],
};
const newProject = { existingWorkPackageId: null, appliedTemplate: null, templates: [template] };
const legacyProject = { ...newProject, existingWorkPackageId: 9 };
const appliedProject = { ...legacyProject, appliedTemplate: template };
const permit = (code, requiresSetup = false) => ({ code, requiresSetup });

test("suggests the only template in force for a project without a legal dossier", () => {
  assert.equal(suggestedTemplate(newProject), template);
});

test("suggests nothing when there is no template or more than one", () => {
  assert.equal(suggestedTemplate({ ...newProject, templates: [] }), undefined);
  assert.equal(suggestedTemplate({ ...newProject, templates: [template, template] }), undefined);
});

test("matches by specificity before priority and disregards unmatched or unpublished templates", () => {
  const generic = { ...template, priority: 999 };
  const factory = { ...template, id: 78, projectTypeCode: "factory", priority: 100 };
  const small = { ...factory, id: 79, scaleBandCode: "small", priority: 0 };
  const preferred = { ...small, id: 80, priority: 10 };
  const draft = { ...preferred, id: 81, status: "Draft", priority: 999 };
  const retired = { ...preferred, id: 82, status: "Retired", priority: 999 };
  const candidates = [generic, factory, small, preferred, draft, retired];
  assert.deepEqual(matchTemplates(candidates, "factory", "small"), [preferred]);
  assert.deepEqual(matchTemplates(candidates, "factory", "large"), [factory]);
  assert.deepEqual(matchTemplates(candidates, "housing", "small"), [generic]);
  assert.deepEqual(matchTemplates(candidates), [generic]);
  assert.deepEqual(matchTemplates([factory]), []);
});

test("returns all highest-ranked ties and allows manually choosing another published template", () => {
  const factory = { ...template, id: 78, projectTypeCode: "factory" };
  const tied = { ...factory, id: 79 };
  const preview = { ...newProject, templates: [template, factory, tied] };
  const matches = matchTemplates(preview.templates, "factory");
  assert.deepEqual(matches, [factory, tied]);
  assert.equal(suggestedTemplate(preview, undefined, matches), undefined);
  assert.equal(suggestedTemplate(preview, template.id, matches), template);
  assert.equal(
    suggestedTemplate({ ...preview, existingWorkPackageId: 9 }, undefined, [factory]),
    undefined,
  );
});

test("reports newly selected outside permits and omitted active template permits", () => {
  const water = { code: "water", alreadyExists: false };
  const permitTypes = [
    { code: "gpxd", alreadyExists: true },
    { code: "pccc", alreadyExists: false },
    water,
    { code: "existing-outside", alreadyExists: true },
  ];
  const withInactive = {
    ...template,
    items: [...template.items, { permitTypeCode: "inactive", isRequired: false }],
  };
  assert.deepEqual(
    checklistChanges(permitTypes, new Set(["water", "existing-outside"]), withInactive, false),
    { added: [water], removed: [permitTypes[1]] },
  );
});

test("counts newly selected permits on extension, even if present in the applied snapshot", () => {
  const existing = { code: "gpxd", alreadyExists: true };
  const restored = { code: "pccc", alreadyExists: false };
  const omitted = { code: "water", alreadyExists: false };
  const active = [existing, restored, omitted];
  const selected = new Set(["gpxd", "pccc"]);
  assert.deepEqual(checklistChanges(active, selected, undefined, true), {
    added: [restored],
    removed: [],
  });
  assert.deepEqual(checklistChanges(active, selected, undefined, false), {
    added: [],
    removed: [],
  });
});

test("never preselects a template onto a checklist already in progress", () => {
  assert.equal(suggestedTemplate(legacyProject), undefined);
});

test("keeps the applied template even when a newer version is in force", () => {
  const newer = { ...template, id: 78 };
  assert.equal(suggestedTemplate({ ...appliedProject, templates: [newer] }), template);
});

test("ticks every template item on the first attach", () => {
  assert.equal(tickedByDefault(permit("gpxd"), template, false), true);
  assert.equal(tickedByDefault(permit("pccc"), template, false), true);
  assert.equal(tickedByDefault(permit("epa"), template, false), false);
});

test("does not add optional items to an existing checklist on a later attach", () => {
  assert.equal(tickedByDefault(permit("gpxd"), template, true), true);
  assert.equal(tickedByDefault(permit("pccc"), template, true), false);
});

test("ticks a legacy permit that still needs setup", () => {
  assert.equal(tickedByDefault(permit("pccc", true), undefined, true), true);
});

test("locks permits that need setup even when the template marks them optional", () => {
  const legacy = { ...permit("pccc", true), alreadyExists: true };
  assert.equal(permitLocked(legacy, false), true);
  assert.equal(permitLocked({ ...permit("pccc"), alreadyExists: false }, false), false);
});

test("only asks for a template when a new package needs one", () => {
  assert.equal(needsTemplate(newProject, undefined), true);
  assert.equal(needsTemplate(newProject, template), false);
  assert.equal(needsTemplate(legacyProject, undefined), false);
});

test("a package created during a conflict clears suggestions but keeps user choices", () => {
  const optional = permit("pccc");
  assert.equal(tickedByDefault(optional, suggestedTemplate(newProject), false), true);
  assert.equal(suggestedTemplate(legacyProject), undefined);
  assert.equal(suggestedTemplate(legacyProject, template.id), template);
  assert.equal(tickedByDefault(optional, suggestedTemplate(appliedProject), true), false);
  assert.equal(tickedByDefault({ ...optional, userTick: true }, undefined, true), true);
  assert.equal(tickedByDefault({ ...optional, userTick: false }, template, false), false);
  assert.equal(tickedByDefault({ ...permit("gpxd"), userTick: false }, template, true), true);
});
