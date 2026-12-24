import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/session.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { loadTokens, persistTokens, clearTokens, renewSession } = await import(
  "data:text/javascript;base64," + Buffer.from(compiled).toString("base64")
);

const original = { accessToken: "a", refreshToken: "one+/" };
const next = { accessToken: "b", refreshToken: "two=" };
const refreshTokenExpiresAt = "2032-03-10T12:34:56Z";
const data = { ...next, refreshTokenExpiresAt };

const cookies = new Map();
globalThis.location = { protocol: "https:" };
globalThis.document = {
  get cookie() {
    return [...cookies.values()].map((cookie) => cookie.split(";")[0]).join("; ");
  },
  set cookie(cookie) {
    const [name, value] = cookie.split("=");
    if (value.startsWith(";")) cookies.delete(name);
    else cookies.set(name, cookie);
  },
};

test.beforeEach(() => {
  Object.defineProperty(globalThis, "navigator", { configurable: true, value: {} });
  persistTokens({ ...original, refreshTokenExpiresAt });
});

test("concurrent failures share one rotation even without Web Locks", async () => {
  let calls = 0;
  const refresh = async (token) => {
    calls++;
    assert.equal(token, original.refreshToken);
    return { data };
  };
  await Promise.all([renewSession(original, refresh), renewSession(original, refresh)]);
  await renewSession(original, refresh); // Late 401 from the original batch.
  assert.equal(calls, 1);
  assert.deepEqual(loadTokens(), next);
  for (const cookie of cookies.values()) {
    assert.ok(cookie.includes("expires=" + new Date(refreshTokenExpiresAt).toUTCString()));
    assert.ok(cookie.includes("SameSite=Strict; Secure"));
  }
});

test("a waiting tab re-reads cookies inside the lock before spending the token", async () => {
  navigator.locks = {
    async request(name, run) {
      assert.ok(name);
      persistTokens({ ...data, accessToken: original.accessToken });
      return run();
    },
  };
  await renewSession(original, assert.fail);
  assert.equal(loadTokens().refreshToken, next.refreshToken);
});

test("refused refresh clears both cookies", async () => {
  await renewSession(original, async () => {
    throw { response: { status: 401 } };
  });
  assert.equal(cookies.size, 0);
});

test("network and server failures preserve the session and allow another try", async () => {
  for (const error of [new Error("offline"), { response: { status: 503 } }]) {
    await assert.rejects(
      renewSession(original, async () => {
        throw error;
      }),
      (e) => e === error,
    );
    assert.deepEqual(loadTokens(), original);
  }
  await renewSession(original, async () => ({ data }));
  assert.deepEqual(loadTokens(), next);
});

test("a late result cannot restore a signed-out session or clear a newer login", async () => {
  await renewSession(original, async () => {
    clearTokens();
    return { data };
  });
  assert.equal(loadTokens(), null);
  persistTokens({ ...original, refreshTokenExpiresAt });
  await renewSession(original, async () => {
    persistTokens(data);
    throw { response: { status: 401 } };
  });
  assert.deepEqual(loadTokens(), next);
});
