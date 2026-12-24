import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import test from "node:test";
import ts from "typescript";

const source = await readFile(new URL("../src/lib/session.ts", import.meta.url), "utf8");
const compiled = ts.transpileModule(source, {
  compilerOptions: { module: ts.ModuleKind.ES2022, target: ts.ScriptTarget.ES2022 },
}).outputText;
const { loadTokens, persistTokens, clearTokens, renewSession, restoreSession, canRestoreSession } =
  await import("data:text/javascript;base64," + Buffer.from(compiled).toString("base64"));

// The refresh token stays in the server cookie, so the browser only ever holds the access token.
const original = { accessToken: "a" };
const next = { accessToken: "b" };
const refreshTokenExpiresAt = "2032-03-10T12:34:56Z";
const data = { ...next, refreshToken: "server-only", refreshTokenExpiresAt };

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
    assert.equal(token, undefined);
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
      persistTokens(data);
      return run();
    },
  };
  await renewSession(original, assert.fail);
  assert.deepEqual(loadTokens(), next);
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

test("a dropped access cookie is restored only when the server left a session", async () => {
  cookies.clear(); // A visitor who never signed in sends nothing.
  assert.equal(canRestoreSession(), false);
  await restoreSession(assert.fail);

  cookies.set("nicon_session", "nicon_session=1; path=/"); // Safari removed only the script cookie.
  assert.equal(canRestoreSession(), true);
  await restoreSession(async (token) => {
    assert.equal(token, undefined);
    return { data };
  });
  assert.deepEqual(loadTokens(), next);
  assert.ok(![...cookies.values()].some((cookie) => cookie.includes("server-only")));
});

test("a sign-out or a refused server cookie is never tried again", async () => {
  cookies.set("nicon_session", "nicon_session=1; path=/");
  clearTokens();
  assert.equal(canRestoreSession(), false);

  cookies.set("nicon_session", "nicon_session=1; path=/");
  await restoreSession(async () => {
    throw { response: { status: 401 } };
  });
  assert.equal(canRestoreSession(), false);
  assert.equal(loadTokens(), null);
});

test("a session from before the server cookie sends its token once, then drops it", async () => {
  cookies.set("nicon_refresh_token", "nicon_refresh_token=old; path=/");
  await renewSession(loadTokens(), async (token) => {
    assert.equal(token, "old");
    return { data };
  });
  assert.deepEqual(loadTokens(), next);
});
