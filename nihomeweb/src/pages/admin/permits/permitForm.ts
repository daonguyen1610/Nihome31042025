import type {
  PermitChecklistItemResponse,
  PermitStatus,
  UpdatePermitChecklistItemRequest,
} from "@/services/adminApi";

export interface PermitForm {
  status: PermitStatus;
  issuingAgency: string;
  ownerUserId: number | null;
  targetDeadline: string;
  submittedAt: string;
  issuedAt: string;
  expiresAt: string;
  note: string;
  /** Only when the status moves to Bổ sung hồ sơ (QT-04 bước 4). */
  agencyRequest: string;
  needsRevision: "" | "yes" | "no";
  designDeadline: string;
  designerUserId: number | null;
}

const toDateInput = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

/** Local YYYY-MM-DD → UTC midnight, so the picked calendar date survives UTC+7. */
const toUtcMidnight = (yyyyMmDd: string) => `${yyyyMmDd}T00:00:00.000Z`;

export const formFrom = (row: PermitChecklistItemResponse): PermitForm => ({
  status: row.status,
  issuingAgency: row.issuingAgency ?? "",
  ownerUserId: row.ownerUserId ?? null,
  targetDeadline: toDateInput(row.targetDeadline),
  submittedAt: toDateInput(row.submittedAt),
  issuedAt: toDateInput(row.issuedAt),
  expiresAt: toDateInput(row.expiresAt),
  note: row.note ?? "",
  agencyRequest: "",
  needsRevision: "",
  designDeadline: "",
  designerUserId: null,
});

export const isReturning = (row: PermitChecklistItemResponse, form: PermitForm) =>
  row.status !== "NeedMoreDocs" && form.status === "NeedMoreDocs";

/** The first missing answer of the agency-return block, as a translation key. */
export const returnError = (form: PermitForm) => {
  if (!form.agencyRequest.trim()) return "permits.return.requestRequired";
  if (!form.needsRevision) return "permits.return.revisionRequired";
  if (form.needsRevision === "yes" && !form.designDeadline)
    return "permits.return.deadlineRequired";
  return null;
};

const DATE_PATCHES = [
  ["targetDeadline", "clearTargetDeadline"],
  ["submittedAt", "clearSubmittedAt"],
  ["issuedAt", "clearIssuedAt"],
  ["expiresAt", "clearExpiresAt"],
] as const;

/** Sends only what changed; `clear*` flags wipe a field the operator emptied. */
export const buildPatch = (
  row: PermitChecklistItemResponse,
  form: PermitForm,
): UpdatePermitChecklistItemRequest => {
  const patch: UpdatePermitChecklistItemRequest = { status: form.status };
  if (isReturning(row, form)) {
    patch.agencyRequest = form.agencyRequest.trim();
    patch.needsDrawingRevision = form.needsRevision === "yes";
    if (form.needsRevision === "yes") {
      patch.designDeadline = toUtcMidnight(form.designDeadline);
      patch.designerUserId = form.designerUserId;
    }
  }
  const agency = form.issuingAgency.trim();
  if (agency !== (row.issuingAgency ?? "")) {
    if (agency) patch.issuingAgency = agency;
    else patch.clearIssuingAgency = true;
  }
  if (form.ownerUserId !== (row.ownerUserId ?? null)) {
    if (form.ownerUserId == null) patch.clearOwner = true;
    else patch.ownerUserId = form.ownerUserId;
  }
  for (const [key, clearKey] of DATE_PATCHES) {
    if (form[key] === toDateInput(row[key])) continue;
    if (form[key]) patch[key] = toUtcMidnight(form[key]);
    else patch[clearKey] = true;
  }
  const note = form.note.trim();
  if (note !== (row.note ?? "")) {
    if (note) patch.note = note;
    else patch.clearNote = true;
  }
  return patch;
};

const SUBMISSION_STATUSES: PermitStatus[] = [
  "Submitted",
  "UnderReview",
  "NeedMoreDocs",
  "Issued",
  "Rejected",
  "Expired",
];
const SUBMITTED_REQUIRED: PermitStatus[] = ["Submitted", "UnderReview", "NeedMoreDocs", "Rejected"];

/** Which parts of the form matter for the chosen status, and what the server will still ask for. */
export const formSections = (row: PermitChecklistItemResponse, form: PermitForm) => {
  const missing: string[] = [];
  if (SUBMITTED_REQUIRED.includes(form.status)) {
    if (!form.submittedAt) missing.push("permits.field.submittedAt");
    if (!row.submittedFilePath) missing.push("permits.document.submittedPackage");
  }
  if (form.status === "Issued") {
    if (!form.issuedAt) missing.push("permits.field.issuedAt");
    if (!row.issuedFilePath) missing.push("permits.document.issuedPermit");
  }
  return {
    submission:
      SUBMISSION_STATUSES.includes(form.status) ||
      Boolean(form.submittedAt || row.submittedFilePath),
    issue:
      form.status === "Issued" ||
      form.status === "Expired" ||
      Boolean(form.issuedAt || form.expiresAt || row.issuedFilePath),
    missing,
    requiresSubmission: SUBMITTED_REQUIRED.includes(form.status),
    requiresIssue: form.status === "Issued",
  };
};
