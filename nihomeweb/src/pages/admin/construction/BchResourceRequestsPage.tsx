import { Link, useLocation } from "react-router-dom";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { ConstructionListPanel } from "./ConstructionListPanel";
import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  emptyConstructionListFilters,
  type ConstructionListFilters,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { ResourceApprovalHistory } from "@/components/admin/ResourceApprovalHistory";
import { ResourceApprovalDialog } from "@/components/admin/ResourceApprovalDialog";
import { usePermissions } from "@/hooks/usePermissions";
import type { QuoteApprovalChainStep } from "@/services/admin/types/quotes";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { FormEvent, useEffect, useState } from "react";
import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { ArrowLeft, Boxes, Pencil, Plus, Send } from "lucide-react";
import { ConstructionReviewActions } from "./ConstructionReviewActions";
import { ConstructionDeletionControl } from "./ConstructionDeletionControl";
import { type ScopeProps, useConstructionActions } from "./constructionScope";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { BOQ_USAGE_TONE, REVIEW_STATUS_TONE } from "./constructionStatus";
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
import { MaterialSampleWarnings } from "@/components/admin/MaterialSampleWarnings";
import {
  adminApi,
  type ConstructionResourceRequestResponse,
  type ConstructionResourceType,
  type ConstructionResourceReferenceDataResponse,
} from "@/services/adminApi";
import { formatDate, formatNumber } from "@/lib/displaySettings";

const TYPES: ConstructionResourceType[] = ["Material", "Equipment", "Labour"];
type UserOption = PersonIdentity & { userId: number; userName: string };
type BoqLineOption = ConstructionResourceReferenceDataResponse["boqLines"][number];

