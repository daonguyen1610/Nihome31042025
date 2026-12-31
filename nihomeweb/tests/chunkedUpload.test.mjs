import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const compiled = ts.transpileModule(
  await readFile(new URL("../src/lib/chunkedUpload.ts", import.meta.url), "utf8"),
  { compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 } },
).outputText;
const { uploadInChunks, chunkedResumeKey, ChunkedUploadError } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const memoryStore = () => {
  const values = new Map();
  return {
    values,
    get: (key) => values.get(key) ?? null,
    set: (key, value) => values.set(key, value),
    remove: (key) => values.delete(key),
  };
};

/** A fake server: stores bytes in order, can drop a chunk's reply or forget a session. */
const fakeServer = ({ chunkSize = 4, failOnce = new Set(), existing = null } = {}) => {
  const sessions = new Map(existing ? [[existing.id, { received: existing.received }]] : []);
  const calls = [];
  let next = 1;
  return {
    calls,
    sessions,
    transport: {
      async start() {
        const id = `s${next++}`;
        sessions.set(id, { received: 0 });
        return { id, receivedBytes: 0, chunkSize };
      },
      async status(id) {
        const session = sessions.get(id);
        return session ? { receivedBytes: session.received, chunkSize } : null;
      },
      async put(id, offset, chunk) {
        calls.push(offset);
        const session = sessions.get(id);
        if (!session) return { kind: "gone" };
        if (failOnce.has(offset)) {
          failOnce.delete(offset);
          return { kind: "retry", error: new Error("network") };
        }
        if (offset !== session.received) return { kind: "resume", receivedBytes: session.received };
        session.received += chunk.size;
        return { kind: "stored", receivedBytes: session.received };
      },
    },
  };
};

const file = (size) => new Blob([new Uint8Array(size)]);
const noWait = async () => {};

test("a file is sent chunk by chunk and progress reaches its size", async () => {
  const server = fakeServer();
  const store = memoryStore();
  const progress = [];

  const id = await uploadInChunks({
    file: file(10),
    transport: server.transport,
    store,
    resumeKey: "k",
    onProgress: (sent) => progress.push(sent),
    wait: noWait,
  });

  assert.deepEqual(server.calls, [0, 4, 8]);
  assert.equal(server.sessions.get(id).received, 10);
  assert.deepEqual(progress, [0, 4, 8, 10]);
});

test("a dropped connection retries the same chunk instead of starting over", async () => {
  const server = fakeServer({ failOnce: new Set([4]) });
  const waits = [];

  await uploadInChunks({
    file: file(10),
    transport: server.transport,
    store: memoryStore(),
    resumeKey: "k",
    wait: async (ms) => waits.push(ms),
  });

  assert.deepEqual(server.calls, [0, 4, 4, 8]);
  assert.deepEqual(waits, [1000]);
});

test("after a reload the saved session continues from the server's offset", async () => {
  const server = fakeServer({ existing: { id: "saved", received: 8 } });
  const store = memoryStore();
  const key = chunkedResumeKey("contract:1:Attachment", {
    name: "a.pdf",
    size: 10,
    lastModified: 5,
  });
  store.set(key, "saved");

  const id = await uploadInChunks({
    file: file(10),
    transport: server.transport,
    store,
    resumeKey: key,
    wait: noWait,
  });

  assert.equal(id, "saved");
  assert.deepEqual(server.calls, [8]);
});

test("an expired saved session starts a new one", async () => {
  const server = fakeServer();
  const store = memoryStore();
  store.set("k", "expired");

  const id = await uploadInChunks({
    file: file(4),
    transport: server.transport,
    store,
    resumeKey: "k",
    wait: noWait,
  });

  assert.notEqual(id, "expired");
  assert.equal(store.get("k"), id);
});

test("repeated failures give up with a clear error after the retries", async () => {
  const server = fakeServer();
  server.transport.put = async () => ({ kind: "retry", error: new Error("offline") });

  await assert.rejects(
    uploadInChunks({
      file: file(4),
      transport: server.transport,
      store: memoryStore(),
      resumeKey: "k",
      retries: 2,
      wait: noWait,
    }),
    (error) => error instanceof ChunkedUploadError,
  );
});

test("cancel during a session lookup prevents starting a replacement", async () => {
  const controller = new AbortController();
  const store = memoryStore();
  store.set("k", "expired");
  const transport = {
    async status(id, signal) {
      assert.equal(id, "expired");
      assert.equal(signal, controller.signal);
      controller.abort();
      return null;
    },
    start: assert.fail,
  };
  await assert.rejects(
    uploadInChunks({ file: file(10), transport, store, resumeKey: "k", signal: controller.signal }),
    { name: "AbortError" },
  );
});

test("a cancelled upload stops before the next chunk", async () => {
  const server = fakeServer();
  const controller = new AbortController();
  const put = server.transport.put;
  server.transport.put = async (...args) => {
    const result = await put(...args);
    controller.abort();
    return result;
  };

  await assert.rejects(
    uploadInChunks({
      file: file(10),
      transport: server.transport,
      store: memoryStore(),
      resumeKey: "k",
      signal: controller.signal,
      wait: noWait,
    }),
    (error) => error.name === "AbortError",
  );
  assert.deepEqual(server.calls, [0]);
});

const { stageLargeFormFiles, CHUNKED_UPLOAD_THRESHOLD_BYTES, keepsStagedUploads } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

