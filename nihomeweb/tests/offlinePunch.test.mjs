import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/offline/queue.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { nextPhoto, failure, canAttach, targetOf, isPhoto, isSending } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("only matching JPEG and PNG signatures enter the photo queue", async () => {
  const jpg = new Uint8Array([255, 216, 255]);
  const png = new Uint8Array([137, 80, 78, 71, 13, 10, 26, 10]);
  assert.equal(await isPhoto(new File([jpg], "wall.JPEG")), true);
  assert.equal(await isPhoto(new File([png], "wall.png")), true);
  assert.equal(await isPhoto(new File([png], "wall.jpg")), false);
  assert.equal(await isPhoto(new File([jpg], "wall.mov")), false);
  assert.equal(await isPhoto(new File(["video"], "wall.png")), false);
});

test("only the owner's assigned photos send, in order within an item", () => {
  const first = { userId: 5, target: { id: 10 }, retryAt: 100 };
  const second = { ...first, retryAt: 0 };
  const other = { ...second, target: { id: 11 } };
  const queue = [
    { ...second, userId: 4 },
    { ...second, target: null },
    { ...second, issue: "offline.needsReview" },
    first,
    second,
    other,
  ];
  assert.equal(nextPhoto(queue, 5, 99), other);
  assert.equal(nextPhoto(queue, 5, 100), first);
  assert.equal(nextPhoto(queue, 7, 100), undefined);
});

test("the capture keeps its original cycle and excludes private item fields", () => {
  const item = {
    id: 1,
    punchCode: "P1",
    title: "Leak",
    reopenCount: 0,
    operationalProjectId: 2,
    status: "Fixed",
    assigneeName: "Private",
  };
  const target = targetOf(item);
  item.reopenCount++;
  assert.deepEqual(target, { id: 1, punchCode: "P1", title: "Leak", reopenCount: 0 });
  assert.equal(canAttach(item, 2), true);
  assert.equal(canAttach(item, 3), false);
  for (const status of ["Verified", "Cancelled"]) {
    assert.equal(canAttach({ ...item, status }, 2), false);
  }
  assert.equal(canAttach({ ...item, archivedAt: "2026-12-30" }, 2), false);
});

test("only an online photo with a live claim is sending", () => {
  const photo = { claim: "tab", retryAt: 100 };
  assert.equal(isSending(photo, true, 99), true);
  assert.equal(isSending(photo, false, 99), false);
  assert.equal(isSending(photo, true, 100), false);
  assert.equal(isSending({ retryAt: 100 }, true, 99), false);
});

test("a concurrent Punch change retries, a different cycle needs review", () => {
  const retry = failure(409, "PUNCH_CHANGED", 0, 100);
  assert.equal(retry.issue, undefined);
  assert.equal(retry.retryAt, 2100);
  assert.equal(failure(409, "PUNCH_CYCLE_CHANGED").issue, "punch.evidence.cycleChanged");
});

test("network retries respect throttling and permanent failures require action", () => {
  for (const status of [undefined, 408, 429, 503]) {
    assert.equal(failure(status, undefined, 0, 1000, "60").retryAt, 61000);
    assert.equal(failure(status, undefined, 40, 1000).retryAt, 301000);
  }
  const date = "Tue, 01 Jan 2030 00:00:00 GMT";
  assert.equal(failure(429, undefined, 0, 0, date).retryAt, Date.parse(date));
  assert.equal(failure(400, "UPLOAD_NOT_READY", 0, 0).retryAt, 2000);
  assert.equal(failure(401).issue, "offline.signIn");
  for (const status of [403, 404]) assert.equal(failure(status).issue, "offline.accessLost");
  assert.equal(failure(400, "PUNCH_CYCLE_CHANGED").issue, "punch.evidence.cycleChanged");
  assert.equal(failure(400, "PUNCH_LOCKED").issue, "offline.needsReview");
  assert.equal(failure(409).issue, "offline.needsReview");
  assert.equal(failure(413).issue, "punch.error.evidenceInvalid");
});
