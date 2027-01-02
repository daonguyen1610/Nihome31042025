import { useNavigate } from "react-router-dom";
import { Tabs } from "@/components/ui/tabs";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { codedErrorMessage, getUiError, RFQ_FEW_QUOTES_ERRORS } from "@/lib/apiError";
import { purchasingTabHref, purchasingTabs } from "./procurementNavigation";
import { ProcurementRegister, ProcurementTabList } from "./ProcurementRegister";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useEffect, useRef, useState, type MouseEvent } from "react";
import { personOption } from "@/lib/people";
import { ChevronRight, MoveHorizontal, Search } from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import { isAxiosError } from "axios";
import { ListPanel, PageHeader } from "@/components/admin/ListLayout";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { ProcurementProjectBar } from "./ProcurementProjectBar";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { PersonChip } from "@/components/admin/PersonChip";
import { ResourceApprovalDialog } from "@/components/admin/ResourceApprovalDialog";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { extractApiError } from "@/lib/apiError";
import { adminApi, type OperationalProjectListItemResponse } from "@/services/adminApi";
import {
  rfqApi,
  saveRfqDownload,
  isUsableVendor,
  unusableVendorKey,
  type RfqBatchAwardDraft,
  type RfqDetail,
  type RfqFilter,
  type RfqHeader,
  type RfqReferences,
  type RfqSelectionDecision,
  type RfqSelectionPreview,
  type RfqStatus,
} from "@/services/rfqApi";
import {
  RfqBatchAwardForm,
  RfqBidForm,
  RfqDraftForm,
  RfqEvaluationForm,
  RfqField,
  RfqInviteWarning,
  rfqSelectClass,
} from "./RfqForms";
import {
  formatDate,
  formatDateTime,
  formatMoney,
  numberFormatter,
  todayIsoDate,
} from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

const statuses: RfqStatus[] = [
  "Draft",
  "Issued",
  "UnderEvaluation",
  "Awarded",
  "Closed",
  "Cancelled",
];
const STATUS_TONES: Record<RfqStatus, StatusTone> = {
  Draft: "neutral",
  Issued: "info",
  UnderEvaluation: "info",
  Awarded: "success",
  Closed: "neutral",
  Cancelled: "muted",
};
const emptyReferences: RfqReferences = { revisions: [], vendors: [], owners: [], documents: [] };

export default function RfqPage() {
  const [params] = useSearchParams();
  if (Number(params.get("projectId")) > 0) return <RfqProjectPage />;
  return (
    <AdminLayout>
      <ProcurementRegister group="rfqs" />
    </AdminLayout>
  );
}

function RfqProjectPage() {
  const navigate = useNavigate();
  const { has } = usePermissions();
  const canReadProjects = has(ADMIN_PERMS.operationalProjects);
  const uiError = useUiError();
  const { t } = useI18n();
  const [params, setParams] = useSearchParams();
  const projectId = Number(params.get("projectId")) || 0;
  const rfqId = Number(params.get("rfqId")) || 0;
  // M-03: opened from a tender to ask supplier prices for that bid.
  const sourceTenderId = Number(params.get("sourceTenderId")) || 0;
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);
  useEffect(() => {
    if (!canReadProjects) return;
    let cancelled = false;
    setLoading(true);
    setError("");
    (async () => {
      const { data } = await adminApi.listOperationalProjects({ projectId, page: 1, pageSize: 1 });
      const rows = data.items;
      if (!cancelled) setProjects(rows);
    })()
      .catch((e) => {
        if (!cancelled) setError(uiError(e));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [canReadProjects, projectId, retry, uiError]);
  const project =
    projects.find((x) => x.id === projectId) ?? (!canReadProjects ? { id: projectId } : null);
  return (
    <AdminLayout>
      <div className="space-y-6">
        <PageHeader
          title={t("procurement.execution.title")}
          description={t("rfq.subtitle")}
          actions={
            <Button asChild variant="outline">
              <Link to={`/admin/procurement-control/rfqs?scope=${projectId}`}>
                {t("procurement.register.back")}
              </Link>
            </Button>
          }
        />
        <Tabs value="rfqs" onValueChange={(tab) => navigate(purchasingTabHref(tab, params))}>
          <ProcurementTabList tabs={purchasingTabs(has)} title={t("procurement.execution.title")} />
        </Tabs>
        {canReadProjects && loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setRetry((x) => x + 1)} />
        ) : (
          <>
            {canReadProjects && (
              <ProcurementProjectBar
                id="rfq-project"
                label={t("procurement.project.label")}
                placeholder={t("procurement.project.placeholder")}
                projects={projects}
                selectedProjectId={projectId || null}
                onChange={(value) => setParams(value ? { projectId: value } : {})}
                disabled={projects.length === 0}
              />
            )}
            {!projectId ? (
              <PageEmpty message={t("procurement.project.emptySelection")} />
            ) : !project ? (
              <PageError message={t("rfq.projectUnavailable")} />
            ) : (
              <RfqWorkspace
                key={projectId}
                project={project}
                rfqId={rfqId}
                sourceTenderId={sourceTenderId}
                onClearTender={() => setParams({ projectId: String(projectId) })}
                onSelect={(id) =>
                  setParams({
                    projectId: String(projectId),
                    ...(id ? { rfqId: String(id) } : {}),
                    ...(sourceTenderId ? { sourceTenderId: String(sourceTenderId) } : {}),
                  })
                }
              />
            )}
          </>
        )}
      </div>
    </AdminLayout>
  );
}

