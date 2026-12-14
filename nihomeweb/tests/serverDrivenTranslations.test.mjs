// The UI translates these server values with a template key, so a missing seed
// shows the raw key to the user.
import assert from "node:assert/strict";
import { readFileSync, readdirSync } from "node:fs";
import test from "node:test";

const backend = new URL("../../nihomebackend/", import.meta.url);
const read = (path) => readFileSync(new URL(path, backend), "utf8").replace(/^﻿/, "");

const seeded = new Set(
  readdirSync(new URL("Data/Seeds/i18n/", backend))
    .flatMap((file) => JSON.parse(read(`Data/Seeds/i18n/${file}`)))
    .filter((entry) => ["vi", "en", "zh", "ja"].every((lang) => entry[lang]))
    .map((entry) => entry.key),
);
const missing = (prefix, values) =>
  [...new Set(values)].filter((value) => !seeded.has(`${prefix}${value}`)).sort();

// The calls that name a deletion impact item.
const impactItemKey =
  /\b(?:Add|AddAsync|AddRaw|AddImpact|AddApprovalEmailsAsync)\(\s*(?:\w+,\s*)?"([a-z]\w*(?:\.\w+)+)"|\bKey\s*=\s*"([a-z]\w*(?:\.\w+)+)"|\bBuildDeletionImpact\([^;]*?"([a-z]\w*\.\w+)"/g;

test("every deletion impact item is translated", () => {
  const keys = readdirSync(new URL("Services/", backend), { recursive: true })
    .filter((file) => file.endsWith(".cs"))
    .map((file) => read(`Services/${file.replaceAll("\\", "/")}`))
    .filter((source) => source.includes("DeletionImpact"))
    .flatMap((source) =>
      [...source.matchAll(impactItemKey)].map((match) => match[1] ?? match[2] ?? match[3]),
    );

  assert.ok(keys.length > 100, "the pattern no longer finds the impact items");
  assert.deepEqual(missing("deletionImpact.item.", keys), []);
});

test("every project document source module is translated", () => {
  const [, body] = read("Models/ProjectDocument.cs").match(
    /enum ProjectDocumentSourceModule\s*\{([^}]*)\}/,
  );
  const modules = [...body.matchAll(/^\s*(\w+)\s*(?:=\s*\d+)?\s*,?/gm)].map((match) => match[1]);

  assert.ok(modules.includes("General"));
  assert.deepEqual(missing("operationalProjects.documents.sourceModule.", modules), []);
});
