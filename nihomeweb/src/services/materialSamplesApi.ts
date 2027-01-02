import type { ConstructionProjectPageParams } from "@/services/constructionProjectPage";
import api, { withIdempotencyKey } from "@/lib/api";

export type MaterialSampleStatus =
  "Draft" | "Submitted" | "Passed" | "PassedWithComments" | "Failed" | "Cancelled";
export type MaterialSampleRecipient = "Owner" | "Consultant";
export type MaterialSampleResult = "Passed" | "PassedWithComments" | "Failed";

export interface MaterialSampleLineInput {
  id?: string | null;
  materialCode: string | null;
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  note: string | null;
  contractStartDate: string | null;
  plannedSubmitDate: string | null;
  boqLineIds?: string[] | null;
}
export interface MaterialSampleDetails {
  lines: MaterialSampleLineInput[];
  sampleBuyerUserId?: number | null;
  sampleNeededOn?: string | null;
}
export interface MaterialSampleBuyerOption {
  id: number;
  name: string;
}
export interface MaterialSampleUpdate extends MaterialSampleDetails {
  rowVersion: string;
}
export interface MaterialSampleSubmit {
  rowVersion: string;
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  files: File[];
}
export interface MaterialSampleLineResult {
  roundLineId: string;
  result: MaterialSampleResult;
  comment: string;
  materialCode?: string;
}
export interface MaterialSampleResultInput {
  rowVersion: string;
  resultDate: string;
  results: MaterialSampleLineResult[];
  confirmation: File;
}
export interface MaterialSampleCancel {
  rowVersion: string;
  reason: string;
}
export interface MaterialSampleLineFields {
  id: number;
  lineNumber: number;
  materialCode: string | null;
  name: string;
  specification: string;
  brand: string;
  origin: string;
  supplier: string;
  usageLocation: string;
  note: string | null;
  contractStartDate: string | null;
  plannedSubmitDate: string | null;
}
export interface MaterialSampleLine extends MaterialSampleLineFields {
  passed: boolean;
  boqLines: MaterialSampleBoqLine[];
}
export interface MaterialSampleRoundLine extends MaterialSampleLineFields {
  boqItemCodes: string;
  result: MaterialSampleResult | null;
  resultComment: string | null;
}
export interface MaterialSampleRound {
  id: number;
  round: number;
  submittedDate: string;
  recipient: MaterialSampleRecipient;
  needByDate: string;
  result: MaterialSampleResult | null;
  resultDate: string | null;
  submittedByName: string;
  resultRecordedByName: string | null;
  resultRecordedAt: string | null;
  lines: MaterialSampleRoundLine[];
  files: MaterialSampleFile[];
  confirmation: MaterialSampleConfirmation | null;
}
export interface MaterialSample {
  id: number;
  operationalProjectId: number;
  number: number;
  code: string;
  summary: string;
  lineCount: number;
  needByDate: string | null;
  status: MaterialSampleStatus;
  lateDays: number;
  daysUntilReply: number | null;
  cancelReason: string | null;
  cancelledAt: string | null;
  createdByUserId: number;
  createdByName: string;
  createdAt: string;
  updatedAt: string;
  rowVersion: string;
  lines: MaterialSampleLine[];
  rounds: MaterialSampleRound[];
  sampleBuyerUserId?: number | null;
  sampleBuyerName?: string | null;
  sampleNeededOn?: string | null;
  sampleOverdue?: boolean;
}
export interface MaterialSampleSummary {
  id: number;
  code: string;
  summary: string;
  lineCount: number;
  passedCount: number | null;
  brand: string;
  origin: string;
  status: MaterialSampleStatus;
  needByDate: string | null;
  daysUntilReply: number | null;
  lateDays: number;
  recipient: MaterialSampleRecipient | null;
  resultDate: string | null;
  sampleOverdue?: boolean;
}
export interface MaterialSampleWarning {
  sampleId: number;
  code: string;
  status: MaterialSampleStatus;
  lineId: number;
  lineNumber: number;
  materialCode: string | null;
  name: string;
  latestResult: MaterialSampleResult | null;
}
export interface MaterialSampleBoqLine {
  projectBoqLineId: number;
  itemCode: string;
  description: string;
  unit: string;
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
    lineCount: number;
    passedCount: number | null;
    brand: string;
    origin: string;
    needByDate: string | null;
    resultDate: string | null;
    recipient: MaterialSampleRecipient | null;
    daysUntilReply: number | null;
    sampleOverdue?: boolean;
  };
}

export interface MaterialSampleBoqLineOption {
  id: number;
  itemCode: string;
  description: string;
  unit: string;
}
export interface MaterialSampleConfirmation {
  fileName: string;
  fileSize: number;
  contentType: string | null;
}
export interface MaterialSampleFile extends MaterialSampleConfirmation {
  id: number;
}
/** A file step is sent as multipart: the row version rides in the form beside the files. */
const form = (fields: Record<string, string>, files: Record<string, File[]>) => {
  const data = new FormData();
  for (const [key, value] of Object.entries(fields)) data.append(key, value);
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
  list: (
    projectId: number,
    params?: Pick<ConstructionProjectPageParams, "page" | "search" | "status">,
    signal?: AbortSignal,
  ) => api.get<MaterialSampleSummary[]>(base(projectId), { params, signal }),
  get: (projectId: number, id: number) => api.get<MaterialSample>(at(projectId, id)),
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
  buyers: (projectId: number, signal?: AbortSignal) =>
    api.get<MaterialSampleBuyerOption[]>(`${base(projectId)}/buyers`, { signal }),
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
    fields: Omit<MaterialSampleSubmit, "rowVersion" | "files">,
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
    fields: Pick<MaterialSampleResultInput, "results" | "resultDate">,
    confirmation: File,
    rowVersion: string,
    idempotencyKey: string,
  ) => {
    const data = form(
      { rowVersion, resultDate: fields.resultDate },
      { confirmation: [confirmation] },
    );
    fields.results.forEach(({ roundLineId, result, comment, materialCode }, index) => {
      const prefix = `results[${index}]`;
      data.append(`${prefix}.roundLineId`, roundLineId);
      data.append(`${prefix}.result`, result);
      data.append(`${prefix}.comment`, comment);
      if (materialCode) data.append(`${prefix}.materialCode`, materialCode);
    });
    return api.post<MaterialSample>(
      `${at(projectId, id)}/result`,
      data,
      withIdempotencyKey(idempotencyKey),
    );
  },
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
  slip: (projectId: number, id: number, roundId?: number) =>
    api.get<Blob>(`${at(projectId, id)}/slip`, {
      params: { roundId },
      responseType: "blob",
    }),
  file: (projectId: number, id: number, roundId: number, fileId: number) =>
    api.get<Blob>(`${at(projectId, id)}/rounds/${roundId}/files/${fileId}`, {
      responseType: "blob",
    }),
  confirmation: (projectId: number, id: number, roundId: number) =>
    api.get<Blob>(`${at(projectId, id)}/rounds/${roundId}/confirmation`, {
      responseType: "blob",
    }),
};