test("an upload form sends only its large files in chunks and names their sessions", async () => {
  const server = fakeServer({ chunkSize: CHUNKED_UPLOAD_THRESHOLD_BYTES });
  const big = new File([new Uint8Array(CHUNKED_UPLOAD_THRESHOLD_BYTES + 1)], "ban-ve.pdf");
  const small = new File([new Uint8Array(10)], "ghi-chu.pdf");
  const form = new FormData();
  form.append("category", "Drawings");
  form.append("files", small);
  form.append("files", big);
  const resumeKeys = [];
  const progress = [];

  const staged = await stageLargeFormFiles(form, {
    target: "/api/quotes/5/documents",
    transportFor: () => server.transport,
    store: memoryStore(),
    resumeKeys,
    onProgress: (sent) => progress.push(sent),
    wait: noWait,
  });

  assert.equal(staged.header, "files=s1");
  assert.equal(staged.stagedBytes, big.size);
  assert.deepEqual(
    [...staged.form.entries()].map(([field, value]) => [
      field,
      typeof value === "string" ? value : value.name,
    ]),
    [
      ["category", "Drawings"],
      ["files", "ghi-chu.pdf"],
    ],
  );
  assert.equal(resumeKeys.length, 1);
  assert.equal(progress.at(-1), big.size);
});

test("a form without large files is sent as it is", async () => {
  const form = new FormData();
  form.append("file", new File([new Uint8Array(10)], "a.pdf"));

  const staged = await stageLargeFormFiles(form, {
    target: "/api/customers/1/documents",
    transportFor: () => fakeServer().transport,
    store: memoryStore(),
    resumeKeys: [],
    wait: noWait,
  });

  assert.equal(staged, null);
});

test("the same large file twice in one form gets two sessions", async () => {
  const server = fakeServer({ chunkSize: CHUNKED_UPLOAD_THRESHOLD_BYTES });
  const big = new File([new Uint8Array(CHUNKED_UPLOAD_THRESHOLD_BYTES + 1)], "ban-ve.pdf");
  const form = new FormData();
  form.append("files", big);
  form.append("files", big);

  const staged = await stageLargeFormFiles(form, {
    target: "/api/rfqs/1/documents",
    transportFor: () => server.transport,
    store: memoryStore(),
    resumeKeys: [],
    wait: noWait,
  });

  assert.equal(staged.header, "files=s1,files=s2");
});

test("staged files are kept only after failures worth sending again", () => {
  // Network drop, expired sign-in, timeout, edit conflict, throttling, server error.
  for (const status of [undefined, 401, 408, 409, 429, 500, 503])
    assert.equal(keepsStagedUploads(status), true, String(status));
  // Refused for good: wrong type, no permission, gone, too large, invalid.
  for (const status of [400, 403, 404, 413, 415, 422])
    assert.equal(keepsStagedUploads(status), false, String(status));
});

test("an edited form does not reuse the sessions of its earlier send", async () => {
  // The server answers a consumed session with its stored reply, so new text needs a new one.
  const server = fakeServer({ chunkSize: CHUNKED_UPLOAD_THRESHOLD_BYTES });
  const big = new File([new Uint8Array(CHUNKED_UPLOAD_THRESHOLD_BYTES + 1)], "anh.jpg");
  const store = memoryStore();
  const send = async (result) => {
    const form = new FormData();
    form.append("result", result);
    form.append("files", big);
    const staged = await stageLargeFormFiles(form, {
      target: "/api/material-samples/1/result",
      transportFor: () => server.transport,
      store,
      resumeKeys: [],
      wait: noWait,
    });
    return staged.header;
  };

  const first = await send("Passed");
  assert.equal(await send("Passed"), first);
  assert.notEqual(await send("Failed"), first);
});

test("a new record version or a swapped attachment opens new sessions", async () => {
  const server = fakeServer({ chunkSize: CHUNKED_UPLOAD_THRESHOLD_BYTES });
  const big = new File([new Uint8Array(CHUNKED_UPLOAD_THRESHOLD_BYTES + 1)], "anh.jpg");
  const store = memoryStore();
  const send = async (attachment, rowVersion) => {
    const form = new FormData();
    form.append("rowVersion", rowVersion);
    form.append("files", big);
    form.append("files", new File(["x"], attachment, { lastModified: 1 }));
    const staged = await stageLargeFormFiles(form, {
      target: "/api/material-samples/1/result",
      transportFor: () => server.transport,
      store,
      resumeKeys: [],
      wait: noWait,
    });
    return staged.header;
  };

  const first = await send("a.pdf", "v1");
  assert.equal(await send("a.pdf", "v1"), first);
  const updated = await send("a.pdf", "v2");
  assert.notEqual(updated, first);
  assert.notEqual(await send("b.pdf", "v2"), updated);
});

test("a queued photo resumes only for the same account and operation", async () => {
  const server = fakeServer({ chunkSize: CHUNKED_UPLOAD_THRESHOLD_BYTES });
  const store = memoryStore();
  const send = async (userId, operationId) => {
    const form = new FormData();
    const bytes = new Uint8Array(CHUNKED_UPLOAD_THRESHOLD_BYTES + 1);
    form.append("file", new File([bytes], "private.png", { lastModified: 100 }));
    const staged = await stageLargeFormFiles(form, {
      target: "/api/punch-items/1/evidence",
      owner: { userId, operationId },
      transportFor: () => server.transport,
      store,
      resumeKeys: [],
    });
    return staged.header;
  };

  const first = await send(1, "a");
  assert.equal(await send(1, "a"), first);
  assert.notEqual(await send(2, "a"), first);
  assert.notEqual(await send(1, "b"), first);
  for (const key of store.values.keys()) assert.doesNotMatch(key, /private/);
});
