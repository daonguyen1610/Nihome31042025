import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIdempotencyKey } from "@/lib/api";

export type MaterialSampleStatus =
  "Draft" | "Submitted" | "Passed" | "PassedWithComments" | "Failed" | "Cancelled";
export type MaterialSampleRecipient = "Owner" | "Consultant";
export type MaterialSampleResult = "Passed" | "PassedWithComments" | "Failed";

export interface MaterialSampleBoqLine {
  projectBoqLineId: number;
  itemCode: string;
  description: string;
  unit: string;
}

export interface MaterialSampleFile {
  id: number;
  fileName: string;
  fileSize: number;
  contentType: string | null;
}

export interface MaterialSampleRound {
  id: number;
  round: number;
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  boqItemCodes: string;
  result: MaterialSampleResult | null;
  resultDate: string | null;
  resultComment: string | null;
  submittedByName: string;
  resultRecordedByName: string | null;
  resultRecordedAt: string | null;
  files: MaterialSampleFile[];
  confirmation: { fileName: string; fileSize: number; contentType: string | null } | null;
}

export interface MaterialSample {
  id: number;
  operationalProjectId: number;
  number: number;
  code: string;
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  contractStartDate: string | null;
  plannedSubmitDate: string | null;
  needByDate: string | null;
  status: MaterialSampleStatus;
  lateDays: number;
  daysUntilReply?: number | null;
  cancelReason: string | null;
  cancelledAt: string | null;
  createdByUserId: number;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  boqLines: MaterialSampleBoqLine[];
  rounds: MaterialSampleRound[];
}

export type MaterialSampleCounts = Partial<Record<MaterialSampleStatus | "Late", number>>;

interface MaterialSampleRegisterRow {
  id: number;
  code: string;
  title: string;
  status: MaterialSampleStatus;
  projectId: number;
  projectCode: string;
  projectName: string;
  materialSample?: {
    brand: string;
    origin: string;
    needByDate: string | null;
    resultDate: string | null;
    recipient: MaterialSampleRecipient | null;
    daysUntilReply: number | null;
  };
}

export interface MaterialSampleBoqLineOption {
  id: number;
  itemCode: string;
  description: string;
  unit: string;
}

/** Shown on a material or resource request line whose BOQ item has a sample that is not approved yet. */
export interface MaterialSampleWarning {
  sampleId: number;
  code: string;
  name: string;
  status: MaterialSampleStatus;
}

export interface MaterialSampleDetails {
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  contractStartDate: string | null;
  plannedSubmitDate: string;
  boqLineIds: number[];
}

/** A file step is sent as multipart: the row version rides in the form beside the files. */
const form = (fields: Record<string, string>, files: Record<string, File[]>) => {
  const data = new FormData();
  for (const [key, value] of Object.entries(fields)) if (value) data.append(key, value);
  for (const [key, list] of Object.entries(files)) for (const file of list) data.append(key, file);
  return data;
};

const base = (projectId: number) =>
  `/operational-projects/${projectId}/construction/material-samples`;
const at = (projectId: number, id: number) => `${base(projectId)}/${id}`;

/**
 * A file step keeps its idempotency key across a retry of the same dialog, so a double click or a
 * dropped connection never records the answer twice.
 */
export const materialSamplesApi = {
  list: (projectId: number, params?: ConstructionProjectPageParams, signal?: AbortSignal) =>
    api.get<MaterialSample[]>(base(projectId), { params, signal }),
  register: (
    params: ConstructionProjectPageParams & { projectId: number | null },
    signal: AbortSignal,
  ) =>
    api.get<{
      items: MaterialSampleRegisterRow[];
      total: number;
      statusCounts?: MaterialSampleCounts;
    }>("/construction/registers/materialSamples", { params, signal }),
  exportRegister: (projectId: number, format: "xlsx" | "docx") =>
    api.get<Blob>(`${base(projectId)}/export`, { params: { format }, responseType: "blob" }),
  boqLines: (projectId: number) =>
    api.get<MaterialSampleBoqLineOption[]>(`${base(projectId)}/boq-lines`),
  create: (projectId: number, details: MaterialSampleDetails, idempotencyKey: string) =>
    api.post<MaterialSample>(base(projectId), details, withIdempotencyKey(idempotencyKey)),
  update: (
    projectId: number,
    id: number,
    details: MaterialSampleDetails,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.patch<MaterialSample>(
      at(projectId, id),
      { ...details, rowVersion },
      withIdempotencyKey(idempotencyKey),
    ),
  submit: (
    projectId: number,
    id: number,
    fields: {
      submittedDate: string;
      recipient: MaterialSampleRecipient;
      needByDate: string;
    },
    files: File[],
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<MaterialSample>(
      `${at(projectId, id)}/submit`,
      form({ ...fields, rowVersion }, { files }),
      withIdempotencyKey(idempotencyKey),
    ),
  recordResult: (
    projectId: number,
    id: number,
    fields: { result: MaterialSampleResult; resultDate: string; comment: string },
    confirmation: File,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<MaterialSample>(
      `${at(projectId, id)}/result`,
      form({ ...fields, rowVersion }, { confirmation: [confirmation] }),
      withIdempotencyKey(idempotencyKey),
    ),
  cancel: (
    projectId: number,
    id: number,
    reason: string,
    rowVersion: string,
    idempotencyKey: string,
  ) =>
    api.post<MaterialSample>(
      `${at(projectId, id)}/cancel`,
      { reason, rowVersion },
      withIdempotencyKey(idempotencyKey),
    ),
  file: (projectId: number, id: number, roundId: number, fileId: number) =>
    api.get<Blob>(`${at(projectId, id)}/rounds/${roundId}/files/${fileId}`, {
      responseType: "blob",
    }),
  confirmation: (projectId: number, id: number, roundId: number) =>
    api.get<Blob>(`${at(projectId, id)}/rounds/${roundId}/confirmation`, {
      responseType: "blob",
    }),
};
