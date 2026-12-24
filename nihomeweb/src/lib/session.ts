import type { AuthResponse, authApi } from "@/services/authApi";

// The refresh token lives in an HttpOnly cookie the server sets. `refreshToken` appears here only
// for a session from before that change, until its first renewal.
export type Tokens = { accessToken: string; refreshToken?: string };

const ACCESS_TOKEN_KEY = "nicon_access_token";
const REFRESH_TOKEN_KEY = "nicon_refresh_token";
// Set on sign-out, so a kept server cookie cannot silently sign the person back in.
const SIGNED_OUT_KEY = "nicon_signed_out";

function setCookie(name: string, value: string, expires: string) {
  const secure = location.protocol === "https:" ? "; Secure" : "";
  document.cookie = `${name}=${encodeURIComponent(value)}; expires=${expires}; path=/; SameSite=Strict${secure}`;
}

export function persistTokens(auth: AuthResponse) {
  setCookie(ACCESS_TOKEN_KEY, auth.accessToken, new Date(auth.refreshTokenExpiresAt).toUTCString());
  setCookie(REFRESH_TOKEN_KEY, "", new Date(0).toUTCString());
  localStorage.removeItem(SIGNED_OUT_KEY);
}

export function clearTokens() {
  const expired = new Date(0).toUTCString();
  setCookie(ACCESS_TOKEN_KEY, "", expired);
  setCookie(REFRESH_TOKEN_KEY, "", expired);
  localStorage.setItem(SIGNED_OUT_KEY, "1");
}

export function loadTokens(): Tokens | null {
  const cookies = document.cookie;
  const read = (name: string) => {
    const match = cookies.match(new RegExp(`(?:^|; *)${name}=([^;]*)`));
    try {
      return match && decodeURIComponent(match[1]);
    } catch {
      return null;
    }
  };
  const accessToken = read(ACCESS_TOKEN_KEY);
  if (!accessToken) return null;
  const refreshToken = read(REFRESH_TOKEN_KEY);
  return refreshToken ? { accessToken, refreshToken } : { accessToken };
}

/** True when this browser may still hold a server cookie worth trying. */
export const canRestoreSession = () => !loadTokens() && !localStorage.getItem(SIGNED_OUT_KEY);

const withSessionLock = (run: () => Promise<void>): Promise<void> => {
  const locks = navigator.locks;
  return locks ? locks.request<void>("nicon-session", run) : run();
};

let restoring: Promise<void> | undefined;

/** Signs back in from the server cookie alone, for a browser that dropped the access cookie. */
export function restoreSession(refresh: typeof authApi.refresh): Promise<void> {
  restoring ??= withSessionLock(async () => {
    if (!canRestoreSession()) return;
    try {
      const { data } = await refresh();
      if (canRestoreSession()) persistTokens(data);
    } catch {
      // No usable cookie, or the server is unreachable: the sign-in form is the answer.
    }
  }).finally(() => {
    restoring = undefined;
  });
  return restoring;
}

// Only detects an account switch. The server validates the JWT and grants access.
export function tokenUserId(token: string): number | null {
  try {
    const payload = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    return Number(JSON.parse(atob(payload)).uid) || null;
  } catch {
    return null;
  }
}

let pending: Promise<void> | undefined;

export function renewSession(sent: Tokens, refresh: typeof authApi.refresh): Promise<void> {
  if (pending) return pending;

  const stillCurrent = () => loadTokens()?.accessToken === sent.accessToken;
  const rotate = async () => {
    // A queued tab or a late 401 may already have a replacement.
    if (!stillCurrent()) return;
    try {
      const { data } = await refresh(sent.refreshToken);
      if (stillCurrent()) persistTokens(data);
    } catch (error) {
      // Never erase a newer login or a rotation by a browser without Web Locks.
      if (!stillCurrent()) return;
      const status = (error as { response?: { status: number } }).response?.status;
      if (status !== 400 && status !== 401 && status !== 403) throw error;
      clearTokens();
    }
    // Flush the browser's pending cookie writes before the next tab gets the lock.
    loadTokens();
  };

  pending = withSessionLock(rotate).finally(() => {
    pending = undefined;
  });
  return pending;
}
