import {
  ArchivedBadge,
  RecordArchiveInfo,
  RecordArchiveViews,
  SiteRecordArchiveActions,
} from "@/components/admin/RecordArchive";
import { siteOperationsArchiveApi } from "@/services/admin/constructionApi";
import { saveBlob } from "@/lib/boqWorkbook";
import { Link, useLocation, useNavigate } from "react-router-dom";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { ConstructionListPanel } from "./ConstructionListPanel";
import { ListPagination } from "@/components/admin/ListPagination";
import {
  constructionProjectPageSize,
  emptyConstructionListFilters,
  type ConstructionListFilters,
  useConstructionProjectPage,
} from "./useConstructionProjectPage";
import { LateRequestNote } from "@/components/admin/LateRequestNote";
import { ResourceApprovalHistory } from "@/components/admin/ResourceApprovalHistory";
import { ResourceRequestRecord } from "./ResourceRequestRecord";
import { ResourceSubmissionDialogs } from "@/components/admin/ResourceSubmissionDialogs";
import { WaitingForVariationBadge } from "@/components/admin/WaitingForVariationBadge";
import { usePermissions } from "@/hooks/usePermissions";
import { useResourceSubmission } from "@/hooks/useResourceSubmission";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { FormEvent, useEffect, useState } from "react";
import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { ArrowLeft, Boxes, Pencil, Plus, Send } from "lucide-react";
import { ConstructionReviewActions } from "./ConstructionReviewActions";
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
const EDITABLE_STATUSES = ["Draft", "ResourceReturned", "CmRejected"];
type UserOption = PersonIdentity & { userId: number; userName: string };
const emptyLine = () => ({
  id: undefined as number | undefined,
  projectBoqLineId: "",
  quantity: "",
  unit: "",
  location: "",
  note: "",
});

type BoqLineOption = ConstructionResourceReferenceDataResponse["boqLines"][number];

