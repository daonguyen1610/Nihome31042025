import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import { runInNewContext } from "node:vm";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/offline/queue.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const queue = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);
const { nextPhoto, failure, canAttach, targetOf, isPhoto, isSending } = queue;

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
  assert.deepEqual(failure(409, "UPLOAD_TOO_MANY_SESSIONS", 0, 100), retry);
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

// Exercise the real request handlers. Only a browser can prove IndexedDB isolation and rollback.
function memoryDatabase() {
  const tables = { projects: new Map(), photos: new Map(), bytes: new Map() };
  function request(result) {
    const req = { result };
    queueMicrotask(() => req.onsuccess?.());
    return req;
  }
  function objectStore(name) {
    const table = tables[name];
    const put = (row, key = [row.userId, row.operationId ?? row.projectId]) =>
      table.set(String(key), structuredClone(row));
    return {
      put,
      add: put,
      count: () => request(table.size),
      get: (key) => request(structuredClone(table.get(String(key)))),
      getAll: (userId) =>
        request(structuredClone([...table.values()].filter((row) => row.userId === userId))),
      delete: (key) => table.delete(String(key)),
    };
  }
  const db = {
    close() {},
    transaction() {
      const tx = { objectStore, abort: () => tx.onabort() };
      setImmediate(() => tx.oncomplete());
      return tx;
    },
  };
  return { open: () => request(db) };
}

async function offlineModule(name, dependencies, navigator) {
  const source = await readFile(new URL(`../src/lib/offline/${name}.ts`, import.meta.url), "utf8");
  const { outputText } = ts.transpileModule(source, {
    compilerOptions: { module: ts.ModuleKind.CommonJS, target: ts.ScriptTarget.ES2022 },
  });
  const exports = {};
  runInNewContext(outputText, {
    exports,
    require: (id) => (id === "./queue" ? queue : dependencies[id]),
    navigator,
    window: { setTimeout, clearTimeout, setInterval, clearInterval },
    indexedDB: memoryDatabase(),
    IDBKeyRange: { bound: ([userId]) => userId },
    AbortController,
    EventTarget,
    Event,
    Blob,
    File,
  });
  return exports;
}

const photo = {
  operationId: "original",
  userId: 5,
  projectId: 2,
  target: { id: 10, reopenCount: 1 },
  name: "wall.jpg",
  attempts: 0,
  retryAt: 0,
};
const file = new File([new Uint8Array([255, 216, 255])], photo.name);

function photoStore(navigator = { onLine: true }) {
  let id = 0;
  return offlineModule(
    "store",
    {
      "@/lib/session": { loadTokens: () => ({ accessToken: "5" }), tokenUserId: Number },
      "@/lib/randomId": { randomId: () => String(++id) },
    },
    navigator,
  );
}

test("claim excludes another sender and replace rejects stale or active claims", async () => {
  const store = await photoStore();
  await store.save(photo, file);
  assert.equal(await store.claim(6, false), undefined);
  const claimed = await store.claim(5, false);
  assert.ok(claimed.claim);
  assert.equal(await store.claim(5, false), undefined);
  await assert.rejects(store.replace(claimed));
  const reclaimed = await store.claim(5, true);
  assert.notEqual(reclaimed.claim, claimed.claim);
  await assert.rejects(store.replace(claimed, undefined, "sync"));
  await store.replace(reclaimed, undefined, "sync");
  assert.equal((await store.pending(5)).rows.length, 0);
  assert.equal(await store.readFile(photo), undefined);
});

test("withdraw offline moves the bytes and prevents late upload completion", async () => {
  const navigator = { onLine: true };
  const store = await photoStore(navigator);
  await store.save(photo, file);
  const claimed = await store.claim(5, false);
  navigator.onLine = false;
  const withdrawn = { ...photo, operationId: "withdrawn", target: null };
  await store.replace(claimed, withdrawn);
  await assert.rejects(store.replace(claimed, undefined, "sync"));
  assert.equal(await store.readFile(photo), undefined);
  assert.deepEqual(await (await store.readFile(withdrawn)).arrayBuffer(), await file.arrayBuffer());
  assert.equal((await store.pending(5)).rows[0].target, null);
});

test("denyAccess drops only the affected project and retains its blocked photo", async () => {
  const store = await photoStore();
  for (const projectId of [2, 3]) await store.prepare({ userId: 5, projectId });
  await store.save(photo, file);
  await store.claim(5, false);
  await store.denyAccess(5, 2);
  assert.deepEqual(
    (await store.projects(5)).map((row) => row.projectId),
    [3],
  );
  const [blocked] = (await store.pending(5)).rows;
  assert.equal(blocked.issue, "offline.accessLost");
  assert.equal(blocked.claim, undefined);
  assert.equal(await store.claim(5, true), undefined);
  assert.equal((await store.readFile(blocked)).size, file.size);
});

