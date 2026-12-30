import axios from "axios";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { ChunkedUploadError, photoResumeKey } from "@/lib/chunkedUpload";
import { queryClient } from "@/lib/queryClient";
import { forgetStagedUploads } from "@/lib/uploadStaging";
import { constructionApi } from "@/services/admin/constructionApi";
import { rbacApi } from "@/services/rbacApi";
import { canAttach, failure, targetOf, type Photo, type Target } from "./queue";
import {
  changes,
  claim,
  currentOwner,
  denyAccess,
  leaseMs,
  pending,
  projects,
  readFile,
  renewClaim,
  replace,
  save,
} from "./store";

const photoPermissions = [ADMIN_PERMS.constructionPunch, ADMIN_PERMS.constructionPunchManage];
const checkTimeout = 20_000;

export async function permitted(userId: number, signal?: AbortSignal) {
  try {
    const { data } = await rbacApi.getMyPermissions(signal, checkTimeout);
    const granted = photoPermissions.every((code) => data.permissions.includes(code));
    if (granted) return currentOwner() === userId;
  } catch (error) {
    if (!axios.isAxiosError(error) || error.response?.status !== 403) throw error;
  }
  await denyAccess(userId);
  return false;
}

export async function checkProject(userId: number, projectId: number, signal?: AbortSignal) {
  try {
    await constructionApi.listPunchItems(
      { operationalProjectId: projectId, pageSize: 1 },
      signal,
      checkTimeout,
    );
    return currentOwner() === userId;
  } catch (error) {
    if (!axios.isAxiosError(error) || ![403, 404].includes(error.response?.status)) throw error;
    await denyAccess(userId, projectId);
    return false;
  }
}

export async function reviewAccess(userId: number) {
  const saved = await projects(userId);
  const { rows } = await pending(userId);
  const ids = new Set([...saved, ...rows].map((entry) => entry.projectId));
  if (!ids.size || !(await permitted(userId))) return;
  for (const projectId of ids) {
    if (currentOwner() !== userId) return;
    await checkProject(userId, projectId);
  }
}

export async function openItems(projectId: number, signal?: AbortSignal) {
  const items: Target[] = [];
  for (let page = 1; ; page++) {
    const { data } = await constructionApi.listPunchItems(
      { operationalProjectId: projectId, openOnly: true, page, pageSize: 200 },
      signal,
      checkTimeout,
    );
    items.push(...data.items.filter((item) => canAttach(item, projectId)).map(targetOf));
    if (!data.items.length || page * data.pageSize >= data.total) return items;
  }
}

export async function saveOrUpload(photo: Photo, file: File, onDirect: () => void) {
  try {
    await save(photo, file);
    return "queued";
  } catch {
    if (!navigator.onLine || !photo.target) return "offline.storageFull";
    onDirect();
    return uploadPhoto(photo, new AbortController().signal, file);
  }
}

async function uploadPhoto(photo: Photo, signal: AbortSignal, directFile?: File) {
  const { target, projectId } = photo;
  if (!(await permitted(photo.userId, signal))) return "offline.accessLost";
  try {
    const { data: item } = await constructionApi.getPunchItem(target.id, signal, checkTimeout);
    if (!canAttach(item, projectId)) return "offline.needsReview";
    if (item.reopenCount !== target.reopenCount) return "punch.evidence.cycleChanged";
    const file = directFile ?? (await readFile(photo));
    if (!file) return "offline.unreadablePhoto";
    const owner = { userId: photo.userId, operationId: photo.operationId };
    const response = await constructionApi.addPunchEvidence(
      target.id,
      file,
      target.reopenCount,
      owner,
      signal,
    );
    if (response.status !== 204) return "offline.needsReview";
  } catch (error) {
    if (!axios.isAxiosError(error) || error.response?.status !== 404) throw error;
    // A missing item and an inaccessible project both return 404.
    if (!(await checkProject(photo.userId, projectId, signal))) return "offline.accessLost";
    return "offline.needsReview";
  }
}

let running: { userId: number; controller: AbortController; done: Promise<void> } | undefined;
let timer: number;

export function stopSync() {
  window.clearTimeout(timer);
  running?.controller.abort();
  running = undefined;
}

async function send(photo: Photo, controller: AbortController) {
  const { userId, target } = photo;
  const heartbeat = window.setInterval(() => {
    void renewClaim(photo).catch(() => controller.abort());
  }, leaseMs / 3);
  let outcome: Pick<Photo, "issue" | "retryAt"> | undefined;
  try {
    const issue = await uploadPhoto(photo, controller.signal);
    if (issue) outcome = { issue, retryAt: 0 };
  } catch (cause) {
    const error = cause instanceof ChunkedUploadError ? cause.cause : cause;
    const response = axios.isAxiosError(error) ? error.response : undefined;
    outcome = failure(
      response?.status,
      response?.data?.code,
      photo.attempts,
      Date.now(),
      response?.headers["retry-after"],
    );
  } finally {
    window.clearInterval(heartbeat);
  }
  if (currentOwner() !== userId || controller.signal.aborted) return;
  if (outcome) {
    if (outcome.issue === "offline.accessLost") return denyAccess(userId, photo.projectId);
    await replace(
      photo,
      { ...photo, ...outcome, claim: undefined, attempts: photo.attempts + 1 },
      "sync",
    );
    if (outcome.issue === "offline.signIn") controller.abort();
  } else {
    await replace(photo, undefined, "sync");
    forgetStagedUploads([photoResumeKey(photo)]);
    void queryClient.invalidateQueries({ queryKey: ["punch-evidence", target.id] });
    changes.dispatchEvent(new CustomEvent("received", { detail: photo }));
  }
}

export function sync(userId: number) {
  if (!navigator.onLine || !userId || currentOwner() !== userId) return Promise.resolve();
  if (running?.userId === userId) return running.done;
  const controller = new AbortController();
  const drain = async () => {
    while (!controller.signal.aborted && navigator.onLine && currentOwner() === userId) {
      const photo = await claim(userId, Boolean(navigator.locks));
      if (!photo) break;
      await send(photo, controller);
    }
  };
  const work = navigator.locks ? navigator.locks.request(`punch-${userId}`, drain) : drain();
  const done = work
    .catch(() => changes.dispatchEvent(new Event("storageError")))
    .then(async () => {
      if (running?.controller !== controller) return;
      running = undefined;
      window.clearTimeout(timer);
      if (controller.signal.aborted || !navigator.onLine || currentOwner() !== userId) return;
      const queue = await pending(userId).catch(() => null);
      const rows = queue?.rows.filter((row) => row.target && !row.issue) ?? [];
      if (!rows.length) return;
      const next = Math.min(...rows.map((row) => row.retryAt));
      const delay = Math.max(1000, Math.min(300_000, next - Date.now()));
      timer = window.setTimeout(() => void sync(userId), delay);
    });
  running = { userId, controller, done };
  return done;
}