export function ResourceRequestsPanel({
  projectId,
  scope = "execute",
  detail,
}: ScopeProps & { detail?: { backUrl: string; projectLabel: string } }) {
  const location = useLocation();
  const navigate = useNavigate();
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { canManage, canApprove, canEditRow, currentUserId } = useConstructionActions(scope, {
    manage: ADMIN_PERMS.constructionResourceRequestsCreate,
    supervisor: ADMIN_PERMS.constructionResourceRequestsReview,
    approve: ADMIN_PERMS.constructionResourceRequestsReview,
  });
  const { has } = usePermissions();
  const canApproveResource = has(ADMIN_PERMS.constructionResourceRequestsApprove);
  const returnState = (
    location.state as {
      constructionList?: {
        search: string;
        register?: string;
        filters?: ConstructionListFilters;
        page?: number;
        archived?: boolean;
      };
    } | null
  )?.constructionList;
  const restored = returnState?.register === "resourceWorkspace" ? returnState : undefined;
  const [archived, setArchived] = useState(restored?.archived ?? false);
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
  // The record page's last known state: from the latest read or archive action, so a pending or failed
  // reload does not change it.
  const [knownArchived, setKnownArchived] = useState<boolean>();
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
    lines: [emptyLine()],
    reason: "",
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
        archived: archived || undefined,
        search: settledSearch || undefined,
        status: listFilters.status || undefined,
        resourceType: listFilters.resourceType || undefined,
      })
      .then((response) => {
        if (!active) return;
        readTotal(response.headers["x-total-count"]);
        setRows(response.data);
        // A deleted record is gone from the response and keeps its last state.
        if (response.data.length > 0) setKnownArchived(Boolean(response.data[0].archivedAt));
      })
      .catch((cause) => active && setError(uiError(cause, t("construction.resource.loadError"))))
      .finally(() => active && setLoading(false));
    return () => {
      active = false;
    };
  }, [
    archived,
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

  const selectedWbs = wbsItems.find((item) => item.nodeId === form.projectScheduleNodeId);
  const updateLine = (index: number, changes: Partial<ReturnType<typeof emptyLine>>) =>
    setForm((current) => ({
      ...current,
      lines: current.lines.map((line, position) =>
        position === index ? { ...line, ...changes } : line,
      ),
    }));

  const resourceError = (cause: unknown, fallback: string) => {
    const message = uiError(cause, fallback);
    return message.startsWith("construction.resource.") ? t(message) : message;
  };

  const emptyForm = () => ({
    type: "Material" as ConstructionResourceType,
    projectScheduleNodeId: "",
    wbsCode: "",
    needByDate: "",
    lines: [emptyLine()],
    reason: "",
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
      lines: row.lines.map((line) => ({
        id: line.id,
        projectBoqLineId: line.projectBoqLineId ? String(line.projectBoqLineId) : "",
        quantity: String(line.quantity),
        unit: line.unit,
        location: line.location ?? "",
        note: line.note ?? "",
      })),
      reason: row.reason,
      responsibleSiteUserId: row.responsibleSiteUserId ? String(row.responsibleSiteUserId) : "",
      assignedProcurementUserId: row.assignedProcurementUserId
        ? String(row.assignedProcurementUserId)
        : "",
    });
    setOpen(true);
  };

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (saving) return;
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
      (!form.responsibleSiteUserId || !form.assignedProcurementUserId)
    ) {
      toast({
        variant: "destructive",
        title: t("construction.resource.materialReferencesRequired"),
      });
      return;
    }
    const unitless = form.lines
      .map((line) => boqLines.find((option) => String(option.id) === line.projectBoqLineId))
      .find((option) => option && !option.unit.trim());
    if (unitless) {
      toast({
        variant: "destructive",
        title: t("boqWorkbook.error.lineUnitMissing", { line: unitless.description }),
      });
      return;
    }
    const body = {
      type: form.type,
      projectScheduleNodeId: form.projectScheduleNodeId || null,
      wbsCode: selectedWbs?.wbsCode ?? editing?.wbsCode ?? "",
      needByDate: form.needByDate,
      lines: form.lines.map((line, sortOrder) => ({
        ...line,
        projectBoqLineId: line.projectBoqLineId ? Number(line.projectBoqLineId) : null,
        quantity: Number(line.quantity),
        unit: line.unit.trim(),
        sortOrder,
      })),
      reason: form.reason.trim(),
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

  const submission = useResourceSubmission<ConstructionResourceRequestResponse>({
    editableStatuses: EDITABLE_STATUSES,
    successKey: "construction.status.PendingResourceSiteCheck",
    siteCheckNoApproverKey: "procurement.request.noSiteCheckApprover",
    errorMessage: (cause) => resourceError(cause, t("construction.common.actionError")),
    onSuccess: () => setReload((value) => value + 1),
    onConflict: () => setReload((value) => value + 1),
  });

  const openSubmit = (row: ConstructionResourceRequestResponse) => {
    void submission.open({
      lineCount: 1,
      preview:
        row.type === "Material"
          ? () => adminApi.constructionResourceBoqExcess(projectId, row.id)
          : undefined,
      candidates: () => adminApi.constructionResourceApprovalCandidates(projectId, row.id),
      sentLessThanRequested: (response) =>
        row.lines.some(
          (line) =>
            (response.lines.find((sent) => sent.id === line.id)?.quantity ?? 0) < line.quantity,
        ),
      submit: (approvers, confirmed, lateReason) =>
        adminApi.submitConstructionResourceRequest(
          projectId,
          row.id,
          row.rowVersion,
          approvers,
          confirmed,
          lateReason,
        ),
    });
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
    <span className="inline-flex flex-wrap items-center gap-2">
      <ConstructionStatusBadge tone={REVIEW_STATUS_TONE[row.status]}>
        {t(`construction.status.${row.status}`)}
      </ConstructionStatusBadge>
      <ArchivedBadge record={row} />
      {row.waitingForVariation && <WaitingForVariationBadge sourceCode={row.waitingSourceCode} />}
    </span>
  );

  const renderBoqStatus = (row: ConstructionResourceRequestResponse) => (
    <>
      {!row.waitingForVariation && row.boqUsageLevel && row.boqUsageLevel !== "Normal" && (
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
      {!row.archivedAt && (
        <MaterialSampleWarnings
          projectId={projectId}
          lines={[{ warnings: row.materialSampleWarnings }]}
        />
      )}
      <LateRequestNote entries={row.approvalHistory} />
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

  // In the list the page action is the one filled button; a record's own page leads with submit.
  const archiveActions = (row: ConstructionResourceRequestResponse, showArchivedInfo = true) => (
    <SiteRecordArchiveActions
      record={row}
      name={row.code}
      api={siteOperationsArchiveApi(projectId, "resource-requests")}
      module="construction.resource-request"
      showArchivedInfo={showArchivedInfo}
      onChanged={(change) => {
        setKnownArchived(change !== "restored");
        setReload((value) => value + 1);
      }}
    />
  );

  const renderActions = (row: ConstructionResourceRequestResponse, inList = false) => (
    <div className="flex flex-wrap items-center gap-2">
      {!row.archivedAt && (
        <>
          {EDITABLE_STATUSES.includes(row.status) && canManage && (
            <>
              <Button
                size="sm"
                variant={inList ? "outline" : "default"}
                disabled={row.createdByUserId !== currentUserId || submission.busy}
                onClick={() => openSubmit(row)}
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
              {!canEditRow(row.createdByUserId) ? (
                <BlockedNote reason="notCreator" />
              ) : (
                row.createdByUserId !== currentUserId && (
                  <p className="w-full text-xs text-muted-foreground">
                    {t("construction.resource.onlyCreatorSubmits")}
                  </p>
                )
              )}
            </>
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
            decisionNote={<LateRequestNote entries={row.approvalHistory} />}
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
            decisionNote={<LateRequestNote entries={row.approvalHistory} />}
            onDecide={(_, reason) => review(row, "site-check", false, reason)}
          />
          <ConstructionReviewActions
            allowed={canApproveResource && row.approvalSteps?.[1]?.approverUserId === currentUserId}
            status={row.status}
            pendingStatus="PendingResourceApproval"
            createdByUserId={row.createdByUserId}
            lastEditedByUserId={row.lastEditedByUserId}
            decisionNote={<LateRequestNote entries={row.approvalHistory} />}
            onDecide={(approved, reason) => review(row, "decision", approved, reason)}
          />
          <ConstructionReviewActions
            allowed={canApprove}
            status={row.status}
            createdByUserId={row.createdByUserId}
            lastEditedByUserId={row.lastEditedByUserId}
            onDecide={(approved, reason) => decide(row, approved, reason)}
          />
        </>
      )}
      {archiveActions(row)}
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
              : archived
                ? "recordArchive.empty"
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
            <span>{t("construction.resource.lineCount")}</span>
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
                            archived,
                          },
                        }}
                        className="rounded-md border border-warning/30 bg-warning-soft px-1.5 py-0.5 font-mono text-[11px] font-semibold text-warning-strong underline-offset-2 hover:underline"
                      >
                        {row.code}
                      </Link>
                      <span className="text-xs font-medium text-muted-foreground">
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
                      {t("construction.resource.lineCount")}:{" "}
                    </span>
                    <span>{formatNumber(row.lines.length)}</span>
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
                {row.archivedAt && (
                  <div className="flex flex-col gap-2 lg:flex-row lg:items-start lg:justify-between">
                    <div className="min-w-0">
                      <RecordArchiveInfo record={row} />
                    </div>
                    <div className="flex shrink-0 flex-wrap gap-2 empty:hidden lg:justify-end">
                      {archiveActions(row, false)}
                    </div>
                  </div>
                )}
                {renderHistory(row)}
                {!row.archivedAt && renderActions(row, true)}
              </article>
            ))}
          </div>
        </div>
      )}
    </>
  );

  const row = rows[0];
  // Back goes to the list that holds the request now, also after archiving or restoring it here.
  // A list with no archived view, such as Browse, cannot show an archived one.
  const archivedParams =
    detail && knownArchived && !restored ? new URLSearchParams(detail.backUrl) : undefined;
  archivedParams?.delete("browse");
  const movedList =
    restored && knownArchived !== undefined && knownArchived !== Boolean(restored.archived)
      ? { ...restored, archived: knownArchived, page: 1 }
      : archivedParams && {
          register: "resourceWorkspace",
          search: `?${archivedParams.toString()}`,
          archived: true,
        };
  const backState = movedList ? { constructionList: movedList } : location.state;
  const backSearch = movedList?.search ?? returnState?.search;
  const [exporting, setExporting] = useState(false);
  const exportSlip = async (request: ConstructionResourceRequestResponse) => {
    setExporting(true);
    try {
      const { data } = await adminApi.exportConstructionResourceSlip(projectId, request.id);
      saveBlob(data, `${request.code}.xlsx`);
    } catch (cause) {
      toast({
        variant: "destructive",
        title: resourceError(cause, t("construction.resource.exportError")),
      });
    } finally {
      setExporting(false);
    }
  };
  const detailContent = detail && (
    <ResourceRequestRecord
      row={loading || error ? undefined : row}
      projectId={projectId}
      back={
        <Link
          to={backSearch === undefined ? detail.backUrl : { search: backSearch }}
          state={backState}
          className="inline-flex min-h-9 items-center gap-2 text-sm text-muted-foreground underline-offset-4 hover:underline"
        >
          <ArrowLeft aria-hidden className="h-4 w-4 shrink-0" />
          {t("common.back")} · {detail.projectLabel}
        </Link>
      }
      badges={
        row && (
          <>
            {renderStatus(row)}
            {renderBoqStatus(row)}
          </>
        )
      }
      actions={
        row && (
          <>
            {row.type === "Material" && has(ADMIN_PERMS.constructionResourceRequests) && (
              <Button
                size="sm"
                variant="outline"
                disabled={exporting}
                onClick={() => void exportSlip(row)}
              >
                {t("construction.resource.exportSlip")}
              </Button>
            )}
            {renderActions(row)}
          </>
        )
      }
      fallback={
        loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
        ) : (
          <PageEmpty message={t("common.err.notFoundOrNoAccess")} />
        )
      }
      referencesError={
        referencesError && (
          <PageError message={referencesError} onRetry={() => setReload((value) => value + 1)} />
        )
      }
    />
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
            <>
              <RecordArchiveViews
                archived={archived}
                onChange={(next) => {
                  setArchived(next);
                  setPage(1);
                }}
              />
              {canManage && !archived && (
                <Button onClick={openCreate} disabled={!canOpenForm} data-testid="resource-new">
                  <Plus className="mr-2 h-4 w-4" />
                  {t("construction.resource.new")}
                </Button>
              )}
            </>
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
      <ResourceSubmissionDialogs {...submission.dialog} />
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
                  onValueChange={(value) => {
                    if (value === "Sample") {
                      navigate(
                        `/admin/construction/material-samples?projectId=${projectId}&create=1`,
                      );
                      return;
                    }
                    setForm({
                      ...form,
                      type: value as ConstructionResourceType,
                      lines: [emptyLine()],
                    });
                  }}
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
                    {!editing && has(ADMIN_PERMS.materialSamplesManage) && (
                      <SelectItem value="Sample">
                        {t("construction.resource.type.Sample")}
                      </SelectItem>
                    )}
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
              {selectedWbs && (
                <div className="space-y-1 text-sm sm:col-span-2">
                  <p>
                    {t("construction.resource.planDates", {
                      start: formatDate(selectedWbs.plannedStart, lang, { timeZone: "UTC" }),
                      end: formatDate(selectedWbs.plannedEnd, lang, { timeZone: "UTC" }),
                    })}
                  </p>
                  {form.needByDate > selectedWbs.plannedEnd.slice(0, 10) && (
                    <p className="text-warning-strong">{t("construction.resource.afterPlanEnd")}</p>
                  )}
                </div>
              )}
              <div className="space-y-3 sm:col-span-2">
                {form.lines.map((line, index) => {
                  const selected = boqLines.find(
                    (option) => String(option.id) === line.projectBoqLineId,
                  );
                  const options = boqLines.filter(
                    (option) =>
                      (form.type === "Material" || option.isMaterial !== true) &&
                      !form.lines.some(
                        (other, position) =>
                          position !== index && other.projectBoqLineId === String(option.id),
                      ),
                  );
                  const key = `resource-line-${index}`;
                  return (
                    <fieldset key={key} className="grid gap-3 rounded-lg border p-3 sm:grid-cols-2">
                      <legend className="px-1 text-sm font-medium">
                        {t("construction.resource.lineNumber", { number: index + 1 })}
                      </legend>
                      <div className="space-y-1.5 sm:col-span-2">
                        <Label htmlFor={`${key}-boq`}>{t("construction.resource.boqLine")}</Label>
                        <Select
                          value={line.projectBoqLineId}
                          onValueChange={(value) => {
                            const option = boqLines.find(
                              (candidate) => String(candidate.id) === value,
                            );
                            if (option)
                              updateLine(index, {
                                projectBoqLineId: value,
                                unit: option.unit,
                                quantity:
                                  line.unit && option.unit !== line.unit ? "" : line.quantity,
                              });
                          }}
                        >
                          <SelectTrigger
                            id={`${key}-boq`}
                            data-testid={index === 0 ? "resource-boq-line" : undefined}
                          >
                            <SelectValue placeholder={t("construction.resource.boqLine")} />
                          </SelectTrigger>
                          <SelectContent>
                            {options.map((option) => (
                              <SelectItem key={option.id} value={String(option.id)}>
                                {option.itemCode} · {option.description}
                              </SelectItem>
                            ))}
                            {options.length === 0 && (
                              <p className="px-2 py-1.5 text-sm text-muted-foreground">
                                {t("construction.resource.noBoqLeft")}
                              </p>
                            )}
                          </SelectContent>
                        </Select>
                        {selected && (
                          <div className="space-y-1 text-sm text-muted-foreground">
                            {selected.brand && <p>{selected.brand}</p>}
                            {!selected.unit.trim() && (
                              <p className="text-destructive">
                                {t("boqWorkbook.error.lineUnitMissing", {
                                  line: selected.description,
                                })}
                              </p>
                            )}
                            <p
                              data-testid={index === 0 ? "resource-boq-remaining" : undefined}
                              className={
                                Number(line.quantity) > selected.remainingQuantity
                                  ? "text-warning-strong"
                                  : undefined
                              }
                            >
                              {t(
                                Number(line.quantity) > selected.remainingQuantity
                                  ? "construction.resource.boqWaitsForVo"
                                  : "construction.resource.boqRemaining",
                                {
                                  approved: formatNumber(selected.approvedQuantity),
                                  remaining: formatNumber(selected.remainingQuantity),
                                  unit: selected.unit,
                                },
                              )}
                            </p>
                            <p>
                              {t("construction.resource.issuedQuantity", {
                                quantity: formatNumber(selected.issuedQuantity),
                                unit: selected.unit,
                              })}
                            </p>
                          </div>
                        )}
                      </div>
                      <div className="space-y-1.5">
                        <Label htmlFor={index === 0 ? "resource-quantity" : `${key}-quantity`}>
                          {t("construction.resource.quantity")}
                        </Label>
                        <Input
                          id={index === 0 ? "resource-quantity" : `${key}-quantity`}
                          type="number"
                          required
                          min="0.000001"
                          step="0.000001"
                          value={line.quantity}
                          onChange={(event) => updateLine(index, { quantity: event.target.value })}
                        />
                      </div>
                      <div className="space-y-1.5">
                        <Label htmlFor={index === 0 ? "resource-unit" : `${key}-unit`}>
                          {t("construction.resource.unit")}
                        </Label>
                        <Input
                          id={index === 0 ? "resource-unit" : `${key}-unit`}
                          required
                          maxLength={50}
                          readOnly={Boolean(selected)}
                          value={line.unit}
                          onChange={(event) => updateLine(index, { unit: event.target.value })}
                        />
                      </div>
                      <div className="space-y-1.5">
                        <Label htmlFor={`${key}-location`}>
                          {t("construction.resource.lineLocation")}
                        </Label>
                        <Input
                          id={`${key}-location`}
                          maxLength={300}
                          value={line.location}
                          onChange={(event) => updateLine(index, { location: event.target.value })}
                        />
                      </div>
                      <div className="space-y-1.5">
                        <Label htmlFor={`${key}-note`}>{t("construction.resource.lineNote")}</Label>
                        <Textarea
                          id={`${key}-note`}
                          maxLength={2000}
                          value={line.note}
                          onChange={(event) => updateLine(index, { note: event.target.value })}
                        />
                      </div>
                      {form.lines.length > 1 && (
                        <Button
                          type="button"
                          variant="outline"
                          className="justify-self-start"
                          onClick={() =>
                            setForm({
                              ...form,
                              lines: form.lines.filter((_, position) => position !== index),
                            })
                          }
                        >
                          {t("construction.resource.removeLine")}
                        </Button>
                      )}
                    </fieldset>
                  );
                })}
                {form.type === "Material" && (
                  <Button
                    type="button"
                    variant="outline"
                    disabled={form.lines.length >= 50}
                    onClick={() => setForm({ ...form, lines: [...form.lines, emptyLine()] })}
                  >
                    {t("construction.resource.addLine")}
                  </Button>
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
