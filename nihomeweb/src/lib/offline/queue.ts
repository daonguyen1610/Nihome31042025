import type { UploadOwner } from "../chunkedUpload";
import type { PunchItemResponse } from "../../services/admin/types/punchList";

export type Target = Pick<PunchItemResponse, "id" | "punchCode" | "title" | "reopenCount">;

export interface Project {
  userId: number;
  projectId: number;
  name: string;
  refreshed: number;
  timeZone: string;
  items: Target[];
}

export interface Photo extends UploadOwner {
  projectId: number;
  target: Target | null;
  name: string;
  type: string;
  modified: number;
  timeZone: string;
  created: number;
  attempts: number;
  retryAt: number;
  notBefore?: number;
  issue?: string;
  claim?: string;
}

export function targetOf({ id, punchCode, title, reopenCount }: Target): Target {
  return { id, punchCode, title, reopenCount };
}

export async function isPhoto(file: File) {
  const png = /\.png$/i.test(file.name);
  if (!png && !/\.jpe?g$/i.test(file.name)) return false;
  const signature = png ? [137, 80, 78, 71, 13, 10, 26, 10] : [255, 216, 255];
  const bytes = new Uint8Array(await file.slice(0, signature.length).arrayBuffer());
  return signature.every((byte, index) => byte === bytes[index]);
}

export function canAttach(item: PunchItemResponse, projectId: number) {
  return (
    item.operationalProjectId === projectId &&
    !item.archivedAt &&
    item.status !== "Verified" &&
    item.status !== "Cancelled"
  );
}

export function isSending(photo: Photo, online: boolean, now: number) {
  return online && Boolean(photo.claim) && photo.retryAt > now;
}

export function isBlocked(photo: Photo) {
  return photo.issue === "offline.accessLost" || photo.issue === "offline.signIn";
}

export function nextPhoto(rows: Photo[], userId: number, now: number) {
  const seen = new Set<number>();
  for (const row of rows) {
    if (row.userId !== userId || !row.target || row.issue) continue;
    if (seen.has(row.target.id)) continue;
    seen.add(row.target.id);
    if (row.retryAt <= now) return row;
  }
}

export function failure(
  status: number | undefined,
  code: string | undefined,
  attempts: number,
  now: number,
  retryAfter?: string,
): Pick<Photo, "issue" | "retryAt" | "notBefore"> {
  if (
    !status ||
    status === 408 ||
    (status === 409 && (code === "PUNCH_CHANGED" || code === "UPLOAD_TOO_MANY_SESSIONS")) ||
    status === 429 ||
    status >= 500 ||
    code === "UPLOAD_NOT_READY"
  ) {
    const delay = Math.min(300_000, 2000 * 2 ** attempts);
    const until = Number.isFinite(Number(retryAfter))
      ? now + Number(retryAfter) * 1000
      : Date.parse(retryAfter ?? "");
    return { retryAt: Math.max(now + delay, until || 0), notBefore: until || 0 };
  }
  if (status === 401) return { issue: "offline.signIn", retryAt: 0 };
  if (status === 403 || status === 404) return { issue: "offline.accessLost", retryAt: 0 };
  if (code === "PUNCH_CYCLE_CHANGED") return { issue: "punch.evidence.cycleChanged", retryAt: 0 };
  if (code === "PUNCH_EVIDENCE_INVALID" || status === 413)
    return { issue: "punch.error.evidenceInvalid", retryAt: 0 };
  return { issue: "offline.needsReview", retryAt: 0 };
}
