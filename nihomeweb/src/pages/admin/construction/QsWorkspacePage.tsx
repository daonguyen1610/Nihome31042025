import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { FormEvent, useCallback, useEffect, useState } from "react";
import { useLocation, useSearchParams } from "react-router-dom";
import { CircleDollarSign, Pencil, Plus, Send, Trash2 } from "lucide-react";
import { ConstructionReviewActions } from "./ConstructionReviewActions";
import { ConstructionDeletionControl } from "./ConstructionDeletionControl";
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

export function QsBatchesPanel({ projectId, scope }: ScopeProps) {
  const { t } = useI18n();
  const { has, isLoading } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const [comparison, setComparison] = useState<{ projectId: number; filters: ComparisonFilters }>();
  // Unsaved plan figures stay here so changing view or month keeps them.
  const [planEdits, setPlanEdits] = useState<PlanEdits>({});
  if (isLoading) return <PageLoading />;
  if (!has(ADMIN_PERMS.constructionQs)) return <PageError message={t("common.err.forbidden")} />;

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

function QsBatchList({ projectId, scope = "execute" }: ScopeProps) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { canManage, canApprove, canEditRow, canDeleteRow } = useConstructionActions(scope, {
    manage: ADMIN_PERMS.constructionQsCreate,
    supervisor: ADMIN_PERMS.constructionQsReview,
    approve: ADMIN_PERMS.constructionQsReview,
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
  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage("batchId");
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
  } = usePublishedProjectWbs(projectId);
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
  }, [page, recordId, readTotal, contractFilter, projectId, reload, t, uiError]);

  useEffect(() => {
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
  }, [projectId, t, toast, uiError]);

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

  const submit = async (row: ConstructionQsBatchResponse) => {
    try {
      await adminApi.submitConstructionQsBatch(projectId, row.id, row.rowVersion);
      setReload((value) => value + 1);
      toast({ title: t("construction.common.submitted") });
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.common.actionError")),
      });
    }
  };

  const decide = async (row: ConstructionQsBatchResponse, approved: boolean, reason: string) => {
    try {
      await adminApi.decideConstructionQsBatch(projectId, row.id, approved, reason, row.rowVersion);
      setReload((value) => value + 1);
      toast({ title: t("construction.cm.decisionSaved") });
      return true;
    } catch (cause) {
      toast({
        variant: "destructive",
        title: uiError(cause, t("construction.common.actionError")),
      });
      return false;
    }
  };

  return (
    <>
      {!recordId && (
        <ListPagination
          page={page}
          pageSize={constructionProjectPageSize}
          total={total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
      <section className="space-y-4">
        {contractFilter != null && (
          <div className="flex flex-wrap items-center justify-between gap-2 rounded-lg border bg-muted/30 p-3 text-sm">
            <span>
              {t("construction.qs.contract")}{" "}
              {referenceData.contracts.find((contract) => contract.id === contractFilter)
                ?.contractNumber ?? `#${contractFilter}`}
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
        )}
        <div className="flex justify-end">
          {canManage && (
            <Button onClick={openCreate} data-testid="qs-new">
              <Plus className="mr-2 h-4 w-4" />
              {t("construction.qs.new")}
            </Button>
          )}
        </div>
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
        ) : rows.length === 0 ? (
          <PageEmpty
            message={t(contractFilter != null ? "common.noResults" : "construction.qs.empty")}
            action={
              contractFilter != null
                ? undefined
                : canManage && (
                    <Button variant="outline" onClick={openCreate} data-testid="qs-empty-new">
                      <Plus className="mr-2 h-4 w-4" />
                      {t("construction.qs.new")}
                    </Button>
                  )
            }
          />
        ) : (
          <div className="grid gap-3.5 lg:grid-cols-2">
            {rows.map((row) => (
              <article
                ref={scrollToSource}
                id={`qs-${row.id}`}
                key={row.id}
                className={`space-y-3 rounded-xl border border-border/80 border-t-[3px] bg-card p-4 transition-shadow ${
                  row.status === "CmApproved"
                    ? "border-t-success/50"
                    : row.status === "CmRejected"
                      ? "border-t-danger/50"
                      : row.status === "PendingCmReview"
                        ? "border-t-warning/50"
                        : "border-t-border"
                }`}
                data-testid={`qs-row-${row.id}`}
              >
                <div className="flex items-start justify-between gap-3">
                  <div className="flex flex-wrap items-center gap-2">
                    <p className="font-mono text-sm font-semibold text-foreground">{row.code}</p>
                    <span
                      className={`inline-flex items-center rounded-md border px-2 py-0.5 text-[11px] font-medium ${
                        row.direction === "Upstream"
                          ? "border-info/30 bg-info-soft text-info-strong"
                          : "border-warning/30 bg-warning-soft text-warning-strong"
                      }`}
                    >
                      {t(`construction.qs.direction.${row.direction}`)}
                    </span>
                  </div>
                  <ConstructionStatusBadge tone={REVIEW_STATUS_TONE[row.status]}>
                    {t(`construction.status.${row.status}`)}
                  </ConstructionStatusBadge>
                </div>
                <dl className="grid grid-cols-2 gap-2.5 text-sm sm:grid-cols-3">
                  <div className="rounded-lg border border-border/60 bg-muted/15 px-2.5 py-2">
                    <dt className="text-[11px] font-medium text-muted-foreground">
                      {t("construction.qs.contract")}
                    </dt>
                    <dd className="mt-0.5 font-mono text-xs font-medium text-foreground">
                      {referenceData.contracts.find((contract) => contract.id === row.contractId)
                        ?.contractNumber ?? `#${row.contractId}`}
                    </dd>
                  </div>
                  <div className="rounded-lg border border-border/60 bg-muted/15 px-2.5 py-2">
                    <dt className="text-[11px] font-medium text-muted-foreground">
                      {t("construction.common.wbs")}
                    </dt>
                    <dd className="mt-0.5 font-mono text-xs font-medium text-foreground">
                      {row.wbsCode}
                    </dd>
                  </div>
                  <div className="rounded-lg border border-info/30 bg-info-soft px-2.5 py-2">
                    <dt className="text-[11px] font-medium text-info-strong">
                      {t("construction.qs.amount")}
                    </dt>
                    <dd className="mt-0.5 font-mono text-sm font-semibold tabular-nums text-foreground">
                      {formatNumber(row.certifiedAmount)}
                    </dd>
                  </div>
                  <div className="col-span-2 sm:col-span-3">
                    <dt className="text-[11px] font-medium text-muted-foreground">
                      {t("construction.qs.period")}
                    </dt>
                    <dd className="mt-0.5 font-mono text-xs text-foreground/85">
                      {formatDate(row.periodFrom, lang)} – {formatDate(row.periodTo, lang)}
                    </dd>
                  </div>
                </dl>
                <p className="text-sm text-foreground/90">{row.description}</p>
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
                {row.status === "Draft" && canManage && (
                  <div className="flex flex-wrap items-center gap-2">
                    <Button
                      size="sm"
                      disabled={!canEditRow(row.createdByUserId)}
                      onClick={() => void submit(row)}
                      data-testid={`qs-submit-${row.id}`}
                    >
                      <Send className="mr-2 h-4 w-4" />
                      {t("construction.common.submit")}
                    </Button>
                    <Button
                      size="sm"
                      variant="outline"
                      disabled={!canEditRow(row.createdByUserId)}
                      onClick={() => openEdit(row)}
                    >
                      <Pencil className="mr-2 h-4 w-4" />
                      {t("common.edit")}
                    </Button>
                    {!canEditRow(row.createdByUserId) && <BlockedNote reason="notCreator" />}
                  </div>
                )}
                {(row.status === "Draft" || row.status === "CmRejected") &&
                  canDeleteRow(row.createdByUserId) && (
                    <ConstructionDeletionControl
                      rowVersion={row.rowVersion}
                      getImpact={() =>
                        adminApi.getConstructionQsBatchDeletionImpact(projectId, row.id)
                      }
                      deleteRecord={(request) =>
                        adminApi.deleteConstructionQsBatch(projectId, row.id, request)
                      }
                      onDeleted={() => setReload((value) => value + 1)}
                    />
                  )}
                <ConstructionReviewActions
                  allowed={canApprove}
                  status={row.status}
                  createdByUserId={row.createdByUserId}
                  lastEditedByUserId={row.lastEditedByUserId}
                  onDecide={(approved, reason) => decide(row, approved, reason)}
                />
              </article>
            ))}
          </div>
        )}
      </section>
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
              {form.direction === "Downstream" && form.contractId && (
                <p className="text-xs text-muted-foreground">
                  {t("construction.qs.unitPriceVat", {
                    currency:
                      referenceData.contracts.find(
                        (contract) => contract.id === Number(form.contractId),
                      )?.currency ?? "",
                  })}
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
