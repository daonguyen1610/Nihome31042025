import assert from "node:assert/strict";
import { readFile, readdir } from "node:fs/promises";
import test from "node:test";

const backend = new URL("../../nihomebackend/", import.meta.url);
const read = (path) => readFile(new URL(path, backend), "utf8");
const sources = await Promise.all(
  ["Controllers/", "Services/"].map(async (folder) =>
    Promise.all(
      (await readdir(new URL(folder, backend)))
        .filter((name) => name.endsWith(".cs"))
        .map((name) => read(folder + name)),
    ),
  ),
);

test("every contract audit action has a history label in the app", async () => {
  const written = sources.flat().flatMap((source) =>
    [
      // Written directly, or handed to a shared action or audit method as `req, "contract.x"`
      // or `userId, "contract.x"`.
      ...source.matchAll(/(?:Action = |req, |userId, )"(contract\.[A-Za-z_.-]+)"/g),
    ].map((match) => match[1]),
  );
  // Built from a variable on the server, so listed here.
  written.push("contract.review-submit", "contract.review-approve", "contract.review-reject");
  written.push("finance.receipt.record", "finance.receipt.verify", "finance.receipt.reverse");
  const tab = await readFile(
    new URL("../src/pages/admin/contracts/ContractTimelineTab.tsx", import.meta.url),
    "utf8",
  );
  const seeds = await read("Data/Seeds/i18n/contracts.json");
  const missing = [...new Set(written)].filter((action) => {
    const key = tab.match(new RegExp(`"${action.replaceAll(".", "\\.")}": "([^"]+)"`))?.[1];
    return !key || !seeds.includes(`"${key}"`);
  });
  assert.deepEqual(missing, []);
});
