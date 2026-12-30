import { loadTokens, tokenUserId } from "@/lib/session";
import { randomId } from "@/lib/randomId";
import { isPhoto, isSending, nextPhoto, type Photo, type Project } from "./queue";

export const currentOwner = () => tokenUserId(loadTokens()?.accessToken ?? "");
export const changes = new EventTarget();
const channel = typeof BroadcastChannel === "function" ? new BroadcastChannel("punch") : null;
if (channel) channel.onmessage = () => changes.dispatchEvent(new Event("change"));

export function notifyTabs() {
  channel?.postMessage(null);
}

function changed() {
  changes.dispatchEvent(new Event("change"));
  notifyTabs();
}

function open() {
  return new Promise<IDBDatabase>((resolve, reject) => {
    const request = indexedDB.open("nicon-punch", 1);
    const unavailable = () => {
      window.clearTimeout(timer);
      request.onsuccess = () => request.result.close();
      reject(new Error());
    };
    const timer = window.setTimeout(unavailable, 5000);
    request.onupgradeneeded = () => {
      const db = request.result;
      db.createObjectStore("projects", { keyPath: ["userId", "projectId"] });
      db.createObjectStore("photos", { keyPath: ["userId", "operationId"] });
      db.createObjectStore("bytes");
    };
    request.onsuccess = () => {
      window.clearTimeout(timer);
      resolve(request.result);
    };
    request.onerror = () => {
      window.clearTimeout(timer);
      reject(request.error);
    };
    request.onblocked = unavailable;
  });
}

// Only a completed transaction means the device has both the work and the bytes.
async function transaction<T>(
  stores: string[],
  mode: IDBTransactionMode,
  run: (tx: IDBTransaction, finish: (result: T) => void) => void,
): Promise<T> {
  const db = await open();
  try {
    return await new Promise<T>((resolve, reject) => {
      const tx = db.transaction(stores, mode);
      let result: T;
      tx.oncomplete = () => resolve(result);
      tx.onabort = () => reject(tx.error);
      try {
        run(tx, (value) => (result = value));
      } catch (error) {
        tx.abort();
        reject(error);
      }
    });
  } finally {
    db.close();
  }
}

const range = (userId: number) => IDBKeyRange.bound([userId], [userId, []]);
const key = (photo: Photo) => [photo.userId, photo.operationId];

export function projects(userId: number) {
  return transaction<Project[]>(["projects"], "readonly", (tx, finish) => {
    const request = tx.objectStore("projects").getAll(range(userId));
    request.onsuccess = () => finish(request.result);
  });
}

export async function prepare(project: Project) {
  await transaction(["projects"], "readwrite", (tx) => {
    if (currentOwner() !== project.userId) throw new Error();
    tx.objectStore("projects").put(project);
  });
  changed();
}

export async function forgetProjects(userId: number) {
  await transaction(["projects"], "readwrite", (tx) => {
    tx.objectStore("projects").delete(range(userId));
  });
  changed();
}

export async function forgetOtherProjects(userId: number) {
  await transaction(["projects"], "readwrite", (tx) => {
    if (currentOwner() !== userId) return;
    const store = tx.objectStore("projects");
    const own = range(userId);
    store.delete(IDBKeyRange.upperBound(own.lower, true));
    store.delete(IDBKeyRange.lowerBound(own.upper, true));
  });
}

export async function denyAccess(userId: number, projectId?: number) {
  await transaction(["projects", "photos"], "readwrite", (tx) => {
    tx.objectStore("projects").delete(projectId ? [userId, projectId] : range(userId));
    const store = tx.objectStore("photos");
    const request = store.getAll(range(userId));
    request.onsuccess = () => {
      for (const row of request.result as Photo[]) {
        if (projectId && row.projectId !== projectId) continue;
        store.put({ ...row, claim: undefined, issue: "offline.accessLost" });
      }
    };
  });
  changed();
}

