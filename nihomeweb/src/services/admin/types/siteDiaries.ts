export type SiteDiaryStatus = "Draft" | "Submitted" | "Confirmed";

export interface SiteDiaryPhoto {
  id: number;
  fileName: string;
  caption?: string | null;
  constructionTaskId?: number | null;
  taskName?: string | null;
}

export interface SiteDiaryReport {
  start: string;
  end: string;
  confirmed: number;
  unconfirmed: number;
  missing: number;
  progress?: { planPercent?: number | null; actualPercent?: number | null } | null;
  days: Array<{
    date: string;
    status: "Missing" | "Unconfirmed" | "Confirmed";
    diary?: SiteDiaryResponse | null;
  }>;
}

export interface SiteDiaryResponse {
  photos?: SiteDiaryPhoto[];
  id: number;
  operationalProjectId: number;
  operationalProjectCode?: string | null;
  operationalProjectName?: string | null;
  /** The source design dossier, when the record came from one; it always belongs to the same Project. */
  designProjectId: number | null;
  designProjectCode?: string | null;
  designProjectName?: string | null;
  diaryDate: string;
  weatherCode: string;
  weatherLabel?: string | null;
  weatherNote?: string | null;
  headcountLabor: number;
  headcountEngineers: number;
  headcountSupervisors: number;
  headcountSubcontractors: number;
  headcountTotal: number;
  machinesSummary?: string | null;
  materialsReceived?: string | null;
  workPerformed: string;
  incidents?: string | null;
  note?: string | null;
  status: SiteDiaryStatus;
  submittedAt?: string | null;
  submittedByUserId?: number | null;
  createdByUserId?: number | null;
  submittedByName?: string | null;
  confirmedAt?: string | null;
  confirmedByUserId?: number | null;
  confirmedByName?: string | null;
  createdAt: string;
  updatedAt: string;
  archivedAt: string | null;
  archivedByName: string | null;
  archiveReason: string | null;
  restoreUntil: string | null;
}

export interface SiteDiaryListResponse {
  total: number;
  page: number;
  pageSize: number;
  items: SiteDiaryResponse[];
  statusCounts: Partial<Record<SiteDiaryStatus, number>>;
}

export interface SiteDiaryListParams {
  archived?: boolean;
  operationalProjectId?: number;
  designProjectId?: number;
  weatherCode?: string;
  status?: string;
  dateFrom?: string;
  dateTo?: string;
  search?: string;
  page?: number;
  pageSize?: number;
}

export interface CreateSiteDiaryRequest {
  operationalProjectId?: number | null;
  designProjectId?: number | null;
  diaryDate: string;
  weatherCode: string;
  weatherNote?: string | null;
  headcountLabor: number;
  headcountEngineers: number;
  headcountSupervisors: number;
  headcountSubcontractors: number;
  machinesSummary?: string | null;
  materialsReceived?: string | null;
  workPerformed: string;
  incidents?: string | null;
  note?: string | null;
}

export interface UpdateSiteDiaryRequest {
  diaryDate: string;
  weatherCode: string;
  weatherNote?: string | null;
  headcountLabor: number;
  headcountEngineers: number;
  headcountSupervisors: number;
  headcountSubcontractors: number;
  machinesSummary?: string | null;
  materialsReceived?: string | null;
  workPerformed: string;
  incidents?: string | null;
  note?: string | null;
}

export interface BulkArchiveSiteDiariesRequest {
  ids: number[];
  reason: string;
}

export interface SiteDiaryBulkArchiveFailure {
  id: number;
  message: string;
  code?: string | null;
}

export interface SiteDiaryBulkArchiveResponse {
  requested: number;
  archivedIds: number[];
  failures: SiteDiaryBulkArchiveFailure[];
}
