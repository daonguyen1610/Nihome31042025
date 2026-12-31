import {
  ArchivedBadge,
  RecordArchiveInfo,
  RecordArchiveViews,
  SiteRecordArchiveActions,
} from "@/components/admin/RecordArchive";
import { siteOperationsArchiveApi } from "@/services/admin/constructionApi";
import { ListPagination } from "@/components/admin/ListPagination";
import { RecordName, RegisterPanel } from "@/components/admin/RegisterTable";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useLocation, useSearchParams } from "react-router-dom";
import { CircleDollarSign, Pencil, Plus, Trash2 } from "lucide-react";
import { QsBatchApprovalActions } from "./QsBatchApprovalActions";
import { DelegatedDecisionHistory } from "@/components/admin/DelegatedDecisions";
import { ResourceApprovalHistory } from "@/components/admin/ResourceApprovalHistory";
import { type ScopeProps, useConstructionActions } from "./constructionScope";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { REVIEW_STATUS_TONE } from "./constructionStatus";
import { ProjectWbsField } from "./ProjectWbsField";
import { usePublishedProjectWbs } from "./usePublishedProjectWbs";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { usePermissions } from "@/hooks/usePermissions";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { MoneyInput } from "@/components/ui/money-input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type ConstructionQsBatchLineRequest,
  type ConstructionQsBatchResponse,
  type ConstructionQsAdjustmentKind,
  type ConstructionQsDirection,
  type ConstructionQsReferenceDataResponse,
} from "@/services/adminApi";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { QsBoqComparison, type ComparisonFilters } from "./QsBoqComparison";
import { QsQuantityPlan, type PlanEdits } from "./QsQuantityPlan";

const emptyLine = (): ConstructionQsBatchLineRequest => ({
  itemCode: "",
  description: "",
  unit: "",
  quantity: 0,
  unitPrice: 0,
});

type QsScopeProps = ScopeProps & { delegated?: boolean };

export function QsBatchesPanel({ projectId, scope, delegated }: QsScopeProps) {
  const { t } = useI18n();
  const { has, isLoading } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const [comparison, setComparison] = useState<{ projectId: number; filters: ComparisonFilters }>();
  // Unsaved plan figures stay here so changing view or month keeps them.
  const [planEdits, setPlanEdits] = useState<PlanEdits>({});
  if (isLoading) return <PageLoading />;
  if (!has(ADMIN_PERMS.constructionQs)) return <PageError message={t("common.err.forbidden")} />;
  if (delegated) return <QsBatchList projectId={projectId} scope={scope} delegated />;

  const requested = searchParams.get("view");
  const view =
    (requested === "compare" || requested === "plan") && !searchParams.has("batchId")
      ? requested
      : "batches";
  const changeView = (nextView: "batches" | "compare" | "plan") => {
    if (nextView === view) return;
    setSearchParams((current) => {
      const next = new URLSearchParams(current);
      if (nextView !== "batches") {
        next.set("view", nextView);
        next.delete("batchId");
      } else {
        next.delete("view");
      }
      return next;
    });
  };

  return (
    <div className="min-w-0 space-y-2">
      <div role="group" aria-label={t("construction.qs.title")} className="flex flex-wrap gap-1">
        {(["batches", "compare", "plan"] as const).map((option) => (
          <Button
            key={option}
            type="button"
            size="sm"
            variant={view === option ? "secondary" : "outline"}
            aria-pressed={view === option}
            className={cn("min-h-9", view === option && "border border-foreground")}
            onClick={() => changeView(option)}
          >
            {t(
              {
                batches: "construction.qs.comparison.batches",
                compare: "construction.qs.comparison.title",
                plan: "construction.qs.plan.title",
              }[option],
            )}
          </Button>
        ))}
      </div>
      {view === "plan" ? (
        <QsQuantityPlan
          key={projectId}
          projectId={projectId}
          edits={planEdits}
          onEditsChange={setPlanEdits}
        />
      ) : view === "compare" ? (
        <QsBoqComparison
          key={projectId}
          projectId={projectId}
          filters={comparison?.projectId === projectId ? comparison.filters : undefined}
          onFiltersChange={(filters) => setComparison({ projectId, filters })}
        />
      ) : (
        <QsBatchList projectId={projectId} scope={scope} />
      )}
    </div>
  );
}