export function pending(userId: number) {
  return transaction<{ rows: Photo[]; other: boolean }>(["photos"], "readonly", (tx, finish) => {
    const store = tx.objectStore("photos");
    const total = store.count();
    const own = store.getAll(range(userId));
    own.onsuccess = () => {
      const rows: Photo[] = own.result;
      finish({
        rows: rows.sort((a, b) => a.created - b.created),
        other: total.result > rows.length,
      });
    };
  });
}

export async function save(photo: Photo, file: File) {
  const estimate = await navigator.storage?.estimate?.().catch(() => undefined);
  if (estimate?.quota && estimate.quota - (estimate.usage ?? 0) < file.size) throw new Error();
  await transaction(["photos", "bytes"], "readwrite", (tx) => {
    if (currentOwner() !== photo.userId) throw new Error();
    tx.objectStore("photos").add(photo);
    tx.objectStore("bytes").add(file.slice(), key(photo));
  });
  changed();
}

export async function readFile(photo: Photo) {
  const bytes = await transaction<unknown>(["bytes"], "readonly", (tx, finish) => {
    const request = tx.objectStore("bytes").get(key(photo));
    request.onsuccess = () => finish(request.result);
  });
  if (currentOwner() !== photo.userId) throw new Error();
  if (!(bytes instanceof Blob)) return undefined;
  const file = new File([bytes], photo.name, { type: photo.type, lastModified: photo.modified });
  const valid = await isPhoto(file).catch((error) => {
    if (error?.name === "NotFoundError") return false;
    throw error;
  });
  if (currentOwner() !== photo.userId) throw new Error();
  return valid ? file : undefined;
}

// A stale tab cannot remove or redirect a photo another tab has already claimed.
export async function replace(photo: Photo, next?: Photo, source: "user" | "sync" = "user") {
  await transaction(["photos", "bytes"], "readwrite", (tx) => {
    const store = tx.objectStore("photos");
    const request = store.get(key(photo));
    request.onsuccess = () => {
      const current: Photo = request.result;
      if (
        !current ||
        current.claim !== photo.claim ||
        (source === "user" && isSending(current, navigator.onLine, Date.now())) ||
        current.issue !== photo.issue ||
        current.attempts !== photo.attempts ||
        currentOwner() !== photo.userId
      )
        return tx.abort();
      if (!next || next.operationId !== photo.operationId) {
        store.delete(key(photo));
        const bytes = tx.objectStore("bytes");
        if (next) {
          const blob = bytes.get(key(photo));
          blob.onsuccess = () => {
            if (!blob.result) return tx.abort();
            bytes.add(blob.result, key(next));
          };
        }
        bytes.delete(key(photo));
      }
      if (next) store.put(next);
    };
  });
  changed();
}

export const leaseMs = 120_000;

export async function renewClaim(photo: Photo) {
  await transaction(["photos"], "readwrite", (tx) => {
    const store = tx.objectStore("photos");
    const request = store.get(key(photo));
    request.onsuccess = () => {
      if (
        request.result?.claim !== photo.claim ||
        !isSending(request.result, navigator.onLine, Date.now()) ||
        currentOwner() !== photo.userId
      )
        return tx.abort();
      store.put({ ...request.result, retryAt: Date.now() + leaseMs });
    };
  });
  changed();
}

export async function claim(userId: number, locked: boolean) {
  const photo = await transaction<Photo | undefined>(["photos"], "readwrite", (tx, finish) => {
    const store = tx.objectStore("photos");
    const request = store.getAll(range(userId));
    request.onsuccess = () => {
      const rows: Photo[] = request.result;
      if (!navigator.onLine || currentOwner() !== userId) return;
      const now = Date.now();
      for (const row of rows) {
        if (!row.claim) continue;
        if (!locked && isSending(row, navigator.onLine, now)) return;
        row.claim = undefined;
        row.retryAt = 0;
        store.put(row);
      }
      const row = nextPhoto(
        rows.sort((a, b) => a.created - b.created),
        userId,
        now,
      );
      if (!row) return;
      row.claim = randomId();
      row.retryAt = now + leaseMs;
      store.put(row);
      finish(row);
    };
  });
  if (photo) changed();
  return photo;
}