async function photoSync(navigator, store, uploads) {
  const constructionApi = {
    listPunchItems: async (params, signal, timeout) => {
      assert.equal(timeout, 20_000);
      return { data: { items: [] } };
    },
    getPunchItem: async (id, signal, timeout) => {
      assert.equal(timeout, 20_000);
      return { data: { ...photo.target, operationalProjectId: photo.projectId } };
    },
    addPunchEvidence: async (...args) => {
      uploads.push(args);
      return { status: 204 };
    },
  };
  return offlineModule(
    "sync",
    {
      "./store": store,
      axios: { default: { isAxiosError: () => false } },
      "@/lib/chunkedUpload": { ChunkedUploadError: class extends Error {} },
      "@/lib/adminPermissions": {
        ADMIN_PERMS: { constructionPunch: "view", constructionPunchManage: "manage" },
      },
      "@/services/rbacApi": {
        rbacApi: { getMyPermissions: async () => ({ data: { permissions: ["view", "manage"] } }) },
      },
      "@/services/admin/constructionApi": { constructionApi },
    },
    navigator,
  );
}

test("project checks and offline preparation limit Punch list requests to 20 seconds", async () => {
  const navigator = { onLine: true };
  const store = await photoStore(navigator);
  const { checkProject, openItems } = await photoSync(navigator, store, []);
  assert.equal(await checkProject(photo.userId, photo.projectId), true);
  assert.equal((await openItems(photo.projectId)).length, 0);
});

test("storage failure sends the original file only when online and assigned", async () => {
  const navigator = { onLine: false, storage: { estimate: async () => ({ quota: 1 }) } };
  const store = await photoStore(navigator);
  const uploads = [];
  const { saveOrUpload } = await photoSync(navigator, store, uploads);
  let sending = 0;
  const save = (row) => saveOrUpload(row, file, () => sending++);
  assert.equal(await save(photo), "offline.storageFull");
  navigator.onLine = true;
  assert.equal(await save({ ...photo, target: null }), "offline.storageFull");
  assert.equal(sending, 0);
  assert.equal(await save(photo), undefined);
  assert.equal(sending, 1);
  assert.equal(uploads.length, 1);
  const [id, original, cycle, owner] = uploads[0];
  assert.equal(id, photo.target.id);
  assert.equal(original, file);
  assert.equal(cycle, photo.target.reopenCount);
  assert.equal(owner.userId, photo.userId);
  assert.equal(owner.operationId, photo.operationId);
  assert.equal((await store.pending(5)).rows.length, 0);
  delete navigator.storage;
  assert.equal(await save(photo), "queued");
  assert.equal(uploads.length, 1);
});

test("readFile returns undefined for a missing Blob and rethrows temporary errors", async (t) => {
  const store = await photoStore();
  await store.save(photo, file);
  let readError = new DOMException("Busy", "NotReadableError");
  t.mock.method(Blob.prototype, "arrayBuffer", async () => {
    throw readError;
  });
  await assert.rejects(store.readFile(photo), (error) => error === readError);
  readError = new DOMException("Gone", "NotFoundError");
  assert.equal(await store.readFile(photo), undefined);
});

test("a temporary IndexedDB read failure leaves the photo queued for retry", async () => {
  const navigator = { onLine: true };
  const store = await photoStore(navigator);
  await store.save(photo, file);
  let reads = 0;
  store.readFile = async () => {
    reads++;
    throw new Error("IndexedDB timed out");
  };
  const uploads = [];
  const { sync, stopSync } = await photoSync(navigator, store, uploads);
  const before = Date.now();
  await sync(5);
  stopSync();
  const [row] = (await store.pending(5)).rows;
  assert.equal(reads, 1);
  assert.equal(row.issue, undefined);
  assert.equal(row.claim, undefined);
  assert.ok(row.retryAt > before);
  assert.equal(uploads.length, 0);
});

test("unreadable stored bytes stop automatic retries", async () => {
  const navigator = { onLine: true };
  const store = await photoStore(navigator);
  await store.save(photo, new File(["broken"], photo.name));
  const uploads = [];
  const { sync } = await photoSync(navigator, store, uploads);
  await sync(5);
  assert.equal((await store.pending(5)).rows[0].issue, "offline.unreadablePhoto");
  assert.equal(await store.claim(5, false), undefined);
  assert.equal(uploads.length, 0);
});