function RfqWorkspace({
  project,
  rfqId,
  sourceTenderId,
  onClearTender,
  onSelect,
}: {
  project: Pick<OperationalProjectListItemResponse, "id"> &
    Partial<OperationalProjectListItemResponse>;
  rfqId: number;
  /** When set, the list shows and new RFQs ask prices for this tender (M-03). */
  sourceTenderId: number;
  onClearTender: () => void;
  onSelect: (id: number) => void;
}) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  // Per-file limit for RFQ evidence from Settings, so the picker refuses what the server would.
  const rfqUploadLimitMb = useUploadLimit("rfqs");
  const { has } = usePermissions();
  const projectId = project.id;
  const mounted = useRef(false);
  const dialogTriggerNameRef = useRef<"create" | "edit" | "bid" | "evaluate" | "award" | null>(
    null,
  );
  const dialogClosedRef = useRef(true);
  useEffect(() => {
    mounted.current = true;
    return () => {
      mounted.current = false;
    };
  }, []);
  const mutable = project.status !== "Completed" && project.status !== "Cancelled";
  const canManage = has("proc.rfqs.manage") && mutable;
  const canExport = has("proc.rfqs.export");
  const [filter, setFilter] = useState<RfqFilter>({
    page: 1,
    pageSize: 20,
    sortBy: "updatedAt",
    sortDirection: "desc",
  });
  const [rows, setRows] = useState<RfqHeader[]>([]);
  const [total, setTotal] = useState(0);
  const [references, setReferences] = useState<RfqReferences>(emptyReferences);
  const [detail, setDetail] = useState<RfqDetail | null>(null);
  const activeCount = detail?.vendors.filter(isUsableVendor).length ?? 0;
  const hasStopped = detail != null && activeCount < detail.vendors.length;
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const tenderUnavailable =
    !loading &&
    !error &&
    sourceTenderId > 0 &&
    !references.tenders?.some((tender) => tender.id === sourceTenderId);
  const [actionError, setActionError] = useState("");
  const [success, setSuccess] = useState("");
  const [refresh, setRefresh] = useState(0);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [busy, setBusy] = useState(false);
  const [selectionPreview, setSelectionPreview] = useState<{
    draft: RfqBatchAwardDraft;
    route: RfqSelectionPreview;
  } | null>(null);
  const [approverIds, setApproverIds] = useState<Record<number, number>>({});
  const [decision, setDecision] = useState<RfqSelectionDecision | null>(null);
  const [decisionNote, setDecisionNote] = useState("");
  const decisionTrigger = useRef<HTMLButtonElement | null>(null);
  const selectionHeading = useRef<HTMLHeadingElement>(null);
  const recordHeading = useRef<HTMLHeadingElement>(null);
  const onBehalfOf = useOnBehalfDecisions();
  const selection = detail?.selection;
  // Events are newest first: a return stays on top of the record until the next submit.
  const lastSelectionEvent = detail?.events.find((event) => event.action.startsWith("selection-"));
  const returned =
    !selection &&
    detail?.header.status === "UnderEvaluation" &&
    lastSelectionEvent?.action === "selection-returned"
      ? lastSelectionEvent
      : null;
  const actingFor = selection?.canDecide ? onBehalfOf("RfqSelection", rfqId) : null;
  const [dialog, setDialog] = useState<"create" | "edit" | "bid" | "evaluate" | "award" | null>(
    null,
  );
  const [reason, setReason] = useState("");
  const [documentId, setDocumentId] = useState(0);
  const [uploadFiles, setUploadFiles] = useState<File[]>([]);
  const settledSearch = useDebouncedValue(filter.search);
  const filterCount = [
    filter.status,
    filter.ownerUserId,
    filter.dueFrom,
    filter.dueTo,
    filter.overdue,
  ].filter(Boolean).length;
  const scopedFilter = { ...filter, sourceTenderId: sourceTenderId || undefined };
  const filterJson = JSON.stringify({ ...scopedFilter, search: settledSearch });
  const quantity = numberFormatter({ maximumFractionDigits: 6 });
  const selectionMoney = numberFormatter({ maximumFractionDigits: 4 });
  const date = (value: string | null) => (value ? formatDateTime(value, lang) : "—");
  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError("");
    setDetail(null);
    const query = JSON.parse(filterJson) as RfqFilter;
    Promise.all([
      rfqApi.list(projectId, query),
      rfqApi.references(projectId),
      rfqId ? rfqApi.detail(projectId, rfqId) : Promise.resolve(null),
    ])
      .then(([list, refs, item]) => {
        if (cancelled) return;
        setRows(list.data.items);
        setTotal(list.data.total);
        setReferences(refs.data);
        setDetail(item?.data ?? null);
      })
      .catch((e) => {
        if (!cancelled) setError(uiError(e));
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [projectId, rfqId, filterJson, refresh, uiError]);
  useEffect(() => {
    setReason("");
    setDocumentId(0);
    setDialog(null);
    setSelectionPreview(null);
    setDecision(null);
    setActionError("");
  }, [rfqId]);
  useEffect(() => {
    if (dialog !== null || loading || !dialogClosedRef.current || !dialogTriggerNameRef.current)
      return;
    const frame = requestAnimationFrame(() => {
      const trigger = document.querySelector<HTMLButtonElement>(
        `[data-rfq-dialog-trigger="${dialogTriggerNameRef.current}"]`,
      );
      if (trigger) {
        trigger.focus();
        dialogTriggerNameRef.current = null;
      }
    });
    return () => cancelAnimationFrame(frame);
  }, [dialog, loading]);
  function changeFilter(value: Partial<RfqFilter>) {
    setFilter((previous) => ({ ...previous, ...value, page: 1 }));
  }
  function showSelectionError(error: unknown) {
    setActionError(uiError(error));
    if (!isAxiosError<{ code?: string; params?: { count?: number; required?: number } }>(error))
      return;
    const failure = error.response?.data;
    const needsJustification = failure?.code === RFQ_FEW_QUOTES_ERRORS.justificationRequired;
    if (!needsJustification && failure?.code !== RFQ_FEW_QUOTES_ERRORS.reasonNotAllowed) return;

    const { count, required } = failure?.params ?? {};
    if (typeof count !== "number" || typeof required !== "number") return;
    setDetail((current) =>
      current?.header.id === rfqId
        ? {
            ...current,
            minimumQuotedVendors: required,
            quotedVendorCount: needsJustification ? count : current.quotedVendorCount,
          }
        : current,
    );
    setSelectionPreview(null);
  }
  async function mutate(operation: () => Promise<{ data: RfqDetail }>, successKey = "rfq.saved") {
    if (busy) return;
    setBusy(true);
    setActionError("");
    setSuccess("");
    try {
      const result = await operation();
      if (!mounted.current) return;
      setDetail(result.data);
      setDialog(null);
      setSelectionPreview(null);
      setDecision(null);
      setReason("");
      setDocumentId(0);
      setSuccess(t(successKey));
      onSelect(result.data.header.id);
      setRefresh((x) => x + 1);
    } catch (e) {
      if (!mounted.current) return;
      if (selectionPreview) showSelectionError(e);
      else setActionError(uiError(e));
    } finally {
      if (mounted.current) setBusy(false);
    }
  }
  async function upload(files: File[]): Promise<File[]> {
    if (busy || files.length === 0) return files;
    setBusy(true);
    setActionError("");
    const failed: string[] = [];
    const failedFiles: File[] = [];
    try {
      for (const file of files) {
        try {
          await rfqApi.upload(projectId, file);
        } catch (e) {
          failedFiles.push(file);
          failed.push(`${file.name}: ${uiError(e)}`);
        }
      }
      const refs = (await rfqApi.references(projectId)).data;
      if (mounted.current) setReferences(refs);
    } catch (e) {
      if (mounted.current) setActionError(uiError(e));
    } finally {
      if (mounted.current) setBusy(false);
    }
    if (failed.length > 0 && mounted.current) setActionError(failed.join(" · "));
    return failedFiles;
  }
  async function openAward() {
    if (!detail || busy) return;
    dialogTriggerNameRef.current = "award";
    dialogClosedRef.current = false;
    setBusy(true);
    setActionError("");
    try {
      const fresh = (await rfqApi.detail(projectId, detail.header.id)).data;
      if (!mounted.current) return;
      setDetail(fresh);
      if (fresh.selection) {
        setActionError(t("rfq.error.selection.pending"));
      } else if (fresh.header.status === "UnderEvaluation") {
        setDialog("award");
      } else {
        setActionError(t("rfq.error.selection.notEvaluating"));
      }
    } catch (reason) {
      if (mounted.current) setActionError(uiError(reason));
    } finally {
      if (mounted.current) setBusy(false);
    }
  }
  async function previewSelection(draft: RfqBatchAwardDraft) {
    if (busy) return;
    setBusy(true);
    setActionError("");
    try {
      const { data: route } = await rfqApi.previewSelection(projectId, rfqId, draft);
      if (!mounted.current) return;
      setApproverIds({});
      setSelectionPreview({ draft, route });
    } catch (error) {
      if (mounted.current) showSelectionError(error);
    } finally {
      if (mounted.current) setBusy(false);
    }
  }

  function openDecision(value: RfqSelectionDecision, event: MouseEvent<HTMLButtonElement>) {
    decisionTrigger.current = event.currentTarget;
    setActionError("");
    setDecisionNote("");
    setDecision(value);
  }

  const selectionAction = selection?.checked ? "approve" : "check";
  const decisionAction =
    decision === "Withdraw" ? "withdraw" : decision === "Return" ? "return" : selectionAction;
  const reasonRequired = decision === "Return" || decision === "Withdraw";
  const selectionAmount = (amountVnd: number, limitVnd: number | null) =>
    t(limitVnd === null ? "rfq.selection.noLimit" : "rfq.selection.amountAndLimit", {
      amount: selectionMoney.format(amountVnd),
      limit: limitVnd === null ? "" : selectionMoney.format(limitVnd),
    });
  async function download(operation: () => Promise<{ data: Blob }>, filename: string) {
    setBusy(true);
    setActionError("");
    try {
      saveRfqDownload((await operation()).data, filename);
    } catch (e) {
      setActionError(uiError(e));
    } finally {
      setBusy(false);
    }
  }
  const transition = (action: string) => {
    if (!detail) return;
    if (action === "cancel" && reason.trim().length < 3) {
      setActionError(t("rfq.validation.reason"));
      return;
    }
    void mutate(() =>
      rfqApi.transition(
        projectId,
        detail.header.id,
        action,
        detail.header.rowVersion,
        reason.trim(),
      ),
    );
  };
  const statusBadge = (row: RfqHeader) => (
    <span className="flex flex-wrap gap-2">
      <StatusPill tone={STATUS_TONES[row.status]}>{t(`rfq.status.${row.status}`)}</StatusPill>
      {row.overdue && <StatusPill tone="late">{t("rfq.overdue")}</StatusPill>}
    </span>
  );
  const bidName = (bidId: number) => {
    const bid = detail?.bids.find((item) => item.id === bidId);
    const vendor = detail?.vendors.find((item) => item.id === bid?.vendorId);
    return bid && vendor ? `${vendor.name} · #${bid.revision}` : "—";
  };
  const openDialog = (
    event: MouseEvent<HTMLButtonElement>,
    value: "create" | "edit" | "bid" | "evaluate",
  ) => {
    dialogTriggerNameRef.current = value;
    dialogClosedRef.current = false;
    setActionError("");
    setDialog(value);
  };

  const recordTools = (
    <>
      <Button variant="outline" disabled={busy} onClick={() => setRefresh((x) => x + 1)}>
        {t("rfq.refresh")}
      </Button>
      {canExport && (
        <Button
          variant="outline"
          disabled={busy || loading || !!error}
          onClick={() =>
            void download(
              () =>
                rfqId
                  ? rfqApi.exportDetail(projectId, rfqId)
                  : rfqApi.exportList(projectId, scopedFilter),
              rfqId
                ? `${detail?.header.code}-comparison.json`
                : `rfqs-${project.code ?? projectId}.csv`,
            )
          }
        >
          {t("rfq.export")}
        </Button>
      )}
    </>
  );

  return (
    <div className="space-y-5">
      {detail && (
        <nav
          aria-label={t("rfq.context")}
          className="flex flex-wrap gap-2 text-sm text-muted-foreground [overflow-wrap:anywhere]"
        >
          {project.customerName && <span>{project.customerName}</span>}
          <ChevronRight aria-hidden className="h-4 w-4 shrink-0 self-center" />
          <Link to={`/admin/operational-projects/${projectId}`}>
            {[project.code, project.name].filter(Boolean).join(" · ") || t("rfq.title")}
          </Link>
          <ChevronRight aria-hidden className="h-4 w-4 shrink-0 self-center" />
          <span className="break-all">{detail.header.code}</span>
          {detail.contractId && (
            <>
              <ChevronRight aria-hidden className="h-4 w-4 shrink-0 self-center" />
              <Link to={`/admin/contracts/${detail.contractId}`}>{detail.contractNumber}</Link>
            </>
          )}
        </nav>
      )}
      {sourceTenderId && !rfqId ? (
        <div
          role="status"
          className="flex flex-wrap items-center gap-2 rounded-lg border border-info/30 bg-info-soft p-3 text-sm"
        >
          <span>{t(tenderUnavailable ? "rfq.tender.unavailable" : "rfq.tender.scoped")}</span>
          <Link className="font-medium underline" to={`/admin/tenders/${sourceTenderId}`}>
            {rows[0]?.sourceTenderCode ?? t("rfq.tender.open")}
          </Link>
          <ArchivedBadge archived={rows[0]?.sourceTenderArchived} />
          <Button size="sm" variant="ghost" onClick={onClearTender}>
            {t("rfq.tender.showAll")}
          </Button>
        </div>
      ) : null}
      {rfqId && detail?.header.sourceTenderId ? (
        <p className="text-sm text-muted-foreground">
          {t("rfq.tender.source")}:{" "}
          <Link className="underline" to={`/admin/tenders/${detail.header.sourceTenderId}`}>
            {detail.header.sourceTenderCode}
          </Link>{" "}
          <ArchivedBadge archived={detail.header.sourceTenderArchived} />
        </p>
      ) : null}
      {rfqId ? (
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" disabled={busy} onClick={() => onSelect(0)}>
            {t("rfq.back")}
          </Button>
          {recordTools}
        </div>
      ) : null}
      {success && (
        <p role="status" className="text-sm text-success-strong">
          {success}
        </p>
      )}
      {actionError && !dialog && !decision && <PageError message={actionError} />}
      {!rfqId ? (
        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("rfq.search")}
                maxLength={200}
                className="pl-9"
                placeholder={t("rfq.search")}
                value={filter.search ?? ""}
                onChange={(e) => changeFilter({ search: e.target.value })}
              />
            </div>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          tools={
            <div className="flex flex-wrap justify-end gap-2">
              {recordTools}
              {canManage && (
                <Button
                  data-rfq-dialog-trigger="create"
                  disabled={loading || !!error || busy || tenderUnavailable}
                  onClick={(event) => openDialog(event, "create")}
                >
                  {t("rfq.create")}
                </Button>
              )}
            </div>
          }
          onClear={
            filterCount > 0 || filter.search
              ? () =>
                  changeFilter({
                    search: "",
                    status: undefined,
                    ownerUserId: undefined,
                    dueFrom: undefined,
                    dueTo: undefined,
                    overdue: undefined,
                  })
              : undefined
          }
          filters={
            <>
              <RfqField label={t("rfq.field.status")}>
                <SearchableSelect
                  ariaLabel={t("rfq.field.status")}
                  value={filter.status ?? ""}
                  onChange={(value) => changeFilter({ status: value || undefined })}
                  options={[
                    { value: "", label: t("rfq.all") },
                    ...statuses.map((s) => ({ value: s, label: t(`rfq.status.${s}`) })),
                  ]}
                />
              </RfqField>
              <RfqField label={t("rfq.field.owner")}>
                <SearchableSelect
                  ariaLabel={t("rfq.field.owner")}
                  value={filter.ownerUserId ? String(filter.ownerUserId) : ""}
                  onChange={(value) => changeFilter({ ownerUserId: Number(value) || undefined })}
                  options={[
                    { value: "", label: t("rfq.all") },
                    ...references.owners.map((person) => personOption(person, t)),
                  ]}
                />
              </RfqField>
              <RfqField label={t("rfq.sort")}>
                <SearchableSelect
                  ariaLabel={t("rfq.sort")}
                  value={`${filter.sortBy}:${filter.sortDirection}`}
                  onChange={(value) => {
                    const [sortBy, sortDirection] = value.split(":");
                    if (sortBy && sortDirection) changeFilter({ sortBy, sortDirection });
                  }}
                  options={[
                    { value: "updatedAt:desc", label: t("rfq.sort.updated") },
                    { value: "dueAt:asc", label: t("rfq.sort.due") },
                    { value: "code:asc", label: t("rfq.sort.code") },
                  ]}
                />
              </RfqField>
              <RfqField label={t("rfq.dueFrom")}>
                <Input
                  type="date"
                  value={
                    filter.dueFrom
                      ? new Date(
                          Date.parse(filter.dueFrom) -
                            new Date(filter.dueFrom).getTimezoneOffset() * 60000,
                        )
                          .toISOString()
                          .slice(0, 10)
                      : ""
                  }
                  onChange={(e) =>
                    changeFilter({
                      dueFrom: e.target.value
                        ? new Date(`${e.target.value}T00:00:00`).toISOString()
                        : undefined,
                    })
                  }
                />
              </RfqField>
              <RfqField label={t("rfq.dueTo")}>
                <Input
                  type="date"
                  value={
                    filter.dueTo
                      ? new Date(
                          Date.parse(filter.dueTo) -
                            new Date(filter.dueTo).getTimezoneOffset() * 60000,
                        )
                          .toISOString()
                          .slice(0, 10)
                      : ""
                  }
                  onChange={(e) =>
                    changeFilter({
                      dueTo: e.target.value
                        ? new Date(`${e.target.value}T23:59:59.999`).toISOString()
                        : undefined,
                    })
                  }
                />
              </RfqField>
              <div className="flex items-end">
                <label className="flex h-11 items-center gap-2 text-sm font-medium">
                  <Checkbox
                    checked={filter.overdue ?? false}
                    onCheckedChange={(checked) => changeFilter({ overdue: checked === true })}
                  />
                  {t("rfq.overdue")}
                </label>
              </div>
            </>
          }
          footer={
            loading || error ? undefined : (
              <div className="flex flex-wrap items-center justify-between gap-3 text-sm">
                <span>
                  {t("rfq.totalRecords")}: {groupNumber(total)}
                </span>
                <div className="flex items-center gap-3">
                  <Button
                    variant="outline"
                    disabled={(filter.page ?? 1) === 1}
                    onClick={() => setFilter((x) => ({ ...x, page: (x.page ?? 1) - 1 }))}
                  >
                    {t("rfq.previous")}
                  </Button>
                  <span>
                    {groupNumber(filter.page)}/{groupNumber(Math.max(1, Math.ceil(total / 20)))}
                  </span>
                  <Button
                    variant="outline"
                    disabled={(filter.page ?? 1) * 20 >= total}
                    onClick={() => setFilter((x) => ({ ...x, page: (x.page ?? 1) + 1 }))}
                  >
                    {t("rfq.next")}
                  </Button>
                </div>
              </div>
            )
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={() => setRefresh((x) => x + 1)} />
          ) : (
            <RegisterTable
              label={t("rfq.title")}
              rows={rows}
              emptyMessage={t("rfq.empty")}
              columns={[
                {
                  header: t("rfq.field.title"),
                  className: "w-1/3",
                  cell: (row) => (
                    <RecordName
                      title={
                        <button
                          type="button"
                          className="text-left hover:text-info-strong hover:underline pointer-coarse:min-h-11"
                          onClick={() => onSelect(row.id)}
                        >
                          {row.title}
                        </button>
                      }
                      code={row.code}
                      meta={[
                        `${t("rfq.field.boq")} R${row.boqRevision}`,
                        `${t("rfq.field.updated")} ${date(row.updatedAt)}`,
                      ]}
                    />
                  ),
                },
                { header: t("rfq.field.status"), cell: statusBadge },
                {
                  header: t("rfq.field.owner"),
                  cell: (row) =>
                    row.ownerName ? <PersonChip name={row.ownerName} size="xs" /> : "—",
                },
                {
                  header: t("rfq.field.bids"),
                  cell: (row) => (
                    <span className="font-mono text-xs font-semibold tabular-nums">
                      {groupNumber(row.receivedCount)}/{groupNumber(row.invitedCount)}
                    </span>
                  ),
                },
                {
                  header: t("rfq.field.due"),
                  cell: (row) => (
                    <span className="font-mono text-xs tabular-nums">{date(row.dueAt)}</span>
                  ),
                },
                {
                  header: t("rfq.field.issued"),
                  cell: (row) => (
                    <span className="font-mono text-xs tabular-nums">{date(row.issuedAt)}</span>
                  ),
                },
              ]}
            />
          )}
        </ListPanel>
      ) : loading ? (
        <PageLoading />
      ) : error ? (
        <PageError message={error} onRetry={() => setRefresh((x) => x + 1)} />
      ) : (
        detail && (
          <>
            <div className="erp-surface min-w-0 divide-y divide-border/80 rounded-xl border border-border bg-card border-t-[3px] border-t-warning/50">
              <div className="space-y-2.5 p-5">
                <div className="flex flex-wrap items-center gap-2.5">
                  <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-semibold text-warning-strong">
                    {detail.header.code}
                  </span>
                  {statusBadge(detail.header)}
                </div>
                <h2
                  ref={recordHeading}
                  tabIndex={-1}
                  className="text-xl font-semibold tracking-tight text-foreground [overflow-wrap:anywhere]"
                >
                  {detail.header.title}
                </h2>
              </div>
              <div className="space-y-3 p-5 [&_button]:h-auto [&_button]:min-h-9 [&_button]:max-w-full [&_button]:whitespace-normal pointer-coarse:[&_button]:min-h-11">
                <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2 xl:grid-cols-5">
                  <div className="min-w-0 [overflow-wrap:anywhere]">
                    <dt className="text-xs text-muted-foreground">{t("rfq.field.owner")}</dt>
                    <dd className="mt-1 text-sm font-medium">
                      {detail.header.ownerName ? (
                        <PersonChip name={detail.header.ownerName} size="xs" />
                      ) : (
                        "—"
                      )}
                    </dd>
                  </div>
                  <div className="min-w-0 [overflow-wrap:anywhere]">
                    <dt className="text-xs text-muted-foreground">{t("rfq.field.boq")}</dt>
                    <dd className="mt-1 font-mono text-sm font-medium">
                      R{detail.header.boqRevision} · {detail.currency}
                    </dd>
                  </div>
                  <div className="min-w-0 [overflow-wrap:anywhere]">
                    <dt className="text-xs text-muted-foreground">{t("rfq.field.issued")}</dt>
                    <dd className="mt-1 font-mono text-sm font-medium tabular-nums">
                      {date(detail.header.issuedAt)}
                    </dd>
                  </div>
                  <div className="min-w-0 [overflow-wrap:anywhere]">
                    <dt className="text-xs text-muted-foreground">{t("rfq.field.due")}</dt>
                    <dd className="mt-1 font-mono text-sm font-medium tabular-nums">
                      {date(detail.header.dueAt)}
                    </dd>
                  </div>
                  <div className="min-w-0 [overflow-wrap:anywhere]">
                    <dt className="text-xs text-muted-foreground">{t("rfq.field.bids")}</dt>
                    <dd className="mt-1 font-mono text-sm font-medium tabular-nums text-foreground">
                      {groupNumber(detail.header.receivedCount)}/
                      {groupNumber(detail.header.invitedCount)}
                    </dd>
                    {["Draft", "Issued", "UnderEvaluation"].includes(detail.header.status) && (
                      <dd className="mt-1 text-sm text-muted-foreground tabular-nums">
                        {t("rfq.field.minimumQuotes", {
                          required: groupNumber(detail.minimumQuotedVendors),
                        })}
                      </dd>
                    )}
                    {detail.header.status === "Draft" && (
                      <dd className="mt-1 text-sm font-medium tabular-nums">
                        {t("rfq.draft.usableInvited", { count: groupNumber(activeCount) })}
                      </dd>
                    )}
                  </div>
                </dl>
                {detail.note && (
                  <p className="whitespace-pre-wrap text-sm [overflow-wrap:anywhere]">
                    {detail.note}
                  </p>
                )}
                {detail.header.status === "Draft" && (
                  <>
                    <RfqInviteWarning count={activeCount} required={detail.minimumQuotedVendors} />
                    {hasStopped && (
                      <p role="status" className="text-sm font-medium text-warning-strong">
                        {t("rfq.issue.unusableVendor")}
                      </p>
                    )}
                  </>
                )}
                {canManage && (
                  <div className="flex flex-wrap gap-2 empty:hidden">
                    {detail.header.status === "Draft" && (
                      <>
                        <Button
                          data-rfq-dialog-trigger="edit"
                          disabled={busy}
                          variant="outline"
                          onClick={(event) => openDialog(event, "edit")}
                        >
                          {t("rfq.edit")}
                        </Button>
                        <Button disabled={busy || hasStopped} onClick={() => transition("issue")}>
                          {t("rfq.issue")}
                        </Button>
                      </>
                    )}
                    {detail.header.status === "Issued" && (
                      <>
                        <Button
                          data-rfq-dialog-trigger="bid"
                          disabled={busy || Date.parse(detail.header.dueAt) < Date.now()}
                          onClick={(event) => openDialog(event, "bid")}
                        >
                          {t("rfq.submitBid")}
                        </Button>
                        <Button
                          variant="outline"
                          disabled={busy || !detail.bids.some((b) => b.isCurrent && !b.withdrawnAt)}
                          onClick={() => transition("evaluate")}
                        >
                          {t("rfq.evaluate")}
                        </Button>
                        <Button
                          variant="outline"
                          disabled={busy}
                          onClick={() =>
                            void mutate(() =>
                              rfqApi.resendInvitations(projectId, rfqId, detail.header.rowVersion),
                            )
                          }
                        >
                          {t("rfq.portal.resend")}
                        </Button>
                      </>
                    )}
                    {detail.header.status === "UnderEvaluation" && !selection && (
                      <Button
                        data-rfq-dialog-trigger="evaluate"
                        variant="outline"
                        disabled={busy}
                        onClick={(event) => openDialog(event, "evaluate")}
                      >
                        {t("rfq.scoring.action")}
                      </Button>
                    )}
                    {detail.header.status === "Awarded" && (
                      <Button disabled={busy} onClick={() => transition("close")}>
                        {t("rfq.close")}
                      </Button>
                    )}
                  </div>
                )}
                {canManage && detail.header.status === "UnderEvaluation" && !selection && (
                  <Button
                    data-rfq-dialog-trigger="award"
                    disabled={busy}
                    onClick={() => void openAward()}
                  >
                    {t("rfq.selection.prepare")}
                  </Button>
                )}
              </div>
            </div>
            {returned && (
              <section
                role="status"
                className="border-l-4 border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong [overflow-wrap:anywhere]"
              >
                <p className="font-medium">
                  {t("rfq.event.selection-returned")} · {returned.actor}
                </p>
                <p className="whitespace-pre-wrap">{returned.reason}</p>
              </section>
            )}
            {selection && (
              <section className="erp-surface min-w-0 space-y-3 p-4 [overflow-wrap:anywhere]">
                <h2 ref={selectionHeading} tabIndex={-1} className="font-semibold">
                  {t(`rfq.selection.waiting.${selectionAction}`)}
                </h2>
                <div className="flex flex-wrap items-center gap-2">
                  <PersonChip
                    name={selection.approverName}
                    className="[&>span:last-child]:whitespace-normal"
                  />
                  <OnBehalfBadge name={actingFor} />
                </div>
                <p className="font-mono text-sm">
                  {selectionAmount(selection.amountVnd, selection.limitVnd)}
                </p>
                {(selection.blockedCode || selection.advanceBlockedCode) && (
                  <p role="status" className="text-sm text-warning-strong">
                    {/* An approver cannot add the justification; returning the proposal is their step. */}
                    {selection.advanceBlockedCode === RFQ_FEW_QUOTES_ERRORS.justificationRequired
                      ? t("rfq.selection.returnForFewQuotes", selection.advanceBlockedParams)
                      : (codedErrorMessage(
                          {
                            code: selection.advanceBlockedCode ?? selection.blockedCode,
                            params: selection.advanceBlockedParams,
                          },
                          t,
                        ) ?? t("auth.err.unexpected"))}
                  </p>
                )}
                <div className="flex flex-wrap gap-2">
                  {selection.canDecide && (
                    <>
                      <Button
                        disabled={busy || !!selection.advanceBlockedCode}
                        onClick={(event) =>
                          openDecision(selection.checked ? "Approve" : "Check", event)
                        }
                      >
                        {t(`rfq.selection.action.${selectionAction}`)}
                      </Button>
                      <Button
                        variant="outline"
                        disabled={busy}
                        onClick={(event) => openDecision("Return", event)}
                      >
                        {t("rfq.selection.action.return")}
                      </Button>
                    </>
                  )}
                  {selection.canWithdraw && (
                    <Button
                      variant="outline"
                      disabled={busy}
                      onClick={(event) => openDecision("Withdraw", event)}
                    >
                      {t("rfq.selection.action.withdraw")}
                    </Button>
                  )}
                </div>
                <div className="space-y-2 text-sm">
                  <p>{t("rfq.selection.proposalReason", { reason: selection.reason })}</p>
                  {selection.overrideReason && (
                    <p>{t("rfq.selection.overrideReason", { reason: selection.overrideReason })}</p>
                  )}
                  {selection.fewQuotesReasonType && (
                    <p>
                      {t(`rfq.fewQuotes.type.${selection.fewQuotesReasonType}`)} ·{" "}
                      {selection.fewQuotesExplanation}
                    </p>
                  )}
                  {selection.evidence.map((file) => (
                    <Button
                      key={file.id}
                      variant="outline"
                      disabled={busy}
                      className="h-auto max-w-full whitespace-normal text-left"
                      onClick={() =>
                        void download(() => rfqApi.download(projectId, rfqId, file.id), file.name)
                      }
                    >
                      {file.name}
                    </Button>
                  ))}
                  <ul className="divide-y">
                    {selection.lines.map((item, index) => {
                      const line = detail.lines.find((line) => line.id === item.rfqLineId);
                      return (
                        <li key={index} className="space-y-1 py-2">
                          <p className="font-medium">
                            {line?.itemCode} · {line?.description}
                          </p>
                          <p>
                            {bidName(item.bidId)} ·{" "}
                            {t(item.contractType === "Supply" ? "rfq.supply" : "rfq.subcontract")} ·{" "}
                            {quantity.format(item.quantity)} {line?.unit}
                          </p>
                          {item.materialRequests.map((mr, mrIndex) => (
                            <p key={mrIndex} className="text-muted-foreground">
                              {mr.materialRequestCode} · {quantity.format(mr.quantity)} {line?.unit}
                            </p>
                          ))}
                        </li>
                      );
                    })}
                  </ul>
                </div>
              </section>
            )}
            <section className="space-y-3">
              <h2 className="text-base font-semibold flex items-center gap-2">
                {t("rfq.matrix")}
                <InfoTip>{t("rfq.matrixHelp")}</InfoTip>
              </h2>
              <p className="flex items-center gap-2 text-xs text-muted-foreground md:hidden">
                <MoveHorizontal className="h-4 w-4" />
                {t("rfq.matrixScrollHint")}
              </p>
              <div
                className="erp-surface max-w-full overflow-x-auto rounded-xl border bg-card"
                role="region"
                aria-label={t("rfq.matrix")}
                tabIndex={0}
              >
                <table className="w-full min-w-[640px] text-left text-sm">
                  <thead className="bg-workspace/90 text-[11px] font-semibold text-muted-foreground">
                    <tr>
                      <th scope="col" className="min-w-52 px-3.5 py-3">
                        {t("rfq.field.boq")}
                      </th>
                      {detail.vendors.map((v) => {
                        const currentBid = detail.bids.find(
                          (bid) =>
                            bid.vendorId === v.id &&
                            bid.isCurrent &&
                            !bid.withdrawnAt &&
                            bid.lines.length > 0,
                        );
                        const files = currentBid
                          ? detail.documents.filter((file) => file.bidId === currentBid.id)
                          : [];
                        return (
                          <th key={v.id} scope="col" className="min-w-52 px-3.5 py-3">
                            <span className="text-xs font-semibold normal-case text-foreground [overflow-wrap:anywhere]">
                              {v.name}
                            </span>
                            {!isUsableVendor(v) && (
                              <small className="mt-0.5 block font-medium normal-case text-warning-strong">
                                {t(unusableVendorKey(v))}
                              </small>
                            )}
                            <small className="mt-0.5 block font-normal normal-case text-muted-foreground">
                              {v.invitationDeliveryError
                                ? t("rfq.portal.deliveryFailed")
                                : v.invitationSentAt
                                  ? t("rfq.portal.sent")
                                  : ""}
                            </small>
                            {files.map((file) => (
                              <AdminFilePreview
                                key={file.id}
                                fileName={file.name}
                                label={file.name}
                                showLabel
                                variant="link"
                                size="sm"
                                className="h-auto max-w-48 whitespace-normal break-all px-0 text-left"
                                fetchFile={async () =>
                                  (await rfqApi.download(projectId, rfqId, file.id)).data
                                }
                              />
                            ))}
                          </th>
                        );
                      })}
                    </tr>
                  </thead>
                  <tbody className="divide-y divide-border/70">
                    {detail.lines.map((line) => (
                      <tr key={line.id} className="transition-colors hover:bg-info-soft">
                        <th scope="row" className="px-3.5 py-3 font-medium">
                          <span className="font-mono text-xs font-semibold text-warning-strong">
                            {line.itemCode}
                          </span>
                          <div className="mt-0.5 text-xs font-normal text-foreground">
                            {line.description}
                            <div className="mt-0.5 font-mono text-[11px] text-muted-foreground">
                              {quantity.format(line.quantity)} {line.unit}
                            </div>
                          </div>
                        </th>
                        {detail.vendors.map((v) => {
                          const bid = detail.bids.find(
                            (b) =>
                              b.vendorId === v.id &&
                              b.isCurrent &&
                              !b.withdrawnAt &&
                              b.lines.length > 0,
                          );
                          const cell = bid?.lines.find((l) => l.rfqLineId === line.id);
                          return (
                            <td
                              key={v.id}
                              className={`px-3.5 py-3 ${isUsableVendor(v) && cell && bid!.validUntil.slice(0, 10) >= todayIsoDate() && cell.unitPrice === line.lowestUnitPrice ? "bg-success-soft text-success-strong" : ""}`}
                            >
                              {cell ? (
                                <>
                                  <div className="font-mono text-xs font-semibold tabular-nums">
                                    {formatMoney(cell.unitPrice, bid!.currency)}
                                  </div>
                                  <div className="mt-0.5 font-mono text-[11px] tabular-nums opacity-85">
                                    {t("rfq.field.total")}:{" "}
                                    {formatMoney(cell.amountVnd, bid!.currency)}
                                  </div>
                                </>
                              ) : (
                                <span className="text-xs text-muted-foreground">
                                  {t("rfq.missing")}
                                </span>
                              )}
                            </td>
                          );
                        })}
                      </tr>
                    ))}
                    <tr className="border-t-2 border-border bg-workspace/80">
                      <th scope="row" className="px-3.5 py-3 text-xs font-semibold">
                        {t("rfq.field.total")}
                      </th>
                      {detail.vendors.map((v) => {
                        const bid = detail.bids.find(
                          (b) =>
                            b.vendorId === v.id &&
                            b.isCurrent &&
                            !b.withdrawnAt &&
                            b.lines.length > 0,
                        );
                        return (
                          <td
                            key={v.id}
                            className={`px-3.5 py-3 ${bid?.isLowest ? "bg-success-soft" : ""}`}
                          >
                            {bid ? (
                              <>
                                <strong className="font-mono text-sm font-semibold tabular-nums text-foreground">
                                  {formatMoney(bid.totalOriginal, bid.currency)}
                                </strong>
                                <p>{!bid.isComplete && t("rfq.partial")}</p>
                                <p>{!bid.isEligible && t("rfq.ineligible")}</p>
                                <p className="mt-2">
                                  {t("rfq.field.leadTime")}: {bid.leadTimeDays}
                                </p>
                                <p>
                                  {t("rfq.scoring.total")}: {bid.weightedScore ?? "—"}
                                </p>
                                <p className="whitespace-pre-wrap">{bid.paymentTerms}</p>
                                <p>
                                  {t("rfq.field.validity")}:{" "}
                                  {formatDate(bid.validUntil.slice(0, 10), lang)}
                                </p>
                                {bid.note && <p className="whitespace-pre-wrap">{bid.note}</p>}
                              </>
                            ) : (
                              t("rfq.missing")
                            )}
                          </td>
                        );
                      })}
                    </tr>
                  </tbody>
                </table>
              </div>
            </section>
            {(detail.awards.length > 0 || detail.contractId) && (
              <section className="space-y-2 rounded-lg border border-success/30 bg-success-soft p-4">
                <h2 className="font-semibold">{t("rfq.awardResult")}</h2>
                {detail.awards.length ? (
                  detail.awards.map((award) => (
                    <div key={award.id}>
                      <Link className="underline" to={`/admin/contracts/${award.contractId}`}>
                        {award.contractNumber}
                      </Link>
                      <span>
                        {" "}
                        · {award.vendorName} · {formatMoney(award.originalValue, award.currency)}
                      </span>
                    </div>
                  ))
                ) : (
                  <Link className="underline" to={`/admin/contracts/${detail.contractId}`}>
                    {detail.contractNumber}
                  </Link>
                )}
                <p>
                  {detail.awardedBy} · {date(detail.awardedAt)}
                </p>
                <p className="whitespace-pre-wrap">{detail.awardReason}</p>
                {detail.fewQuotesReasonType && (
                  <div className="space-y-1 border-t pt-2" data-testid="rfq-few-quotes-summary">
                    <p className="font-medium">
                      {t(`rfq.fewQuotes.type.${detail.fewQuotesReasonType}`)}
                    </p>
                    <p className="whitespace-pre-wrap">{detail.fewQuotesExplanation}</p>
                    {detail.awardEvidence.map((file) => (
                      <Button
                        key={file.id}
                        disabled={busy}
                        variant="link"
                        className="h-auto max-w-full whitespace-normal break-all text-left"
                        onClick={() =>
                          void download(() => rfqApi.download(projectId, rfqId, file.id), file.name)
                        }
                      >
                        {file.name}
                      </Button>
                    ))}
                  </div>
                )}
              </section>
            )}
            {canManage &&
              !selection &&
              ["Draft", "Issued", "UnderEvaluation"].includes(detail.header.status) && (
                <section className="space-y-3 rounded-lg border p-4">
                  <RfqField label={t("rfq.field.reason")}>
                    <Textarea
                      maxLength={2000}
                      disabled={busy}
                      value={reason}
                      onChange={(e) => setReason(e.target.value)}
                    />
                  </RfqField>
                  {canManage && (
                    <Button
                      variant="destructiveOutline"
                      disabled={busy}
                      onClick={() => transition("cancel")}
                    >
                      {t("rfq.cancelRfq")}
                    </Button>
                  )}
                </section>
              )}
            <section className="space-y-3">
              <h2 className="text-base font-semibold">{t("rfq.documents")}</h2>
              {!detail.documents.length && (
                <p className="text-sm text-muted-foreground">{t("rfq.noDocuments")}</p>
              )}
              {detail.documents.map((file) => (
                <div key={file.id} className="flex flex-wrap items-center gap-2 rounded border p-2">
                  <Button
                    disabled={busy}
                    variant="link"
                    className="h-auto max-w-full whitespace-normal break-all text-left"
                    onClick={() =>
                      void download(() => rfqApi.download(projectId, rfqId, file.id), file.name)
                    }
                  >
                    {file.name}
                  </Button>
                  {file.bidId && (
                    <span className="text-xs">
                      {t("rfq.field.bid")}: {bidName(file.bidId)}
                    </span>
                  )}
                </div>
              ))}
              {canManage && detail.header.status === "Draft" && (
                <div className="space-y-3 rounded-lg border p-4">
                  <RfqField label={t("rfq.attach")}>
                    <select
                      className={rfqSelectClass}
                      value={documentId || ""}
                      onChange={(e) => setDocumentId(Number(e.target.value))}
                    >
                      <option value="">{t("rfq.choose")}</option>
                      {references.documents.map((file) => (
                        <option key={file.id} value={file.id}>
                          {file.name}
                        </option>
                      ))}
                    </select>
                  </RfqField>
                  <Button
                    variant="outline"
                    disabled={busy || !documentId}
                    onClick={() =>
                      void mutate(() =>
                        rfqApi.attach(projectId, rfqId, documentId, detail.header.rowVersion),
                      )
                    }
                  >
                    {t("rfq.attach")}
                  </Button>
                  <div className="grid min-w-0 gap-1.5">
                    <Label htmlFor="rfq-files">{t("rfq.upload")}</Label>
                    <MultiFilePicker
                      id="rfq-files"
                      maxSizeMb={rfqUploadLimitMb}
                      files={uploadFiles}
                      onChange={(files) => {
                        const added = files.filter((file) => !uploadFiles.includes(file));
                        setUploadFiles(files);
                        if (added.length === 0) return;
                        void upload(added).then(
                          (failed) =>
                            setUploadFiles((current) =>
                              current.filter(
                                (file) => !added.includes(file) || failed.includes(file),
                              ),
                            ),
                          (error) => setActionError(uiError(error)),
                        );
                      }}
                      disabled={busy}
                      testId="rfq-files"
                    />
                    {uploadFiles.length > 0 && !busy && (
                      <Button
                        type="button"
                        variant="outline"
                        onClick={() =>
                          void upload(uploadFiles).then(setUploadFiles, (error) =>
                            setActionError(uiError(error)),
                          )
                        }
                      >
                        {t("common.retry")}
                      </Button>
                    )}
                  </div>
                  <p className="text-xs text-muted-foreground">{t("rfq.uploadHelp")}</p>
                </div>
              )}
            </section>
            <section className="space-y-3">
              <h2 className="text-base font-semibold">{t("rfq.bidHistory")}</h2>
              {detail.bids.map((bid) => (
                <details key={bid.id} className="rounded-lg border p-3">
                  <summary className="cursor-pointer text-sm font-medium">
                    {detail.vendors.find((v) => v.id === bid.vendorId)?.name} · #{bid.revision} ·{" "}
                    {formatMoney(bid.totalOriginal, bid.currency)} ·{" "}
                    {bid.withdrawnAt
                      ? t("rfq.withdrawn")
                      : bid.isCurrent
                        ? t("rfq.current")
                        : t("rfq.superseded")}
                  </summary>
                  <div className="mt-3 space-y-2 text-sm">
                    <p>
                      {bid.submittedBy} · {date(bid.submittedAt)}
                    </p>
                    <p>{bid.paymentTerms}</p>
                    <p>
                      {t("rfq.field.leadTime")}: {bid.leadTimeDays}
                    </p>
                    <p>
                      {t("rfq.field.validity")}: {formatDate(bid.validUntil.slice(0, 10), lang)}
                    </p>
                    <p className="whitespace-pre-wrap">{bid.note}</p>
                    {bid.lines.map((line) => (
                      <p key={line.rfqLineId}>
                        {detail.lines.find((l) => l.id === line.rfqLineId)?.itemCode}:{" "}
                        {formatMoney(line.unitPrice, bid.currency)} ·{" "}
                        {formatMoney(line.amount, bid.currency)}
                      </p>
                    ))}
                    {canManage &&
                      detail.header.status === "Issued" &&
                      bid.isCurrent &&
                      !bid.withdrawnAt && (
                        <Button
                          variant="outline"
                          disabled={busy}
                          onClick={() => {
                            if (reason.trim().length < 3) {
                              setActionError(t("rfq.validation.reason"));
                              return;
                            }
                            void mutate(() =>
                              rfqApi.withdraw(
                                projectId,
                                rfqId,
                                bid.id,
                                detail.header.rowVersion,
                                reason.trim(),
                              ),
                            );
                          }}
                        >
                          {t("rfq.withdraw")}
                        </Button>
                      )}
                  </div>
                </details>
              ))}
            </section>
            <section className="space-y-3">
              <h2 className="text-base font-semibold">{t("rfq.history")}</h2>
              <DelegatedDecisionHistory
                source="RfqSelection"
                recordId={detail.header.id}
                version={detail.header.rowVersion}
              />
              {detail.events.map((event, index) => (
                <div key={index} className="border-l-2 pl-3 text-sm">
                  <p className="font-medium">
                    {t(`rfq.event.${event.action}`)} · {event.actor}
                  </p>
                  <p className="text-muted-foreground">{date(event.at)}</p>
                  {event.reason && <p className="whitespace-pre-wrap">{event.reason}</p>}
                </div>
              ))}
            </section>
          </>
        )
      )}
      <Dialog
        open={dialog !== null}
        onOpenChange={(open) => {
          if (!open && !busy) setDialog(null);
        }}
      >
        <DialogContent
          className="max-h-[90vh] max-w-3xl overflow-y-auto"
          onCloseAutoFocus={(event) => {
            event.preventDefault();
            dialogClosedRef.current = true;
            const trigger = document.querySelector<HTMLButtonElement>(
              `[data-rfq-dialog-trigger="${dialogTriggerNameRef.current}"]`,
            );
            if (trigger) {
              trigger.focus();
              dialogTriggerNameRef.current = null;
            }
          }}
        >
          <DialogHeader>
            <DialogTitle>
              {t(
                dialog === "bid"
                  ? "rfq.submitBid"
                  : dialog === "edit"
                    ? "rfq.edit"
                    : dialog === "evaluate"
                      ? "rfq.scoring.action"
                      : dialog === "award"
                        ? "rfq.selection.prepare"
                        : "rfq.create",
              )}
            </DialogTitle>
            <DialogDescription>
              {project.name
                ? `${project.customerName} → ${project.code} · ${project.name}`
                : t("rfq.title")}
              {dialog === "create" && <span className="mt-2 block">{t("rfq.createHelp")}</span>}
            </DialogDescription>
          </DialogHeader>
          {actionError && !selectionPreview && (
            <p role="alert" className="text-sm text-destructive">
              {actionError}
            </p>
          )}
          {dialog === "bid" && detail ? (
            <RfqBidForm
              detail={detail}
              references={references}
              busy={busy}
              onSave={(draft) => void mutate(() => rfqApi.bid(projectId, rfqId, draft))}
              onUpload={upload}
            />
          ) : dialog === "evaluate" && detail ? (
            <RfqEvaluationForm
              detail={detail}
              busy={busy}
              onSave={(bidId, score, note) =>
                void mutate(() =>
                  rfqApi.evaluateBid(
                    projectId,
                    rfqId,
                    bidId,
                    score,
                    note,
                    detail.header.rowVersion,
                  ),
                )
              }
            />
          ) : dialog === "award" && detail ? (
            <RfqBatchAwardForm
              detail={detail}
              references={references}
              busy={busy}
              onSave={(draft) => void previewSelection(draft)}
              onUpload={canManage ? upload : undefined}
            />
          ) : (
            dialog && (
              <RfqDraftForm
                detail={dialog === "edit" ? detail : null}
                references={references}
                busy={busy}
                defaultTenderId={sourceTenderId}
                onSave={(draft) =>
                  void mutate(() => rfqApi.save(projectId, dialog === "edit" ? rfqId : null, draft))
                }
              />
            )
          )}
        </DialogContent>
      </Dialog>
      {selectionPreview && (
        <ResourceApprovalDialog
          approvalCandidates={selectionPreview.route.steps.map((step, index) => ({
            ...step,
            name: t(index === 0 ? "rfq.selection.step.check" : "rfq.selection.step.approve"),
          }))}
          description={selectionAmount(
            selectionPreview.route.amountVnd,
            selectionPreview.route.limitVnd,
          )}
          siteCheckNoApproverKey="rfq.error.selection.checkUnavailable"
          finalNoApproverKey="rfq.error.selection.finalUnavailable"
          distinctApproversKey="rfq.error.selection.pickTwo"
          approverIds={approverIds}
          setApproverIds={setApproverIds}
          onClose={() => {
            setActionError("");
            setSelectionPreview(null);
          }}
          lateReason={null}
          lateNotice={null}
          setLateReason={() => {}}
          busy={busy}
          formError={actionError}
          submit={() =>
            void mutate(
              () =>
                rfqApi.submitSelection(
                  projectId,
                  rfqId,
                  selectionPreview.draft,
                  selectionPreview.route.steps.map((step) => approverIds[step.order]),
                ),
              "rfq.selection.done.submit",
            )
          }
        />
      )}
      <Dialog open={decision !== null} onOpenChange={(open) => !open && !busy && setDecision(null)}>
        <DialogContent
          onCloseAutoFocus={(event) => {
            const trigger = decisionTrigger.current;
            const target =
              trigger?.isConnected && !trigger.disabled
                ? trigger
                : (selectionHeading.current ?? recordHeading.current);
            if (target) {
              event.preventDefault();
              target.focus();
            }
          }}
        >
          <DialogHeader>
            <DialogTitle>{t(`rfq.selection.action.${decisionAction}`)}</DialogTitle>
            <DialogDescription>
              {detail?.header.code} · {detail?.header.title}
            </DialogDescription>
          </DialogHeader>
          <OnBehalfBadge name={decision === "Withdraw" ? null : actingFor} />
          <FieldScope className="space-y-2">
            <Label>
              {t(reasonRequired ? "rfq.selection.requiredReason" : "rfq.selection.optionalNote")}
            </Label>
            <Textarea
              value={decisionNote}
              onChange={(event) => setDecisionNote(event.target.value)}
              maxLength={2000}
              readOnly={busy}
              required={reasonRequired}
            />
            {reasonRequired && (
              <p className="text-sm text-muted-foreground">{t("rfq.validation.reason")}</p>
            )}
          </FieldScope>
          {actionError && (
            <p role="alert" className="text-sm text-destructive">
              {actionError}
            </p>
          )}
          <DialogFooter>
            <Button variant="outline" disabled={busy} onClick={() => setDecision(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              disabled={busy || !decision || (reasonRequired && decisionNote.trim().length < 3)}
              onClick={() => {
                if (!decision || !detail) return;
                void mutate(
                  () =>
                    rfqApi.decideSelection(
                      projectId,
                      rfqId,
                      decision,
                      decisionNote,
                      detail.header.rowVersion,
                    ),
                  `rfq.selection.done.${decisionAction}`,
                );
              }}
            >
              {t(`rfq.selection.action.${decisionAction}`)}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
}