function QsBatchList({ projectId, scope = "execute", delegated }: QsScopeProps) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const [archived, setArchived] = useState(false);
  const { has } = usePermissions();
  const canCreate = !delegated && has(ADMIN_PERMS.constructionQsCreate);
  const { canManage, currentUserId } = useConstructionActions(scope, {
    manage: ADMIN_PERMS.constructionQsCreate,
    supervisor: ADMIN_PERMS.constructionQsReview,
  });
  const [searchParams, setSearchParams] = useSearchParams();
  const { hash } = useLocation();
  const scrollToSource = useCallback(
    (node: HTMLElement | null) => {
      if (node && hash === `#${node.id}`) node.scrollIntoView({ block: "center" });
    },
    [hash],
  );
  const requestedContract = Number(searchParams.get("contractId"));
  const contractFilter =
    Number.isInteger(requestedContract) && requestedContract > 0 ? requestedContract : null;
  const [rows, setRows] = useState<ConstructionQsBatchResponse[]>([]);
  const { page, setPage, total, readTotal, recordId, clearRecordId } =
    useConstructionProjectPage("batchId");
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<ConstructionQsBatchResponse | null>(null);
  const [saving, setSaving] = useState(false);
  const [referenceData, setReferenceData] = useState<ConstructionQsReferenceDataResponse>({
    contracts: [],
    approvedBoqRevisions: [],
  });
  const [lookupsLoading, setLookupsLoading] = useState(false);
  const {
    items: wbsItems,
    loading: wbsLoading,
    failed: wbsFailed,
    retry: retryWbs,
  } = usePublishedProjectWbs(delegated ? null : projectId);
  const [form, setForm] = useState({
    direction: "Upstream" as ConstructionQsDirection,
    adjustmentKind: "Original" as ConstructionQsAdjustmentKind,
    predecessorBatchId: "",
    contractId: "",
    projectScheduleNodeId: "",
    wbsCode: "",
    periodFrom: "",
    periodTo: "",
    projectBoqRevisionId: "",
    contractAppendixId: "",
    contractPaymentMilestoneId: "",
    certifiedAmount: 0,
    description: "",
    evidenceDocumentIds: "",
    lines: [emptyLine()],
  });

  const [predecessors, setPredecessors] = useState<ConstructionQsBatchResponse[]>([]);
  const [predecessorSearch, setPredecessorSearch] = useState("");
  const predecessorTerm = useDebouncedValue(predecessorSearch);
  const [loadedPredecessor, setLoadedPredecessor] = useState<ConstructionQsBatchResponse | null>(
    null,
  );

  useEffect(() => {
    if (!open || form.adjustmentKind === "Original") return;
    let active = true;
    void adminApi
      .listConstructionQsBatches(projectId, {
        page: 1,
        predecessorDirection: form.direction,
        search: predecessorTerm.trim() || undefined,
      })
      .then(({ data }) => {
        if (active) setPredecessors(data);
      })
      .catch(() => {
        if (active) setPredecessors([]);
      });
    return () => {
      active = false;
    };
  }, [form.adjustmentKind, form.direction, open, predecessorTerm, projectId]);

  useEffect(() => {
    const id = Number(form.predecessorBatchId);
    if (!open || !id) return;
    let active = true;
    void adminApi
      .listConstructionQsBatches(projectId, { page: 1, recordId: id })
      .then(({ data }) => {
        if (active) setLoadedPredecessor(data[0] ?? null);
      })
      .catch(() => {
        if (active) setLoadedPredecessor(null);
      });
    return () => {
      active = false;
    };
  }, [form.predecessorBatchId, open, projectId]);

  const selectedPredecessor =
    loadedPredecessor?.id === Number(form.predecessorBatchId) ? loadedPredecessor : null;
  const predecessorOptions =
    selectedPredecessor && !predecessors.some((row) => row.id === selectedPredecessor.id)
      ? [selectedPredecessor, ...predecessors]
      : predecessors;

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void adminApi
      .listConstructionQsBatches(projectId, {
        page,
        recordId,
        contractId: contractFilter ?? undefined,
        archived: archived || undefined,
      })
      .then(({ data, headers }) => {
        if (!active) return;
        readTotal(headers["x-total-count"]);
        setRows(data);
      })
      .catch((cause) => active && setError(uiError(cause, t("construction.qs.loadError"))))
      .finally(() => active && setLoading(false));
    return () => {
      active = false;
    };
  }, [archived, page, recordId, readTotal, contractFilter, projectId, reload, t, uiError]);

  useEffect(() => {
    if (delegated) return;
    let active = true;
    setLookupsLoading(true);
    void adminApi
      .getConstructionQsReferenceData(projectId)
      .then(({ data }) => {
        if (!active) return;
        setReferenceData(data);
      })
      .catch((cause) => {
        if (active)
          toast({
            variant: "destructive",
            title: uiError(cause, t("construction.qs.loadError")),
          });
      })
      .finally(() => active && setLookupsLoading(false));
    return () => {
      active = false;
    };
  }, [delegated, projectId, t, toast, uiError]);

  const updateLine = (index: number, patch: Partial<ConstructionQsBatchLineRequest>) =>
    setForm((current) => ({
      ...current,
      lines: current.lines.map((line, lineIndex) =>
        lineIndex === index ? { ...line, ...patch } : line,
      ),
    }));
  const emptyForm = () => ({
    direction: "Upstream" as ConstructionQsDirection,
    adjustmentKind: "Original" as ConstructionQsAdjustmentKind,
    predecessorBatchId: "",
    contractId: "",
    projectScheduleNodeId: "",
    wbsCode: "",
    periodFrom: "",
    periodTo: "",
    projectBoqRevisionId: "",
    contractAppendixId: "",
    contractPaymentMilestoneId: "",
    certifiedAmount: 0,
    description: "",
    evidenceDocumentIds: "",
    lines: [emptyLine()],
  });
  const openCreate = () => {
    setPredecessorSearch("");
    setEditing(null);
    setForm(emptyForm());
    setOpen(true);
  };
  const openEdit = (row: ConstructionQsBatchResponse) => {
    // The form takes measured quantities; the server splits them again on save.
    const measured = (line: ConstructionQsBatchResponse["lines"][number]) =>
      Number((line.quantity + line.pendingVoQuantity).toFixed(6));
    const hasPending = row.lines.some((line) => line.pendingVoQuantity > 0);
    setPredecessorSearch("");
    setEditing(row);
    setForm({
      direction: row.direction,
      adjustmentKind: row.adjustmentKind,
      predecessorBatchId: String(row.supersedesBatchId ?? row.reversesBatchId ?? ""),
      contractId: String(row.contractId),
      projectScheduleNodeId: row.projectScheduleNodeId ?? "",
      wbsCode: row.wbsCode,
      periodFrom: row.periodFrom.slice(0, 10),
      periodTo: row.periodTo.slice(0, 10),
      projectBoqRevisionId: row.projectBoqRevisionId ? String(row.projectBoqRevisionId) : "",
      contractAppendixId: row.contractAppendixId ? String(row.contractAppendixId) : "",
      contractPaymentMilestoneId: row.contractPaymentMilestoneId
        ? String(row.contractPaymentMilestoneId)
        : "",
      certifiedAmount: hasPending
        ? Number(
            row.lines.reduce((sum, line) => sum + measured(line) * line.unitPrice, 0).toFixed(2),
          )
        : row.certifiedAmount,
      description: row.description,
      evidenceDocumentIds: row.evidenceDocumentIds.join(","),
      lines:
        row.lines.length > 0
          ? row.lines.map((line) => ({
              itemCode: line.itemCode,
              description: line.description,
              unit: line.unit,
              quantity: measured(line),
              unitPrice: line.unitPrice,
            }))
          : [emptyLine()],
    });
    setOpen(true);
  };
  const save = async (event: FormEvent) => {
    event.preventDefault();
    const selectedWbs = wbsItems.find((item) => item.nodeId === form.projectScheduleNodeId);
    const keepsLegacyWbs =
      Boolean(editing && !editing.projectScheduleNodeId) &&
      form.wbsCode.trim() === editing?.wbsCode.trim();
    if (!selectedWbs && !keepsLegacyWbs) {
      toast({ variant: "destructive", title: t("construction.common.wbsRequired") });
      return;
    }
    if (!form.contractId) {
      toast({ variant: "destructive", title: t("construction.qs.contractRequired") });
      return;
    }
    if (form.direction === "Upstream" && !form.contractPaymentMilestoneId) {
      toast({ variant: "destructive", title: t("construction.qs.milestoneRequired") });
      return;
    }
    if (form.adjustmentKind !== "Original" && !form.predecessorBatchId) {
      toast({ variant: "destructive", title: t("construction.qs.predecessorRequired") });
      return;
    }
    const body = {
      direction: form.direction,
      contractId: Number(form.contractId),
      projectScheduleNodeId: form.projectScheduleNodeId || null,
      wbsCode: selectedWbs?.wbsCode ?? editing?.wbsCode ?? "",
      periodFrom: form.periodFrom,
      periodTo: form.periodTo,
      projectBoqRevisionId: form.projectBoqRevisionId ? Number(form.projectBoqRevisionId) : null,
      contractAppendixId: form.contractAppendixId ? Number(form.contractAppendixId) : null,
      contractPaymentMilestoneId: form.contractPaymentMilestoneId
        ? Number(form.contractPaymentMilestoneId)
        : null,
      certifiedAmount: form.certifiedAmount,
      description: form.description.trim(),
      lines: form.lines,
      evidenceDocumentIds: form.evidenceDocumentIds
        .split(",")
        .map((value) => value.trim())
        .filter(Boolean)
        .map(Number),
      supersedesBatchId:
        form.adjustmentKind === "SupersedingCorrection" ? Number(form.predecessorBatchId) : null,
      reversesBatchId: form.adjustmentKind === "Reversal" ? Number(form.predecessorBatchId) : null,
    };
    setSaving(true);
    try {
      if (editing) {
        await adminApi.updateConstructionQsBatch(projectId, editing.id, {
          ...body,
          rowVersion: editing.rowVersion,
        });
        toast({ title: t("construction.common.updated") });
      } else {
        await adminApi.createConstructionQsBatch(projectId, body);
        toast({ title: t("construction.qs.created") });
      }
      setOpen(false);
      setEditing(null);
      setReload((value) => value + 1);
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.qs.saveError")),
      });
    } finally {
      setSaving(false);
    }
  };

  const archiveActions = (row: ConstructionQsBatchResponse) => (
    <SiteRecordArchiveActions
      record={row}
      name={row.code}
      api={siteOperationsArchiveApi(projectId, "qs-batches")}
      module="construction.qs"
      showArchivedInfo={false}
      onChanged={() => setReload((value) => value + 1)}
    />
  );

  return (
    <>
      <RegisterPanel
        note={
          recordId != null && !delegated ? (
            // A link from My Work opens one batch; this is the way back to the rest.
            <Button variant="outline" size="sm" onClick={clearRecordId}>
              {t("common.viewAll")}
            </Button>
          ) : contractFilter != null ? (
            <div className="flex flex-wrap items-center gap-2 text-foreground">
              <span>
                {t("construction.qs.contract")}{" "}
                {referenceData.contracts.find((contract) => contract.id === contractFilter)
                  ?.contractNumber ?? "—"}
              </span>
              <Button
                variant="outline"
                size="sm"
                onClick={() =>
                  setSearchParams(
                    (current) => {
                      const next = new URLSearchParams(current);
                      next.delete("contractId");
                      return next;
                    },
                    { replace: true },
                  )
                }
              >
                {t("common.reset")}
              </Button>
            </div>
          ) : null
        }
        actions={
          !delegated ? (
            <>
              <RecordArchiveViews
                archived={archived}
                onChange={(next) => {
                  setArchived(next);
                  setPage(1);
                  clearRecordId();
                }}
              />
              {canCreate && !archived && (
                <Button onClick={openCreate} data-testid="qs-new">
                  <Plus className="mr-2 h-4 w-4" />
                  {t("construction.qs.new")}
                </Button>
              )}
            </>
          ) : undefined
        }
        footer={
          !recordId ? (
            <ListPagination
              page={page}
              pageSize={constructionProjectPageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          ) : undefined
        }
      >
        {loading ? (
          <PageLoading />
        ) : error ? (
          <div className="p-3">
            <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
          </div>
        ) : rows.length === 0 ? (
          <div className="p-3">
            <PageEmpty
              message={t(
                delegated
                  ? "myWork.approvals.empty"
                  : archived
                    ? "recordArchive.empty"
                    : contractFilter != null
                      ? "common.noResults"
                      : "construction.qs.empty",
              )}
              action={
                archived || contractFilter != null
                  ? undefined
                  : canCreate && (
                      <Button variant="outline" onClick={openCreate} data-testid="qs-empty-new">
                        <Plus className="mr-2 h-4 w-4" />
                        {t("construction.qs.new")}
                      </Button>
                    )
              }
            />
          </div>
        ) : (
          <div className="divide-y divide-border/80">
            {rows.map((row) => (
              <article
                ref={scrollToSource}
                id={`qs-${row.id}`}
                key={row.id}
                className="space-y-2.5 px-4 py-3.5"
                data-testid={`qs-row-${row.id}`}
              >
                <div className="flex flex-col gap-2 md:flex-row md:items-start md:justify-between md:gap-6">
                  <div className="min-w-0">
                    <RecordName
                      title={row.description || row.code}
                      code={row.code}
                      meta={[
                        t(`construction.qs.direction.${row.direction}`),
                        referenceData.contracts.find((contract) => contract.id === row.contractId)
                          ?.contractNumber,
                        row.wbsCode,
                        `${formatDate(row.periodFrom, lang)} – ${formatDate(row.periodTo, lang)}`,
                      ]}
                    />
                    {row.archivedAt && <RecordArchiveInfo record={row} />}
                  </div>
                  <div className="flex min-w-0 shrink-0 flex-wrap items-center justify-between gap-x-4 gap-y-1 md:flex-col md:items-end">
                    <p className="text-sm">
                      <span className="mr-2 text-xs text-muted-foreground">
                        {t("construction.qs.amount")}
                      </span>
                      <span className="font-mono font-semibold tabular-nums">
                        {formatNumber(row.certifiedAmount)}
                      </span>
                    </p>
                    <span className="flex flex-wrap items-center gap-2">
                      <ConstructionStatusBadge
                        tone={
                          row.status === "PendingQsPmApproval"
                            ? "indigo"
                            : REVIEW_STATUS_TONE[row.status]
                        }
                      >
                        {t(
                          row.needsResubmission
                            ? "construction.qs.approval.needsResubmission"
                            : row.legacyApproval
                              ? "construction.qs.approval.legacy"
                              : `construction.qs.status.${row.status}`,
                        )}
                      </ConstructionStatusBadge>
                      <ArchivedBadge record={row} />
                    </span>
                    {row.archivedAt && !delegated && (
                      <div className="flex w-full flex-wrap gap-2 empty:hidden md:justify-end">
                        {archiveActions(row)}
                      </div>
                    )}
                  </div>
                </div>
                {(row.status === "Draft" || row.status === "CmRejected" || row.needsResubmission) &&
                  !row.canTakeOver &&
                  canManage &&
                  !delegated &&
                  !row.archivedAt && (
                    <div className="flex flex-wrap items-center gap-2">
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={row.createdByUserId !== currentUserId}
                        onClick={() => openEdit(row)}
                      >
                        <Pencil className="mr-2 h-4 w-4" />
                        {t("common.edit")}
                      </Button>
                      {row.createdByUserId !== currentUserId && <BlockedNote reason="notCreator" />}
                    </div>
                  )}
                <QsBatchApprovalActions
                  projectId={projectId}
                  row={row}
                  canSubmit={canCreate && currentUserId === row.createdByUserId}
                  delegated={delegated}
                  onChanged={() => {
                    if (delegated) setRows([]);
                    else setReload((value) => value + 1);
                  }}
                />
                {row.lines.some((line) => line.pendingVoQuantity > 0) && (
                  <ul
                    className="rounded-md border border-warning/30 bg-warning-soft p-2 text-sm text-warning-strong"
                    data-testid={`qs-pending-vo-${row.id}`}
                  >
                    {row.lines
                      .filter((line) => line.pendingVoQuantity > 0)
                      .map((line) => (
                        <li key={line.id}>
                          {t("construction.qs.pendingVo", {
                            item: line.itemCode,
                            billable: formatNumber(line.quantity),
                            pending: formatNumber(line.pendingVoQuantity),
                            unit: line.unit,
                          })}
                        </li>
                      ))}
                  </ul>
                )}
                {row.contractExcess && (
                  <div
                    className="rounded-md border border-warning/30 bg-warning-soft p-2 text-sm text-warning-strong"
                    data-testid={`qs-contract-excess-${row.id}`}
                  >
                    <p>
                      {t(
                        row.contractExcess.settled
                          ? "construction.qs.contractExcessSettled"
                          : "construction.qs.contractExcess",
                        {
                          amount: formatNumber(row.contractExcess.amount),
                          currency: row.contractExcess.currency,
                        },
                      )}
                    </p>
                    <ul>
                      {row.contractExcess.lines.map((line) => (
                        <li key={`${line.itemCode}-${line.unit}`}>
                          {t("construction.qs.contractExcessLine", {
                            item: line.itemCode,
                            quantity: formatNumber(line.quantity),
                            unit: line.unit,
                            amount: formatNumber(line.amount),
                            currency: row.contractExcess!.currency,
                          })}
                        </li>
                      ))}
                    </ul>
                  </div>
                )}
                {row.boqCheckAvailable === false && (
                  <p className="text-xs text-muted-foreground">{t("construction.qs.noBoqCheck")}</p>
                )}
                {!row.archivedAt &&
                  !delegated &&
                  (row.ownerDispatchRecorded ? (
                    <p className="text-xs text-muted-foreground">
                      {t("construction.qs.error.RECORD_QS_BATCH_DISPATCHED")}
                    </p>
                  ) : (
                    <div className="flex flex-wrap items-center gap-2 empty:hidden">
                      {archiveActions(row)}
                    </div>
                  ))}
                <ResourceApprovalHistory
                  entries={row.approvalHistory}
                  statusPrefix="construction.status"
                />
                <DelegatedDecisionHistory source="QsBatch" recordId={row.id} version={row.status} />
              </article>
            ))}
          </div>
        )}
      </RegisterPanel>
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="max-h-[92vh] overflow-y-auto sm:max-w-3xl">
          <form onSubmit={save} className="space-y-4">
            <DialogHeader>
              <DialogTitle className="flex items-center gap-2">
                <CircleDollarSign className="h-5 w-5" />
                {t(editing ? "common.edit" : "construction.qs.new")}
              </DialogTitle>
            </DialogHeader>
            <p className="text-sm text-muted-foreground">{t("construction.qs.formIntro")}</p>
            <div className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
              <FieldScope className="space-y-1.5">
                <Label>{t("construction.qs.direction")}</Label>
                <Select
                  value={form.direction}
                  onValueChange={(value) =>
                    setForm({
                      ...form,
                      direction: value as ConstructionQsDirection,
                      adjustmentKind: "Original",
                      predecessorBatchId: "",
                      contractId: "",
                      contractAppendixId: "",
                      contractPaymentMilestoneId: "",
                    })
                  }
                >
                  <SelectTrigger data-testid="qs-direction">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="Upstream">
                      {t("construction.qs.direction.Upstream")}
                    </SelectItem>
                    <SelectItem value="Downstream">
                      {t("construction.qs.direction.Downstream")}
                    </SelectItem>
                  </SelectContent>
                </Select>
                <p className="text-xs text-muted-foreground">
                  {t("construction.qs.directionHint")}
                </p>
              </FieldScope>
              <div className="space-y-1.5">
                <Label htmlFor="qs-adjustment">{t("construction.qs.adjustmentMode")}</Label>
                <Select
                  value={form.adjustmentKind}
                  onValueChange={(value) =>
                    setForm({
                      ...form,
                      adjustmentKind: value as ConstructionQsAdjustmentKind,
                      predecessorBatchId: "",
                    })
                  }
                >
                  <SelectTrigger id="qs-adjustment" data-testid="qs-adjustment-mode">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {(["Original", "SupersedingCorrection", "Reversal"] as const).map((kind) => (
                      <SelectItem key={kind} value={kind}>
                        {t(`construction.qs.adjustment.${kind}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              {form.adjustmentKind !== "Original" && (
                <div className="space-y-1.5">
                  <Label htmlFor="qs-predecessor">{t("construction.qs.predecessor")}</Label>
                  <SearchableSelect
                    id="qs-predecessor"
                    data-testid="qs-predecessor"
                    required
                    value={form.predecessorBatchId}
                    placeholder={t("construction.qs.predecessor")}
                    searchPlaceholder={t("common.search")}
                    searchValue={predecessorSearch}
                    onSearchValueChange={setPredecessorSearch}
                    shouldFilter={false}
                    options={predecessorOptions.map((row) => ({
                      value: String(row.id),
                      label: `${row.code} · ${formatNumber(row.certifiedAmount)}`,
                    }))}
                    onChange={(value) => {
                      const predecessor = predecessorOptions.find(
                        (row) => row.id === Number(value),
                      );
                      const matchingWbs = predecessor?.projectScheduleNodeId
                        ? wbsItems.find((item) => item.nodeId === predecessor.projectScheduleNodeId)
                        : wbsItems.find(
                            (item) =>
                              item.wbsCode.toLocaleLowerCase() ===
                              predecessor?.wbsCode.toLocaleLowerCase(),
                          );
                      setForm({
                        ...form,
                        predecessorBatchId: value,
                        projectScheduleNodeId: matchingWbs?.nodeId ?? "",
                        wbsCode: matchingWbs?.wbsCode ?? predecessor?.wbsCode ?? form.wbsCode,
                      });
                    }}
                  />
                </div>
              )}
              <div className="space-y-1.5">
                <Label htmlFor="qs-contract">{t("construction.qs.contract")}</Label>
                <Select
                  required
                  value={form.contractId}
                  onValueChange={(value) =>
                    setForm({
                      ...form,
                      contractId: value,
                      contractAppendixId: "",
                      contractPaymentMilestoneId: "",
                    })
                  }
                  disabled={lookupsLoading}
                >
                  <SelectTrigger id="qs-contract" data-testid="qs-contract">
                    <SelectValue placeholder={t("construction.qs.selectContract")} />
                  </SelectTrigger>
                  <SelectContent>
                    {referenceData.contracts
                      .filter((contract) => contract.direction === form.direction)
                      .map((contract) => (
                        <SelectItem key={contract.id} value={String(contract.id)}>
                          {contract.contractNumber}
                        </SelectItem>
                      ))}
                  </SelectContent>
                </Select>
                <p className="text-xs text-muted-foreground">{t("construction.qs.contractHint")}</p>
              </div>
              <ProjectWbsField
                projectId={projectId}
                items={wbsItems}
                value={form.projectScheduleNodeId}
                onChange={(value) => {
                  const selected = wbsItems.find((item) => item.nodeId === value);
                  setForm({
                    ...form,
                    projectScheduleNodeId: value,
                    wbsCode: selected?.wbsCode ?? form.wbsCode,
                  });
                }}
                loading={wbsLoading}
                failed={wbsFailed}
                onRetry={retryWbs}
                legacyWbsCode={editing?.projectScheduleNodeId ? null : editing?.wbsCode}
                disabled={saving}
              />
              <div className="space-y-1.5">
                <Label htmlFor="qs-boq">{t("procurement.boq.title")}</Label>
                <Select
                  value={form.projectBoqRevisionId || "none"}
                  onValueChange={(value) =>
                    setForm({ ...form, projectBoqRevisionId: value === "none" ? "" : value })
                  }
                >
                  <SelectTrigger id="qs-boq" data-testid="qs-boq-revision">
                    <SelectValue placeholder={t("construction.qs.notApplicable")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">{t("construction.qs.notApplicable")}</SelectItem>
                    {referenceData.approvedBoqRevisions.map((revision) => (
                      <SelectItem key={revision.id} value={String(revision.id)}>
                        BOQ v{revision.revisionNumber} · {revision.currency}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="qs-vo">{t("contracts.appendix.title")}</Label>
                <Select
                  value={form.contractAppendixId || "none"}
                  onValueChange={(value) =>
                    setForm({ ...form, contractAppendixId: value === "none" ? "" : value })
                  }
                  disabled={!form.contractId}
                >
                  <SelectTrigger id="qs-vo" data-testid="qs-contract-appendix">
                    <SelectValue placeholder={t("construction.qs.notApplicable")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="none">{t("construction.qs.notApplicable")}</SelectItem>
                    {(
                      referenceData.contracts.find(
                        (contract) => contract.id === Number(form.contractId),
                      )?.approvedAppendices ?? []
                    ).map((appendix) => (
                      <SelectItem key={appendix.id} value={String(appendix.id)}>
                        VO-{appendix.voNumber} · {appendix.title}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
              {form.direction === "Upstream" && (
                <div className="space-y-1.5">
                  <Label htmlFor="qs-milestone">{t("contracts.milestonesTitle")}</Label>
                  <Select
                    required
                    value={form.contractPaymentMilestoneId}
                    onValueChange={(value) =>
                      setForm({ ...form, contractPaymentMilestoneId: value })
                    }
                    disabled={!form.contractId}
                  >
                    <SelectTrigger id="qs-milestone" data-testid="qs-payment-milestone">
                      <SelectValue placeholder={t("construction.qs.selectMilestone")} />
                    </SelectTrigger>
                    <SelectContent>
                      {(
                        referenceData.contracts.find(
                          (contract) => contract.id === Number(form.contractId),
                        )?.paymentMilestones ?? []
                      ).map((milestone) => (
                        <SelectItem key={milestone.id} value={String(milestone.id)}>
                          {milestone.order}. {milestone.name} · {formatNumber(milestone.amount)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                  <p className="text-xs text-muted-foreground">
                    {t("construction.qs.milestoneHint")}
                  </p>
                </div>
              )}
              <div className="space-y-1.5">
                <Label htmlFor="qs-from">{t("construction.qs.periodFrom")}</Label>
                <Input
                  id="qs-from"
                  type="date"
                  required
                  value={form.periodFrom}
                  onChange={(e) => setForm({ ...form, periodFrom: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="qs-to">{t("construction.qs.periodTo")}</Label>
                <Input
                  id="qs-to"
                  type="date"
                  required
                  min={form.periodFrom}
                  value={form.periodTo}
                  onChange={(e) => setForm({ ...form, periodTo: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="qs-amount">{t("construction.qs.amount")}</Label>
                <MoneyInput
                  id="qs-amount"
                  aria-describedby="qs-amount-hint"
                  value={form.certifiedAmount}
                  onChange={(value) => setForm({ ...form, certifiedAmount: value })}
                />
                <p id="qs-amount-hint" className="text-xs text-muted-foreground">
                  {t("construction.qs.amountHint")}
                </p>
              </div>
              <div className="space-y-1.5 sm:col-span-2 lg:col-span-3">
                <Label htmlFor="qs-description">{t("construction.qs.batchDescription")}</Label>
                <Textarea
                  id="qs-description"
                  required
                  maxLength={2000}
                  placeholder={t("construction.qs.descriptionPlaceholder")}
                  aria-describedby="qs-description-hint"
                  value={form.description}
                  onChange={(e) => setForm({ ...form, description: e.target.value })}
                />
                <p id="qs-description-hint" className="text-xs text-muted-foreground">
                  {t("construction.qs.descriptionHint")}
                </p>
              </div>
            </div>
            <div className="space-y-3">
              {form.contractId && (
                <p className="text-xs text-muted-foreground">
                  {t(
                    form.direction === "Downstream"
                      ? "construction.qs.unitPriceVat"
                      : "construction.qs.unitPriceBeforeVat",
                    {
                      currency:
                        referenceData.contracts.find(
                          (contract) => contract.id === Number(form.contractId),
                        )?.currency ?? "",
                    },
                  )}
                </p>
              )}
              <div className="flex items-center justify-between">
                <h3 className="font-medium">{t("construction.qs.lines")}</h3>
                <Button
                  type="button"
                  variant="outline"
                  size="sm"
                  onClick={() => setForm({ ...form, lines: [...form.lines, emptyLine()] })}
                >
                  <Plus className="mr-2 h-4 w-4" />
                  {t("construction.qs.addLine")}
                </Button>
              </div>
              {form.lines.map((line, index) => (
                <div
                  key={index}
                  className="grid gap-3 rounded-lg border p-3 sm:grid-cols-2 lg:grid-cols-6"
                >
                  <Input
                    aria-label={t("construction.qs.itemCode")}
                    required
                    maxLength={80}
                    placeholder={t("construction.qs.itemCode")}
                    value={line.itemCode}
                    onChange={(e) => updateLine(index, { itemCode: e.target.value })}
                  />
                  <Input
                    aria-label={t("construction.qs.lineDescription")}
                    required
                    maxLength={500}
                    className="lg:col-span-2"
                    placeholder={t("construction.qs.lineDescription")}
                    value={line.description}
                    onChange={(e) => updateLine(index, { description: e.target.value })}
                  />
                  <Input
                    aria-label={t("construction.resource.unit")}
                    required
                    maxLength={50}
                    placeholder={t("construction.resource.unit")}
                    value={line.unit}
                    onChange={(e) => updateLine(index, { unit: e.target.value })}
                  />
                  <MoneyInput
                    aria-label={t("quotes.boq.qty")}
                    decimalScale={6}
                    value={line.quantity}
                    onChange={(value) => updateLine(index, { quantity: value })}
                  />
                  <div className="flex gap-2">
                    <MoneyInput
                      aria-label={t("quotes.boq.unitPrice")}
                      decimalScale={4}
                      value={line.unitPrice}
                      onChange={(value) => updateLine(index, { unitPrice: value })}
                    />
                    <Button
                      type="button"
                      variant="ghost"
                      size="icon"
                      disabled={form.lines.length === 1}
                      onClick={() =>
                        setForm({
                          ...form,
                          lines: form.lines.filter((_, lineIndex) => lineIndex !== index),
                        })
                      }
                      aria-label={t("common.delete")}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                </div>
              ))}
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="qs-evidence">{t("construction.qaQc.evidenceIds")}</Label>
              <Input
                id="qs-evidence"
                value={form.evidenceDocumentIds}
                onChange={(e) => setForm({ ...form, evidenceDocumentIds: e.target.value })}
                placeholder="101, 102"
                aria-describedby="qs-evidence-hint"
              />
              <p id="qs-evidence-hint" className="text-xs text-muted-foreground">
                {t("construction.qs.evidenceHint")}
              </p>
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button type="submit" disabled={saving} data-testid="qs-save">
                {t("common.save")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}