export function ResourceRequestsPanel({
  projectId,
  scope = "execute",
  detail,
}: ScopeProps & { detail?: { backUrl: string; projectLabel: string } }) {
  const location = useLocation();
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { canManage, canApprove, canEditRow, canDeleteRow, currentUserId } = useConstructionActions(
    scope,
    {
      manage: ADMIN_PERMS.constructionResourceRequestsCreate,
      supervisor: ADMIN_PERMS.constructionResourceRequestsReview,
      approve: ADMIN_PERMS.constructionResourceRequestsReview,
    },
  );
  const { has } = usePermissions();
  const canApproveResource = has(ADMIN_PERMS.constructionResourceRequestsApprove);
  const [resourceSubmission, setResourceSubmission] =
    useState<ConstructionResourceRequestResponse | null>(null);
  const [approvalCandidates, setApprovalCandidates] = useState<QuoteApprovalChainStep[] | null>(
    null,
  );
  const [approverIds, setApproverIds] = useState<Record<number, number>>({});
  const [approvalBusy, setApprovalBusy] = useState(false);
  const [approvalError, setApprovalError] = useState<string | null>(null);
  const returnState = (
    location.state as {
      constructionList?: {
        search: string;
        register?: string;
        filters?: ConstructionListFilters;
        page?: number;
      };
    } | null
  )?.constructionList;
  const restored = returnState?.register === "resourceWorkspace" ? returnState : undefined;
  const [listFilters, setListFilters] = useState(restored?.filters ?? emptyConstructionListFilters);
  const settledSearch = useDebouncedValue(listFilters.search.trim());
  const [rows, setRows] = useState<ConstructionResourceRequestResponse[]>([]);
  const { page, setPage, total, readTotal, recordId } = useConstructionProjectPage(
    "resourceId",
    restored?.page,
  );
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);
  const [open, setOpen] = useState(false);
  const [editing, setEditing] = useState<ConstructionResourceRequestResponse | null>(null);
  const [saving, setSaving] = useState(false);
  const [referencesLoading, setReferencesLoading] = useState(canManage);
  const [referencesError, setReferencesError] = useState<string | null>(null);
  const canOpenForm = canManage && !referencesLoading && !referencesError;
  const [siteUsers, setSiteUsers] = useState<UserOption[]>([]);
  const [procurementUsers, setProcurementUsers] = useState<UserOption[]>([]);
  const [boqLines, setBoqLines] = useState<BoqLineOption[]>([]);
  const {
    items: wbsItems,
    loading: wbsLoading,
    failed: wbsFailed,
    retry: retryWbs,
  } = usePublishedProjectWbs(projectId);
  const [form, setForm] = useState({
    type: "Material" as ConstructionResourceType,
    projectScheduleNodeId: "",
    wbsCode: "",
    needByDate: "",
    quantity: "",
    unit: "",
    reason: "",
    projectBoqLineId: "",
    responsibleSiteUserId: "",
    assignedProcurementUserId: "",
  });

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void adminApi
      .listConstructionResourceRequests(projectId, {
        page,
        recordId,
        search: settledSearch || undefined,
        status: listFilters.status || undefined,
        resourceType: listFilters.resourceType || undefined,
      })
      .then((response) => {
        if (!active) return;
        readTotal(response.headers["x-total-count"]);
        setRows(response.data);
      })
      .catch((cause) => active && setError(uiError(cause, t("construction.resource.loadError"))))
      .finally(() => active && setLoading(false));
    return () => {
      active = false;
    };
  }, [
    page,
    recordId,
    readTotal,
    projectId,
    reload,
    t,
    uiError,
    settledSearch,
    listFilters.status,
    listFilters.resourceType,
  ]);

  useEffect(() => {
    if (!canManage) return;
    let active = true;
    setReferencesLoading(true);
    setReferencesError(null);
    void adminApi
      .getConstructionResourceReferenceData(projectId)
      .then(({ data }) => {
        if (!active) return;
        setSiteUsers(data.siteUsers);
        setProcurementUsers(data.procurementUsers);
        setBoqLines(data.boqLines);
      })
      .catch((cause) => {
        if (active) setReferencesError(uiError(cause, t("construction.resource.loadError")));
      })
      .finally(() => {
        if (active) setReferencesLoading(false);
      });
    return () => {
      active = false;
    };
  }, [canManage, projectId, reload, t, uiError]);

  const selectedBoqLine = boqLines.find((line) => String(line.id) === form.projectBoqLineId);
  const unit = selectedBoqLine?.unit ?? (form.type === "Material" ? "" : form.unit);
  const resourceError = (cause: unknown, fallback: string) => {
    const message = uiError(cause, fallback);
    return message === "construction.resource.boqUnitMismatch"
      ? t("construction.resource.boqUnitMismatch")
      : message;
  };

  const emptyForm = () => ({
    type: "Material" as ConstructionResourceType,
    projectScheduleNodeId: "",
    wbsCode: "",
    needByDate: "",
    quantity: "",
    unit: "",
    reason: "",
    projectBoqLineId: "",
    responsibleSiteUserId: "",
    assignedProcurementUserId: "",
  });

  const openCreate = () => {
    setEditing(null);
    setForm(emptyForm());
    setOpen(true);
  };

  const openEdit = (row: ConstructionResourceRequestResponse) => {
    setEditing(row);
    setForm({
      type: row.type,
      projectScheduleNodeId: row.projectScheduleNodeId ?? "",
      wbsCode: row.wbsCode,
      needByDate: row.needByDate.slice(0, 10),
      quantity:
        row.type === "Material" &&
        boqLines.some((line) => line.id === row.projectBoqLineId && line.unit !== row.unit)
          ? ""
          : String(row.quantity),
      unit: row.unit,
      reason: row.reason,
      projectBoqLineId: row.projectBoqLineId ? String(row.projectBoqLineId) : "",
      responsibleSiteUserId: row.responsibleSiteUserId ? String(row.responsibleSiteUserId) : "",
      assignedProcurementUserId: row.assignedProcurementUserId
        ? String(row.assignedProcurementUserId)
        : "",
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
    if (
      form.type === "Material" &&
      (!form.projectBoqLineId || !form.responsibleSiteUserId || !form.assignedProcurementUserId)
    ) {
      toast({
        variant: "destructive",
        title: t("construction.resource.materialReferencesRequired"),
      });
      return;
    }
    const body = {
      type: form.type,
      projectScheduleNodeId: form.projectScheduleNodeId || null,
      wbsCode: selectedWbs?.wbsCode ?? editing?.wbsCode ?? "",
      needByDate: form.needByDate,
      quantity: Number(form.quantity),
      unit: unit.trim(),
      reason: form.reason.trim(),
      projectBoqLineId: form.projectBoqLineId ? Number(form.projectBoqLineId) : null,
      responsibleSiteUserId: form.responsibleSiteUserId ? Number(form.responsibleSiteUserId) : null,
      assignedProcurementUserId: form.assignedProcurementUserId
        ? Number(form.assignedProcurementUserId)
        : null,
    };
    setSaving(true);
    try {
      if (editing) {
        await adminApi.updateConstructionResourceRequest(projectId, editing.id, {
          ...body,
          rowVersion: editing.rowVersion,
        });
        toast({ title: t("construction.common.updated") });
      } else {
        await adminApi.createConstructionResourceRequest(projectId, body);
        toast({ title: t("construction.resource.created") });
      }
      setOpen(false);
      setEditing(null);
      setForm(emptyForm());
      setReload((value) => value + 1);
    } catch (cause) {
      toast({
        variant: "destructive",
        title: resourceError(cause, t("construction.resource.saveError")),
      });
    } finally {
      setSaving(false);
    }
  };

  const openSubmit = async (row: ConstructionResourceRequestResponse) => {
    setApprovalBusy(true);
    try {
      const { data } = await adminApi.constructionResourceApprovalCandidates(projectId, row.id);
      setResourceSubmission(row);
      setApprovalCandidates(data);
      setApproverIds({});
      setApprovalError(null);
    } catch (cause) {
      toast({
        variant: "destructive",
        title: resourceError(cause, t("construction.common.actionError")),
      });
    } finally {
      setApprovalBusy(false);
    }
  };

  const submit = async () => {
    if (!resourceSubmission || !approvalCandidates) return;
    setApprovalBusy(true);
    try {
      await adminApi.submitConstructionResourceRequest(
        projectId,
        resourceSubmission.id,
        resourceSubmission.rowVersion,
        approvalCandidates.map((step) => approverIds[step.order]),
      );
      setApprovalCandidates(null);
      setResourceSubmission(null);
      setReload((value) => value + 1);
      toast({ title: t("construction.status.PendingResourceSiteCheck") });
    } catch (cause) {
      setApprovalError(resourceError(cause, t("construction.common.actionError")));
    } finally {
      setApprovalBusy(false);
    }
  };

  const review = async (
    row: ConstructionResourceRequestResponse,
    stage: "site-check" | "decision",
    approved: boolean,
    reason: string,
  ) => {
    try {
      await adminApi.reviewConstructionResourceApproval(
        projectId,
        row.id,
        row.rowVersion,
        stage,
        approved,
        reason,
      );
      setReload((value) => value + 1);
      toast({
        title: t(approved ? "construction.common.updated" : "procurement.request.returned"),
      });
      return true;
    } catch (cause) {
      toast({
        variant: "destructive",
        title: resourceError(cause, t("construction.common.actionError")),
      });
      return false;
    }
  };

  const decide = async (
    row: ConstructionResourceRequestResponse,
    approved: boolean,
    reason: string,
  ) => {
    try {
      await adminApi.decideConstructionResourceRequest(
        projectId,
        row.id,
        approved,
        reason,
        row.rowVersion,
      );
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

  function recordLink(id: number) {
    const params = new URLSearchParams(location.search);
    params.set("projectId", String(projectId));
    params.set("resourceId", String(id));
    return `?${params.toString()}`;
  }

  const renderStatus = (row: ConstructionResourceRequestResponse) => (
    <ConstructionStatusBadge tone={REVIEW_STATUS_TONE[row.status]}>
      {t(`construction.status.${row.status}`)}
    </ConstructionStatusBadge>
  );

  const renderBoqStatus = (row: ConstructionResourceRequestResponse) => (
    <>
      {row.boqUsageLevel && row.boqUsageLevel !== "Normal" && (
        <ConstructionStatusBadge tone={BOQ_USAGE_TONE[row.boqUsageLevel]}>
          {row.boqUsageLevel === "Red"
            ? t("construction.resource.boqUsage.OverLimit")
            : t(`construction.resource.boqUsage.${row.boqUsageLevel}`)}
        </ConstructionStatusBadge>
      )}
    </>
  );

  const renderHistory = (row: ConstructionResourceRequestResponse) => (
    <div className="space-y-2">
      <MaterialSampleWarnings
        projectId={projectId}
        lines={[{ warnings: row.materialSampleWarnings }]}
      />
      <ResourceApprovalHistory entries={row.approvalHistory} statusPrefix="construction.status" />
      {row.approvalSteps?.map((step) => (
        <p key={step.order} className="text-sm text-muted-foreground">
          {step.name} · {step.approverName}
        </p>
      ))}
      {row.cmDecisionReason && (
        <p className="text-sm text-muted-foreground">{row.cmDecisionReason}</p>
      )}
      {row.submittedAmount != null && (
        <p className="text-sm text-muted-foreground">
          {t("construction.resource.submittedAmount", {
            amount: formatNumber(row.submittedAmount),
          })}
          {row.submittedWithoutPrice && (
            <span className="ml-2 font-medium">
              {t("construction.resource.submittedWithoutPrice")}
            </span>
          )}
        </p>
      )}
    </div>
  );

  const renderActions = (row: ConstructionResourceRequestResponse) => (
    <div className="flex flex-wrap items-center gap-2">
      {["Draft", "ResourceReturned", "CmRejected"].includes(row.status) && canManage && (
        <>
          <Button
            size="sm"
            disabled={row.createdByUserId !== currentUserId || approvalBusy}
            onClick={() => void openSubmit(row)}
            data-testid={`resource-submit-${row.id}`}
          >
            <Send className="mr-2 h-3.5 w-3.5" />
            {t("construction.common.submit")}
          </Button>
          <Button
            size="sm"
            variant="outline"
            disabled={!canOpenForm || !canEditRow(row.createdByUserId)}
            onClick={() => openEdit(row)}
          >
            <Pencil className="mr-2 h-3.5 w-3.5" />
            {t("common.edit")}
          </Button>
          {!canEditRow(row.createdByUserId) && <BlockedNote reason="notCreator" />}
        </>
      )}
      {(row.status === "Draft" || row.status === "CmRejected") &&
        canDeleteRow(row.createdByUserId) && (
          <ConstructionDeletionControl
            rowVersion={row.rowVersion}
            getImpact={() =>
              adminApi.getConstructionResourceRequestDeletionImpact(projectId, row.id)
            }
            deleteRecord={(request) =>
              adminApi.deleteConstructionResourceRequest(projectId, row.id, request)
            }
            onDeleted={() => setReload((value) => value + 1)}
          />
        )}
      <ConstructionReviewActions
        allowed={Boolean(row.canSiteCheck || row.canReturnFromSiteCheck)}
        allowApprove={Boolean(row.canSiteCheck)}
        allowOwnReturn={Boolean(row.canReturnFromSiteCheck)}
        status={row.status}
        pendingStatus="PendingResourceSiteCheck"
        createdByUserId={row.createdByUserId}
        lastEditedByUserId={row.lastEditedByUserId}
        step="site"
        onDecide={(approved, reason) => review(row, "site-check", approved, reason)}
      />
      <ConstructionReviewActions
        allowed={Boolean(row.canWithdrawFromApproval && canManage)}
        allowApprove={false}
        allowOwnReturn
        returnLabelKey="procurement.request.withdraw"
        status={row.status}
        pendingStatus="PendingResourceApproval"
        createdByUserId={row.createdByUserId}
        onDecide={(_, reason) => review(row, "site-check", false, reason)}
      />
      <ConstructionReviewActions
        allowed={canApproveResource && row.approvalSteps?.[1]?.approverUserId === currentUserId}
        status={row.status}
        pendingStatus="PendingResourceApproval"
        createdByUserId={row.createdByUserId}
        lastEditedByUserId={row.lastEditedByUserId}
        onDecide={(approved, reason) => review(row, "decision", approved, reason)}
      />
      <ConstructionReviewActions
        allowed={canApprove}
        status={row.status}
        createdByUserId={row.createdByUserId}
        lastEditedByUserId={row.lastEditedByUserId}
        onDecide={(approved, reason) => decide(row, approved, reason)}
      />
    </div>
  );

  const resourceList = (
    <>
      {referencesError && (
        <PageError message={referencesError} onRetry={() => setReload((value) => value + 1)} />
      )}
      {loading ? (
        <PageLoading />
      ) : error ? (
        <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
      ) : rows.length === 0 ? (
        <PageEmpty
          message={t(
            listFilters.search || listFilters.status || listFilters.resourceType
              ? "construction.common.emptyFiltered"
              : "construction.resource.empty",
          )}
        />
      ) : (
        <div className="overflow-hidden">
          <div
            className="hidden border-b border-border/80 bg-workspace/65 px-4 py-2.5 text-xs font-medium text-muted-foreground lg:grid lg:grid-cols-[minmax(0,2.2fr)_minmax(0,1fr)_minmax(0,0.9fr)_minmax(0,0.9fr)_minmax(0,1.2fr)_minmax(0,1fr)] lg:gap-3"
            aria-hidden
          >
            <span>{t("construction.resource.reason")}</span>
            <span>{t("construction.common.wbs")}</span>
            <span>{t("construction.resource.needBy")}</span>
            <span>{t("construction.resource.quantity")}</span>
            <span>{t("construction.resource.handoff")}</span>
            <span className="text-right">{t("common.status")}</span>
          </div>
          <div className="divide-y divide-border/80">
            {rows.map((row) => (
              <article
                key={row.id}
                className="space-y-2.5 px-4 py-3 transition-colors hover:bg-workspace/45"
                data-testid={`resource-row-${row.id}`}
              >
                <div className="grid gap-2.5 lg:grid-cols-[minmax(0,2.2fr)_minmax(0,1fr)_minmax(0,0.9fr)_minmax(0,0.9fr)_minmax(0,1.2fr)_minmax(0,1fr)] lg:items-center lg:gap-3">
                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <Link
                        to={recordLink(row.id)}
                        state={{
                          constructionList: {
                            register: "resourceWorkspace",
                            search: location.search,
                            filters: listFilters,
                            page,
                          },
                        }}
                        className="rounded-md border border-warning/30 bg-warning-soft px-1.5 py-0.5 font-mono text-[11px] font-semibold text-warning-strong underline-offset-2 hover:underline"
                      >
                        {row.code}
                      </Link>
                      <span className="rounded-md border border-border/70 bg-muted/50 px-1.5 py-0.5 text-[11px] font-medium text-muted-foreground">
                        {t(`construction.resource.type.${row.type}`)}
                      </span>
                    </div>
                    <p className="mt-1 text-[13px] text-foreground/90">{row.reason}</p>
                  </div>
                  <div className="min-w-0 text-xs">
                    <span className="text-muted-foreground lg:hidden">
                      {t("construction.common.wbs")}:{" "}
                    </span>
                    <span className="rounded bg-muted px-1.5 py-0.5 font-mono text-[11px] font-medium text-foreground">
                      {row.wbsCode}
                    </span>
                  </div>
                  <div className="whitespace-nowrap text-xs tabular-nums">
                    <span className="text-muted-foreground lg:hidden">
                      {t("construction.resource.needBy")}:{" "}
                    </span>
                    <span>{formatDate(row.needByDate, lang)}</span>
                  </div>
                  <div className="whitespace-nowrap text-xs font-medium tabular-nums">
                    <span className="font-normal text-muted-foreground lg:hidden">
                      {t("construction.resource.quantity")}:{" "}
                    </span>
                    <span>
                      {formatNumber(row.quantity)} {row.unit}
                    </span>
                  </div>
                  <div className="min-w-0 text-xs text-muted-foreground">
                    <span className="lg:hidden">{t("construction.resource.handoff")}: </span>
                    <span>
                      {t(
                        `construction.handoff.${row.suppliedAt ? "Supplied" : row.procurementContractId ? "ContractLinked" : row.handoffStatus}`,
                      )}
                    </span>
                  </div>
                  <div className="flex flex-wrap gap-1 lg:justify-end">
                    {renderStatus(row)}
                    {renderBoqStatus(row)}
                  </div>
                </div>
                {renderHistory(row)}
                {renderActions(row)}
              </article>
            ))}
          </div>
        </div>
      )}
    </>
  );

  const row = rows[0];
  const detailContent = detail && (
    <div className="space-y-4" data-testid="construction-resource-detail">
      <section className="erp-surface space-y-4 rounded-xl border border-t-[3px] border-t-warning bg-card p-4 sm:p-5">
        <Link
          to={returnState ? { search: returnState.search } : detail.backUrl}
          state={returnState ? location.state : undefined}
          className="inline-flex min-h-9 items-center gap-2 text-sm text-muted-foreground underline-offset-4 hover:underline"
        >
          <ArrowLeft aria-hidden className="h-4 w-4 shrink-0" />
          {t("common.back")} · {detail.projectLabel}
        </Link>
        {row && !loading && !error && (
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <h1 className="flex flex-wrap items-baseline gap-2 break-words text-xl font-semibold">
                <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-1 font-mono text-sm text-warning-strong">
                  {row.code}
                </span>
                {row.reason}
              </h1>
              <div className="mt-2 flex flex-wrap gap-2">
                {renderStatus(row)}
                {renderBoqStatus(row)}
              </div>
            </div>
            {renderActions(row)}
          </div>
        )}
      </section>
      {referencesError && (
        <PageError message={referencesError} onRetry={() => setReload((value) => value + 1)} />
      )}
      {loading ? (
        <PageLoading />
      ) : error ? (
        <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
      ) : row ? (
        <>
          <dl className="erp-surface grid grid-cols-2 gap-4 rounded-xl border bg-card p-4 sm:grid-cols-3 xl:grid-cols-5">
            {[
              [t("construction.resource.type"), t(`construction.resource.type.${row.type}`)],
              [t("construction.common.wbs"), row.wbsCode],
              [t("construction.resource.needBy"), formatDate(row.needByDate, lang)],
              [t("construction.resource.quantity"), `${formatNumber(row.quantity)} ${row.unit}`],
              [
                t("construction.resource.handoff"),
                t(
                  `construction.handoff.${row.suppliedAt ? "Supplied" : row.procurementContractId ? "ContractLinked" : row.handoffStatus}`,
                ),
              ],
            ].map(([label, value]) => (
              <div key={label} className="min-w-0">
                <dt className="text-xs text-muted-foreground">{label}</dt>
                <dd className="mt-1 break-words text-sm font-medium">{value || "—"}</dd>
              </div>
            ))}
          </dl>
          {Boolean(
            row.materialSampleWarnings?.length ||
            row.approvalHistory?.length ||
            row.approvalSteps?.length ||
            row.cmDecisionReason ||
            row.submittedAmount != null,
          ) && <div className="rounded-xl border bg-card p-4">{renderHistory(row)}</div>}
        </>
      ) : (
        <PageEmpty message={t("common.err.notFoundOrNoAccess")} />
      )}
    </div>
  );

  return (
    <>
      {detail ? (
        detailContent
      ) : (
        <ConstructionListPanel
          filters={listFilters}
          onChange={(next) => {
            setPage(1);
            setListFilters(next);
          }}
          statuses={Object.keys(REVIEW_STATUS_TONE)}
          statusPrefix="construction.status"
          resourceTypes={["Material", "Equipment", "Labour"]}
          tools={
            canManage && (
              <Button onClick={openCreate} disabled={!canOpenForm} data-testid="resource-new">
                <Plus className="mr-2 h-4 w-4" />
                {t("construction.resource.new")}
              </Button>
            )
          }
          footer={
            <ListPagination
              page={page}
              pageSize={constructionProjectPageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          }
        >
          {resourceList}
        </ConstructionListPanel>
      )}
      <ResourceApprovalDialog
        approvalCandidates={approvalCandidates}
        approverIds={approverIds}
        setApproverIds={setApproverIds}
        submit={() => void submit()}
        busy={approvalBusy}
        onClose={() => setApprovalCandidates(null)}
        formError={approvalError}
      />
      <Dialog open={open} onOpenChange={setOpen}>
        <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-xl">
          <form onSubmit={save} className="space-y-4">
            <DialogHeader>
              <DialogTitle className="flex items-center gap-2">
                <Boxes className="h-5 w-5" />
                {t(editing ? "common.edit" : "construction.resource.new")}
              </DialogTitle>
            </DialogHeader>
            <div className="grid gap-4 sm:grid-cols-2">
              <FieldScope className="space-y-1.5">
                <Label>{t("construction.resource.type")}</Label>
                <Select
                  value={form.type}
                  onValueChange={(value) =>
                    setForm({
                      ...form,
                      type: value as ConstructionResourceType,
                      quantity: "",
                      unit: "",
                      projectBoqLineId: "",
                    })
                  }
                >
                  <SelectTrigger data-testid="resource-type">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {TYPES.map((type) => (
                      <SelectItem key={type} value={type}>
                        {t(`construction.resource.type.${type}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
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
                <Label htmlFor="resource-date">{t("construction.resource.needBy")}</Label>
                <Input
                  id="resource-date"
                  type="date"
                  required
                  value={form.needByDate}
                  onChange={(e) => setForm({ ...form, needByDate: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="resource-quantity">{t("construction.resource.quantity")}</Label>
                <Input
                  id="resource-quantity"
                  type="number"
                  required
                  min="0.000001"
                  step="any"
                  value={form.quantity}
                  onChange={(e) => setForm({ ...form, quantity: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="resource-unit">{t("construction.resource.unit")}</Label>
                <Input
                  id="resource-unit"
                  required
                  maxLength={50}
                  readOnly={form.type === "Material" || Boolean(selectedBoqLine)}
                  value={unit}
                  onChange={(e) => setForm({ ...form, unit: e.target.value })}
                />
              </div>
              <div className="space-y-1.5">
                <Label htmlFor="resource-boq">{t("construction.resource.boqLine")}</Label>
                <Select
                  required={form.type === "Material"}
                  value={form.projectBoqLineId}
                  onValueChange={(value) => {
                    const next = boqLines.find((line) => String(line.id) === value);
                    setForm({
                      ...form,
                      projectBoqLineId: value,
                      quantity: unit && next?.unit !== unit ? "" : form.quantity,
                    });
                  }}
                >
                  <SelectTrigger id="resource-boq" data-testid="resource-boq-line">
                    <SelectValue placeholder={t("construction.resource.boqLine")} />
                  </SelectTrigger>
                  <SelectContent>
                    {boqLines.map((line) => (
                      <SelectItem key={line.id} value={String(line.id)}>
                        {line.itemCode} · {line.description}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                {form.type === "Material" && selectedBoqLine && (
                  <p
                    className={
                      Number(form.quantity) > selectedBoqLine.remainingQuantity
                        ? "text-sm text-destructive"
                        : "text-sm text-muted-foreground"
                    }
                    data-testid="resource-boq-remaining"
                  >
                    {t(
                      Number(form.quantity) > selectedBoqLine.remainingQuantity
                        ? "construction.resource.boqExceeded"
                        : "construction.resource.boqRemaining",
                      {
                        remaining: formatNumber(selectedBoqLine.remainingQuantity),
                        approved: formatNumber(selectedBoqLine.approvedQuantity),
                        unit: selectedBoqLine.unit,
                      },
                    )}
                  </p>
                )}
              </div>
              {form.type === "Material" && (
                <>
                  <UserSelect
                    id="resource-site-user"
                    label={t("procurement.field.responsibleSite")}
                    value={form.responsibleSiteUserId}
                    users={siteUsers}
                    onChange={(value) => setForm({ ...form, responsibleSiteUserId: value })}
                  />
                  <UserSelect
                    id="resource-procurement-user"
                    label={t("procurement.field.procurementOwner")}
                    value={form.assignedProcurementUserId}
                    users={procurementUsers}
                    onChange={(value) => setForm({ ...form, assignedProcurementUserId: value })}
                  />
                </>
              )}
              <div className="space-y-1.5 sm:col-span-2">
                <Label htmlFor="resource-reason">{t("construction.resource.reason")}</Label>
                <Textarea
                  id="resource-reason"
                  required
                  maxLength={2000}
                  value={form.reason}
                  onChange={(e) => setForm({ ...form, reason: e.target.value })}
                />
              </div>
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setOpen(false)}>
                {t("common.cancel")}
              </Button>
              <Button type="submit" disabled={saving} data-testid="resource-save">
                {t("common.save")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </>
  );
}

function UserSelect({
  id,
  label,
  value,
  users,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  users: UserOption[];
  onChange: (value: string) => void;
}) {
  const { t } = useI18n();
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      <SearchableSelect
        required
        id={id}
        data-testid={id}
        ariaLabel={label}
        value={value}
        onChange={onChange}
        placeholder={label}
        options={users.map((user) => personOption(user, t))}
      />
    </div>
  );
}
