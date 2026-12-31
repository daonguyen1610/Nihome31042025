import { Deadline } from "@/components/admin/RegisterTable";
import { ControlBack, ControlProject, ControlCode } from "./components/ControlRecord";
import { matchesAllTerms } from "@/lib/searchMatch";
import { contractStatusClass } from "@/lib/contractStatus";
import { BoqUsageIndicator } from "@/components/admin/BoqUsageIndicator";
import { LateRequestNote } from "@/components/admin/LateRequestNote";
import { ResourceApprovalHistory } from "@/components/admin/ResourceApprovalHistory";
import { ResourceSubmissionDialogs } from "@/components/admin/ResourceSubmissionDialogs";
import { WaitingForVariationBadge } from "@/components/admin/WaitingForVariationBadge";
import { useResourceSubmission } from "@/hooks/useResourceSubmission";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption, mergePeople, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import {
  Search,
  FolderOpen,
  History,
  Ban,
  Check,
  Edit3,
  Plus,
  Send,
  Trash2,
  X,
} from "lucide-react";
import { Link, useParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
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
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { HiddenProjectRecords } from "@/components/admin/HiddenProjectRecords";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { MaterialSampleWarnings } from "@/components/admin/MaterialSampleWarnings";
import {
  adminApi,
  type KpiUserOptionResponse,
  type MaterialRequestBoqLineOptionResponse,
  type MaterialRequestDetailResponse,
  type MaterialRequestResponse,
  type MaterialRequestUpsertRequest,
} from "@/services/adminApi";
import { useAppSelector } from "@/store";
import { useOnBehalfDecisions } from "@/hooks/useOnBehalfDecisions";
import { DelegatedDecisionHistory, OnBehalfBadge } from "@/components/admin/DelegatedDecisions";
import {
  dateTimeLocalToIso,
  formatDateTime,
  formatMoney,
  numberFormatter,
  toDateTimeLocalValue,
  todayIsoDate,
  DATE_TIME_2DIGIT,
} from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
import { InfoTip } from "@/components/ui/info-tip";
import { materialBoqLabel, statusClass } from "./components/procurementValues";

type UserOption = PersonIdentity & { userId: number; userName: string };
type RequestLineDraft = MaterialRequestUpsertRequest["lines"][number] & { draftId: string };
type Decision = { approved: boolean; siteCheck?: boolean } | null;

const EDITABLE_STATUSES = ["Draft", "ReturnedForRevision"];

const MaterialRequestDetailPage = () => {
  const uiError = useUiError();
  const { projectId: projectIdParam, requestId: requestIdParam } = useParams();
  const projectId = Number(projectIdParam);
  const requestId = Number(requestIdParam);
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const { toast } = useToast();
  const currentUser = useAppSelector((state) => state.auth.user);
  const canManage = has(ADMIN_PERMS.procurementMaterialRequestsManage);
  const canApprove = has(ADMIN_PERMS.procurementMaterialRequestsApprove);
  const onBehalfOf = useOnBehalfDecisions();
  const canViewContracts = has(ADMIN_PERMS.contracts);

  const [lineSearch, setLineSearch] = useState("");
  useEffect(() => setLineSearch(""), [projectId, requestId]);
  const [request, setRequest] = useState<MaterialRequestDetailResponse | null>(null);
  const [boqLines, setBoqLines] = useState<MaterialRequestBoqLineOptionResponse[]>([]);
  const [users, setUsers] = useState<UserOption[]>([]);
  const [procurementUsers, setProcurementUsers] = useState<UserOption[]>([]);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [formError, setFormError] = useState<string | null>(null);
  const [editOpen, setEditOpen] = useState(false);
  const [decision, setDecision] = useState<Decision>(null);
  const [cancelOpen, setCancelOpen] = useState(false);
  const [reason, setReason] = useState("");
  const [form, setForm] = useState({
    responsibleSiteUserId: 0,
    assignedProcurementUserId: 0,
    requiredAt: "",
    note: "",
  });
  const [lines, setLines] = useState<RequestLineDraft[]>([]);

  const load = useCallback(async () => {
    if (
      !Number.isInteger(projectId) ||
      projectId < 1 ||
      !Number.isInteger(requestId) ||
      requestId < 1
    ) {
      setError(t("procurement.request.detail.invalidRoute"));
      setLoading(false);
      return;
    }
    setLoading(true);
    setError(null);
    try {
      const [requestResult, contextResult, teamResult, kpiUsersResult, buyersResult] =
        await Promise.all([
          adminApi.getMaterialRequest(projectId, requestId),
          adminApi.listMaterialRequests(projectId, { page: 1, pageSize: 1 }),
          adminApi.getOperationalProjectTeam(projectId).catch(() => ({ data: null })),
          adminApi.listKpiEligibleUsers().catch(() => ({ data: [] as KpiUserOptionResponse[] })),
          adminApi.listProcurementBuyers(projectId).catch(() => ({ data: [] })),
        ]);
      const detail = requestResult.data;
      setRequest(detail);
      setBoqLines(contextResult.data.currentApprovedBoq?.lines ?? []);
      const activeMembers = (teamResult.data?.members ?? []).filter((member) => member.isActive);
      const teamUsers: UserOption[] = activeMembers.map((member) => ({
        ...member,
        userId: member.userId,
        userName: member.userName,
      }));
      const fallbackUsers = kpiUsersResult.data.map((user) => ({
        ...user,
        userId: user.userId,
        userName: user.userName,
      }));
      const relatedUsers: UserOption[] = [
        {
          userId: detail.responsibleSiteUserId,
          userName: detail.responsibleSiteUserName ?? "—",
        },
        {
          userId: detail.assignedProcurementUserId,
          userName: detail.assignedProcurementUserName ?? "—",
        },
      ];
      if (currentUser)
        relatedUsers.push({ userId: currentUser.userId, userName: currentUser.fullName });
      setUsers(mergePeople([...teamUsers, ...fallbackUsers, ...relatedUsers]));
      setProcurementUsers(
        mergePeople([
          ...buyersResult.data,
          {
            userId: detail.assignedProcurementUserId,
            userName: detail.assignedProcurementUserName ?? "—",
          },
        ]),
      );
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setLoading(false);
    }
  }, [currentUser, projectId, requestId, t, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const number = useMemo(() => numberFormatter({ maximumFractionDigits: 2 }), [lang]);
  const dateTime = (value?: string | null) =>
    value
      ? formatDateTime(value, lang, DATE_TIME_2DIGIT)
      : t("procurement.request.detail.notAvailable");

  const openEdit = () => {
    if (!request) return;
    setForm({
      responsibleSiteUserId: request.responsibleSiteUserId,
      assignedProcurementUserId: request.assignedProcurementUserId,
      requiredAt: toDateTimeLocalValue(request.requiredAt),
      note: request.note ?? "",
    });
    setLines(
      request.lines.map((line) => ({
        draftId: String(line.id),
        projectBoqLineId: line.projectBoqLineId,
        requestedQuantity: line.requestedQuantity,
      })),
    );
    setFormError(null);
    setEditOpen(true);
  };

  const lineOptions = useMemo(() => {
    const current = new Map(boqLines.map((line) => [line.id, line]));
    for (const line of request?.lines ?? []) {
      if (!current.has(line.projectBoqLineId)) {
        current.set(line.projectBoqLineId, {
          id: line.projectBoqLineId,
          itemCode: line.itemCode,
          description: line.description,
          unit: line.unit,
          approvedQuantity: line.boqApprovedQuantity,
          remainingQuantity: line.boqRemainingQuantity,
          boqUsageLevel: line.boqUsageLevel ?? undefined,
        });
      }
    }
    return Array.from(current.values());
  }, [boqLines, request?.lines]);

  const validateEdit = () => {
    if (form.responsibleSiteUserId < 1 || form.assignedProcurementUserId < 1) {
      return t("procurement.validation.request");
    }
    const ids = lines.map((line) => line.projectBoqLineId);
    if (lines.length === 0 || ids.some((id) => id < 1) || ids.length !== new Set(ids).size) {
      return t("procurement.validation.requestLines");
    }
    for (const line of lines) {
      const option = lineOptions.find((item) => item.id === line.projectBoqLineId);
      if (!option || line.requestedQuantity <= 0) {
        return t("procurement.validation.requestLine");
      }
    }
    return null;
  };

  const runAction = async (
    operation: () => Promise<{ data: MaterialRequestResponse }>,
    successKey: string,
  ) => {
    setBusy(true);
    setFormError(null);
    try {
      const response = await operation();
      setRequest((current) => (current ? { ...current, ...response.data } : null));
      setEditOpen(false);
      setDecision(null);
      setCancelOpen(false);
      void load();
      setReason("");
      toast({ title: t(successKey) });
    } catch (actionError) {
      const message = uiError(actionError);
      setFormError(message);
      toast({ title: t("common.error"), description: message, variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  const save = () => {
    if (!request) return;
    const requiredAt = dateTimeLocalToIso(form.requiredAt, request.requiredAt);
    if (!requiredAt || form.requiredAt.slice(0, 10) < todayIsoDate()) {
      setFormError(t("procurement.validation.request"));
      return;
    }
    const validationError = validateEdit();
    if (validationError) {
      setFormError(validationError);
      return;
    }
    void runAction(
      () =>
        adminApi.updateMaterialRequest(projectId, request.id, {
          responsibleSiteUserId: form.responsibleSiteUserId,
          assignedProcurementUserId: form.assignedProcurementUserId,
          requiredAt,
          note: form.note.trim() || null,
          rowVersion: request.rowVersion,
          lines: lines.map(({ projectBoqLineId, requestedQuantity }) => ({
            projectBoqLineId,
            requestedQuantity,
          })),
        }),
      "procurement.success.requestUpdated",
    );
  };

  const submission = useResourceSubmission<MaterialRequestResponse>({
    editableStatuses: EDITABLE_STATUSES,
    successKey: "procurement.success.requestSubmitted",
    errorMessage: uiError,
    onConflict: load,
    onSuccess: (response) => {
      setRequest((current) => (current ? { ...current, ...response } : null));
      void load();
    },
  });

  const openSubmit = () => {
    if (!request) return;
    void submission.open({
      lineCount: request.lines.length,
      preview: () => adminApi.materialRequestBoqExcess(projectId, request.id),
      candidates: () => adminApi.materialRequestApprovalCandidates(projectId, request.id),
      sentLessThanRequested: (response) =>
        request.lines.some((line) => {
          const sentLine = response.lines.find(({ id }) => id === line.id);
          return !sentLine || sentLine.requestedQuantity < line.requestedQuantity;
        }),
      submit: (approvers, confirmed, lateReason) =>
        adminApi.submitMaterialRequest(
          projectId,
          request.id,
          request.rowVersion,
          approvers,
          confirmed,
          lateReason,
        ),
    });
  };

  const decide = () => {
    if (!request || decision == null) return;
    if (!decision.approved && reason.trim().length < 3) {
      setFormError(t("procurement.validation.rejectionReason"));
      return;
    }
    void runAction(
      () =>
        (decision.siteCheck ? adminApi.siteCheckMaterialRequest : adminApi.decideMaterialRequest)(
          projectId,
          request.id,
          decision.approved,
          request.rowVersion,
          reason.trim() || undefined,
        ),
      decision.siteCheck
        ? decision.approved
          ? "procurement.request.siteChecked"
          : "procurement.request.returned"
        : decision.approved
          ? "procurement.success.approved"
          : "procurement.success.rejected",
    );
  };

  const cancel = () => {
    if (!request) return;
    if (reason.trim().length < 3) {
      setFormError(t("procurement.validation.cancellationReason"));
      return;
    }
    void runAction(
      () =>
        adminApi.cancelMaterialRequest(projectId, request.id, request.rowVersion, reason.trim()),
      "procurement.success.requestCancelled",
    );
  };

  if (loading)
    return (
      <AdminLayout>
        <PageLoading />
      </AdminLayout>
    );
  if (error || !request)
    return (
      <AdminLayout>
        <div>
          <PageError
            message={error ?? t("procurement.request.detail.notFound")}
            onRetry={() => void load()}
          />
        </div>
      </AdminLayout>
    );

  const editable =
    canManage &&
    EDITABLE_STATUSES.includes(request.status) &&
    currentUser?.userId === request.siteRequesterUserId;
  const submittable = editable;
  const cancellable = canManage && !["Fulfilled", "Rejected", "Cancelled"].includes(request.status);
  const decideOnBehalfOf = onBehalfOf("MaterialRequest", request.id);
  const nextStepKey =
    request.status === "Draft"
      ? submittable
        ? "DraftOwn"
        : "Draft"
      : request.status === "Submitted"
        ? canApprove && (request.canDecide || decideOnBehalfOf)
          ? "SubmittedMine"
          : "Submitted"
        : request.status;
  const awaitingApproval = request.status === "Submitted" || request.status === "PendingSiteCheck";
  // A draft or returned request previews its approval level. It has no limit "when sent" yet.
  const unsent = EDITABLE_STATUSES.includes(request.status);
  const boardReason =
    (awaitingApproval || unsent) && request.requiresBoardApproval
      ? t(
          request.approvalLimit == null
            ? "approval.limit.boardRequiredUnset"
            : "approval.limit.boardRequiredExceeded",
          { limitName: "A" },
        )
      : null;
  const currentApprover = awaitingApproval
    ? request.approvalSteps?.find((step) => step.state === "Current")?.approverName
    : null;
  const lifecycle = [
    {
      label: t("procurement.request.history.created"),
      value: request.createdAt,
      actor: request.siteRequesterName,
    },
    {
      label: t("procurement.request.history.submitted"),
      value: request.submittedAt,
      actor: request.submittedByName,
    },
    {
      label: t("procurement.request.history.approved"),
      value: request.approvedAt,
      actor: request.approvedByName,
    },
    {
      label: t("procurement.request.history.rejected"),
      value: request.rejectedAt,
      actor: request.rejectedByName,
    },
    { label: t("procurement.request.history.fulfilled"), value: request.fulfilledAt, actor: null },
    { label: t("procurement.status.Cancelled"), value: request.cancelledAt, actor: null },
  ].filter((item) => item.value);
  // The last change usually is one of the events above; list it only when it adds a time.
  if (!lifecycle.some((item) => dateTime(item.value) === dateTime(request.updatedAt)))
    lifecycle.push({
      label: t("procurement.request.history.updated"),
      value: request.updatedAt,
      actor: null,
    });

  const visibleLines = lineSearch.trim()
    ? request.lines.filter((line) =>
        matchesAllTerms(`${line.itemCode} ${line.description}`, lineSearch),
      )
    : request.lines;
  return (
    <AdminLayout>
      <div className="min-w-0 space-y-5">
        <ControlBack
          to={`/admin/procurement-control?projectId=${projectId}&tab=requests`}
          label={t("procurement.request.detail.context")}
          customer={request.customerName}
        />
        <header className="erp-surface overflow-hidden rounded-xl border bg-card">
          <div className="flex flex-col gap-4 p-4 sm:p-5 lg:flex-row lg:items-center lg:justify-between">
            <div className="min-w-0 space-y-2">
              <div className="flex flex-wrap items-center gap-2.5">
                <h1 className="min-w-0">
                  <ControlCode code={request.code} />
                </h1>
                <Badge variant="outline" className={statusClass[request.status] ?? ""}>
                  {t(`procurement.status.${request.status}`)}
                </Badge>
                {request.waitingForVariation && (
                  <WaitingForVariationBadge sourceCode={request.waitingSourceCode} />
                )}
                {boardReason && nextStepKey !== "Submitted" && (
                  <Badge variant="outline" className="max-w-full whitespace-normal text-left">
                    {boardReason}
                  </Badge>
                )}
              </div>
              <ControlProject
                code={request.operationalProjectCode}
                name={request.operationalProjectName}
              />
              <p className="text-sm text-muted-foreground">
                {(nextStepKey === "Submitted" && boardReason) ||
                  t(`procurement.request.detail.next.${nextStepKey}`)}
              </p>
              {currentApprover && (
                <p className="text-sm [overflow-wrap:anywhere]">
                  {t("approvalEmail.awaiting", { name: currentApprover })}
                </p>
              )}
              <LateRequestNote entries={request.approvalHistory} />
            </div>
            <div className="min-w-0 border-t pt-3 lg:max-w-sm lg:border-l lg:border-t-0 lg:pl-6 lg:pt-0 lg:text-right">
              <p className="text-xs font-medium text-muted-foreground">
                {t("procurement.field.requestedAmount")}
              </p>
              <p
                className="mt-1 break-words text-2xl font-semibold tabular-nums tracking-tight sm:text-3xl"
                data-testid="request-total"
              >
                {formatMoney(request.requestedAmount, "VND")}
              </p>
              {request.unpricedLineCount ? (
                <p className="mt-1 text-xs text-warning-strong" data-testid="request-unpriced-note">
                  {t("boqWorkbook.unpriced.requestNote", {
                    count: groupNumber(request.unpricedLineCount),
                  })}
                </p>
              ) : null}
            </div>
          </div>
          <div className="flex flex-wrap items-center justify-between gap-3 border-t bg-workspace/50 p-4 sm:px-5">
            <dl className="flex flex-wrap gap-x-8 gap-y-3">
              <Datum
                label={t("procurement.field.requiredAt")}
                value={
                  <>
                    {dateTime(request.requiredAt)}
                    {!["Fulfilled", "Rejected", "Cancelled"].includes(request.status) &&
                      request.requiredAt && (
                        <span className="block">
                          <Deadline date={toDateTimeLocalValue(request.requiredAt).slice(0, 10)} />
                        </span>
                      )}
                  </>
                }
              />
              {!unsent && request.approvalLimit != null && (
                <Datum
                  label={t("procurement.field.approvalLimit")}
                  value={formatMoney(request.approvalLimit, "VND")}
                />
              )}
            </dl>
            <div className="flex flex-wrap gap-2 empty:hidden">
              {editable && (
                <Button variant="outline" onClick={openEdit}>
                  <Edit3 className="mr-2 h-4 w-4" />
                  {t("common.edit")}
                </Button>
              )}
              {submittable && (
                <Button onClick={openSubmit} disabled={busy || submission.busy}>
                  <Send className="mr-2 h-4 w-4" />
                  {t("procurement.action.submit")}
                </Button>
              )}
              {request.canSiteCheck && request.status === "PendingSiteCheck" && (
                <Button
                  onClick={() => {
                    setReason("");
                    setFormError(null);
                    setDecision({ approved: true, siteCheck: true });
                  }}
                  disabled={busy}
                >
                  <Check className="mr-2 h-4 w-4" />
                  {t("procurement.request.siteCheck")}
                </Button>
              )}
              {request.canReturnFromSiteCheck && request.status === "PendingSiteCheck" && (
                <Button
                  variant="outline"
                  onClick={() => {
                    setReason("");
                    setFormError(null);
                    setDecision({ approved: false, siteCheck: true });
                  }}
                  disabled={busy}
                >
                  {t(
                    currentUser?.userId === request.siteRequesterUserId
                      ? "procurement.request.withdraw"
                      : "procurement.request.return",
                  )}
                </Button>
              )}
              {canApprove &&
                (request.canDecide || decideOnBehalfOf) &&
                request.status === "Submitted" && (
                  <>
                    <OnBehalfBadge name={decideOnBehalfOf} />
                    <Button
                      onClick={() => {
                        setReason("");
                        setFormError(null);
                        setDecision({ approved: true });
                      }}
                      disabled={busy}
                    >
                      <Check className="mr-2 h-4 w-4" />
                      {t("procurement.action.approve")}
                    </Button>
                    <Button
                      variant="destructiveOutline"
                      onClick={() => {
                        setReason("");
                        setFormError(null);
                        setDecision({ approved: false });
                      }}
                      disabled={busy}
                    >
                      <X className="mr-2 h-4 w-4" />
                      {t("procurement.action.reject")}
                    </Button>
                  </>
                )}
              {cancellable && (
                <Button
                  variant="outline"
                  onClick={() => {
                    setReason("");
                    setFormError(null);
                    setCancelOpen(true);
                  }}
                  disabled={busy}
                >
                  <Ban className="mr-2 h-4 w-4" />
                  {t("procurement.action.cancelRequest")}
                </Button>
              )}
            </div>
          </div>
          <section
            aria-labelledby="request-overview-heading"
            className="grid grid-cols-2 gap-4 border-t p-4 sm:px-5 lg:grid-cols-3"
          >
            <h2 id="request-overview-heading" className="sr-only">
              {t("procurement.request.detail.overview")}
            </h2>
            <Datum
              label={t("procurement.field.requester")}
              value={request.siteRequesterName ?? "—"}
            />
            <Datum
              label={t("procurement.field.responsibleSite")}
              value={request.responsibleSiteUserName ?? "—"}
            />
            <Datum
              label={t("procurement.field.procurementOwner")}
              value={request.assignedProcurementUserName ?? "—"}
            />
            {request.note && (
              <div className="min-w-0 col-span-full">
                <dt className="text-xs text-muted-foreground">{t("procurement.field.note")}</dt>
                <dd className="mt-1 whitespace-pre-wrap break-words text-sm">{request.note}</dd>
              </div>
            )}
          </section>
        </header>
        <section
          aria-labelledby="request-lines-heading"
          className="erp-surface overflow-hidden rounded-xl border bg-card"
        >
          <div className="flex flex-wrap items-center justify-between gap-3 p-4">
            <h2
              id="request-lines-heading"
              className="flex items-center gap-2 text-lg font-semibold"
            >
              {t("procurement.request.detail.linesTitle")}
              <InfoTip>{t("procurement.request.detail.linesDescription")}</InfoTip>
              <span className="text-sm font-normal tabular-nums text-muted-foreground">
                ({groupNumber(request.lines.length)})
              </span>
            </h2>
            <div className="relative w-full sm:max-w-sm">
              <Search
                className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                aria-hidden
              />
              <Input
                type="search"
                className="pl-9 pointer-coarse:h-11"
                data-testid="request-line-search"
                aria-label={t("procurement.request.detail.linesTitle")}
                placeholder={[
                  t("procurement.field.itemCode"),
                  t("procurement.field.description"),
                ].join(" · ")}
                value={lineSearch}
                onChange={(e) => setLineSearch(e.target.value)}
              />
            </div>
          </div>
          <MaterialSampleWarnings
            projectId={request.operationalProjectId}
            lines={request.lines.map((line) => ({
              label: line.itemCode,
              warnings: line.materialSampleWarnings,
            }))}
          />
          {!visibleLines.length ? (
            <p role="status" className="border-t p-5 text-center text-sm text-muted-foreground">
              {t("common.noResults")}
            </p>
          ) : (
            <>
              <div className="divide-y border-t xl:hidden">
                {visibleLines.map((line) => (
                  <article
                    className="p-4"
                    data-testid={`material-request-line-card-${line.id}`}
                    key={line.id}
                  >
                    <div className="flex items-start justify-between gap-3">
                      <div className="min-w-0">
                        <h3>
                          <ControlCode code={line.itemCode} />
                        </h3>
                        <p className="mt-1 break-words text-sm text-muted-foreground">
                          {line.description}
                          <BoqUsageIndicator level={line.boqUsageLevel} />
                        </p>
                      </div>
                      <Badge variant="outline" className="shrink-0">
                        {line.unit}
                      </Badge>
                    </div>
                    <dl className="mt-4 grid grid-cols-2 gap-x-4 gap-y-3">
                      <Datum
                        label={t("procurement.field.requestedQuantity")}
                        value={number.format(line.requestedQuantity)}
                      />
                      <Datum
                        label={t("procurement.field.receivedQuantity")}
                        value={number.format(line.receivedQuantity)}
                      />
                      <Datum
                        label={t("procurement.field.boqApprovedQuantity")}
                        value={number.format(line.boqApprovedQuantity)}
                      />
                      <Datum
                        label={t("procurement.field.boqRemainingQuantity")}
                        value={number.format(line.boqRemainingQuantity)}
                      />
                    </dl>
                  </article>
                ))}
              </div>
              <div className="hidden max-h-[70vh] overflow-auto border-t xl:block">
                <table className="w-full min-w-[800px] text-sm tabular-nums">
                  <thead className="sticky top-0 z-10 bg-workspace">
                    <tr className="border-b text-left text-xs text-muted-foreground">
                      <th className="px-3 py-3 font-medium">{t("procurement.field.itemCode")}</th>
                      <th className="px-3 py-3 font-medium">
                        {t("procurement.field.description")}
                      </th>
                      <th className="px-3 py-3 font-medium">{t("procurement.field.unit")}</th>
                      <th className="px-3 py-3 text-right font-medium">
                        {t("procurement.field.requestedQuantity")}
                      </th>
                      <th className="px-3 py-3 text-right font-medium">
                        {t("procurement.field.receivedQuantity")}
                      </th>
                      <th className="px-3 py-3 text-right font-medium">
                        {t("procurement.field.boqApprovedQuantity")}
                      </th>
                      <th className="px-3 py-3 text-right font-medium">
                        {t("procurement.field.boqRemainingQuantity")}
                      </th>
                    </tr>
                  </thead>
                  <tbody>
                    {visibleLines.map((line) => (
                      <tr className="border-b last:border-0 hover:bg-workspace" key={line.id}>
                        <td className="px-3 py-3">
                          <ControlCode code={line.itemCode} />
                        </td>
                        <td className="px-3 py-3">
                          {line.description}
                          <BoqUsageIndicator level={line.boqUsageLevel} />
                        </td>
                        <td className="px-3 py-3">{line.unit}</td>
                        <td className="px-3 py-3 text-right">
                          {number.format(line.requestedQuantity)}
                        </td>
                        <td className="px-3 py-3 text-right">
                          {number.format(line.receivedQuantity)}
                        </td>
                        <td className="px-3 py-3 text-right">
                          {number.format(line.boqApprovedQuantity)}
                        </td>
                        <td className="px-3 py-3 text-right">
                          {number.format(line.boqRemainingQuantity)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </section>

        <div className="grid gap-5 lg:grid-cols-2">
          {canViewContracts ? (
            <section
              aria-labelledby="request-context-heading"
              className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 sm:p-5"
            >
              <h2
                id="request-context-heading"
                className="flex items-center gap-2 text-base font-semibold"
              >
                <FolderOpen aria-hidden className="h-5 w-5 text-info-strong" />
                {t("procurement.request.detail.contracts", { count: request.contracts.length })}
              </h2>
              {request.contracts.length === 0 ? (
                <p className="text-sm text-muted-foreground">
                  {t("procurement.request.detail.noContracts")}
                </p>
              ) : (
                <ul className="divide-y border-y text-sm">
                  {request.contracts.map((contract) => (
                    <li
                      key={contract.id}
                      className="flex flex-wrap items-center justify-between gap-2 py-3"
                    >
                      <Link
                        className="font-medium text-primary hover:underline"
                        to={`/admin/contracts/${contract.id}`}
                      >
                        {contract.contractNumber}
                      </Link>
                      <span className="text-muted-foreground">
                        {contract.vendorName ?? request.customerName}
                      </span>
                      <Badge variant="outline" className={contractStatusClass[contract.status]}>
                        {t(`contracts.status.${contract.status}`)}
                      </Badge>
                    </li>
                  ))}
                </ul>
              )}
            </section>
          ) : (
            <HiddenProjectRecords kind="contracts" />
          )}

          <section
            aria-labelledby="request-history-heading"
            className="erp-surface min-w-0 space-y-3 rounded-xl border bg-card p-4 sm:p-5"
          >
            <h2
              id="request-history-heading"
              className="flex items-center gap-2 text-base font-semibold"
            >
              <History aria-hidden className="h-5 w-5 text-info-strong" />
              {t("procurement.request.detail.history")}
            </h2>
            <ResourceApprovalHistory
              entries={request.approvalHistory}
              statusPrefix="procurement.status"
            />
            {request.approvalSteps?.map((step) => (
              <p key={step.order} className="text-sm text-muted-foreground">
                {step.name} · {step.approverName}
              </p>
            ))}
            <ol className="pl-1">
              {lifecycle.map((item) => (
                <li
                  key={item.label}
                  className="relative border-l pb-4 pl-4 last:border-transparent last:pb-0"
                >
                  <span
                    aria-hidden
                    className="absolute -left-1 top-1.5 h-2 w-2 rounded-full bg-info ring-4 ring-card"
                  />
                  <div>
                    <p className="text-sm font-medium">{item.label}</p>
                    <p className="text-sm text-muted-foreground">
                      {dateTime(item.value)}
                      {item.actor ? ` · ${item.actor}` : ""}
                    </p>
                  </div>
                </li>
              ))}
            </ol>
            <DelegatedDecisionHistory
              source="MaterialRequest"
              recordId={request.id}
              version={request.rowVersion}
            />
            {request.decisionReason && (
              <div className="border-l-2 border-danger/40 pl-3">
                <p className="text-xs font-medium text-muted-foreground">
                  {t("procurement.field.decisionReason")}
                </p>
                <p className="text-sm">{request.decisionReason}</p>
              </div>
            )}
          </section>
        </div>
      </div>

      <Dialog
        open={editOpen}
        onOpenChange={(open) => {
          if (!busy) setEditOpen(open);
        }}
      >
        <DialogContent className="max-h-[92vh] w-[95vw] max-w-4xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>{t("procurement.request.edit.title", { code: request.code })}</DialogTitle>
            <DialogDescription>{t("procurement.request.edit.description")}</DialogDescription>
          </DialogHeader>
          <RequestEditForm
            form={form}
            setForm={setForm}
            lines={lines}
            setLines={setLines}
            users={users}
            procurementUsers={procurementUsers}
            boqLines={lineOptions}
            t={t}
          />
          {formError && (
            <p className="text-sm text-destructive" role="alert">
              {formError}
            </p>
          )}
          <DialogFooter className="sticky bottom-0 z-10 border-t bg-card py-2">
            <Button variant="outline" onClick={() => setEditOpen(false)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button onClick={save} disabled={busy}>
              {busy ? t("common.saving") : t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <ResourceSubmissionDialogs {...submission.dialog} />

      <Dialog
        open={decision != null}
        onOpenChange={(open) => {
          if (!open && !busy) setDecision(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                decision?.siteCheck
                  ? decision.approved
                    ? "procurement.request.siteCheck"
                    : "procurement.request.return"
                  : decision?.approved
                    ? "procurement.decision.approveTitle"
                    : "procurement.decision.rejectTitle",
              )}
            </DialogTitle>
            <DialogDescription>{t("procurement.decision.description")}</DialogDescription>
          </DialogHeader>
          <LateRequestNote entries={request?.approvalHistory} />
          <ReasonField
            value={reason}
            setValue={setReason}
            t={t}
            required={!decision?.approved}
            error={formError}
          />
          <DialogFooter>
            <Button variant="outline" onClick={() => setDecision(null)} disabled={busy}>
              {t("common.cancel")}
            </Button>
            <Button
              variant={decision?.approved ? "default" : "destructive"}
              onClick={decide}
              disabled={busy}
            >
              {busy
                ? t("common.saving")
                : t(
                    decision?.siteCheck
                      ? decision.approved
                        ? "procurement.request.siteCheck"
                        : "procurement.request.return"
                      : decision?.approved
                        ? "procurement.action.approve"
                        : "procurement.action.reject",
                  )}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={cancelOpen}
        onOpenChange={(open) => {
          if (!open && !busy) setCancelOpen(false);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>{t("procurement.request.cancel.title")}</DialogTitle>
            <DialogDescription>{t("procurement.request.cancel.description")}</DialogDescription>
          </DialogHeader>
          <ReasonField
            value={reason}
            setValue={setReason}
            placeholder={t("procurement.request.cancel.reasonPlaceholder")}
            t={t}
            required
            error={formError}
          />
          <DialogFooter>
            <Button variant="outline" onClick={() => setCancelOpen(false)} disabled={busy}>
              {t("common.back")}
            </Button>
            <Button variant="destructive" onClick={cancel} disabled={busy}>
              {busy ? t("common.saving") : t("procurement.action.cancelRequest")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </AdminLayout>
  );
};

const Datum = ({ label, value }: { label: string; value: ReactNode }) => (
  <div className="min-w-0">
    <dt className="text-xs text-muted-foreground">{label}</dt>
    <dd className="mt-1 break-words text-sm font-medium">{value}</dd>
  </div>
);
type Translate = (key: string, params?: Record<string, string | number>) => string;

const UserField = ({
  id,
  label,
  value,
  onChange,
  users,
  t,
}: {
  id: string;
  label: string;
  value: number;
  onChange: (value: number) => void;
  users: UserOption[];
  t: Translate;
}) => (
  <div className="space-y-2">
    <Label htmlFor={id}>
      {label} <span aria-hidden>*</span>
    </Label>
    <SearchableSelect
      value={value ? String(value) : ""}
      onChange={(next) => onChange(Number(next))}
      id={id}
      ariaLabel={t("people.select")}
      required
      options={[...users.map((user) => personOption(user, t))]}
    />
  </div>
);

const RequestEditForm = ({
  form,
  setForm,
  lines,
  setLines,
  users,
  procurementUsers,
  boqLines,
  t,
}: {
  form: {
    responsibleSiteUserId: number;
    assignedProcurementUserId: number;
    requiredAt: string;
    note: string;
  };
  setForm: React.Dispatch<React.SetStateAction<typeof form>>;
  lines: RequestLineDraft[];
  setLines: React.Dispatch<React.SetStateAction<RequestLineDraft[]>>;
  users: UserOption[];
  procurementUsers: UserOption[];
  boqLines: MaterialRequestBoqLineOptionResponse[];
  t: Translate;
}) => (
  <div className="space-y-4">
    <div className="grid gap-4 sm:grid-cols-2">
      <UserField
        id="request-detail-site-user"
        label={t("procurement.field.responsibleSite")}
        value={form.responsibleSiteUserId}
        onChange={(value) => setForm((current) => ({ ...current, responsibleSiteUserId: value }))}
        users={users}
        t={t}
      />
      <UserField
        id="request-detail-procurement-user"
        label={t("procurement.field.procurementOwner")}
        value={form.assignedProcurementUserId}
        onChange={(value) =>
          setForm((current) => ({ ...current, assignedProcurementUserId: value }))
        }
        users={procurementUsers}
        t={t}
      />
      <div className="space-y-2">
        <Label htmlFor="request-detail-required-at">
          {t("procurement.field.requiredAt")} <span aria-hidden>*</span>
        </Label>
        <Input
          id="request-detail-required-at"
          required
          type="datetime-local"
          value={form.requiredAt}
          onChange={(event) =>
            setForm((current) => ({ ...current, requiredAt: event.target.value }))
          }
        />
      </div>
      <div className="space-y-2">
        <Label htmlFor="request-detail-note">{t("procurement.field.note")}</Label>
        <Input
          id="request-detail-note"
          maxLength={2000}
          value={form.note}
          onChange={(event) => setForm((current) => ({ ...current, note: event.target.value }))}
        />
      </div>
    </div>
    <div className="space-y-3">
      <div className="flex items-center justify-between">
        <span>{t("procurement.field.lines")}</span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          onClick={() =>
            setLines((current) => [
              ...current,
              { draftId: randomId(), projectBoqLineId: 0, requestedQuantity: 1 },
            ])
          }
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("procurement.action.addLine")}
        </Button>
      </div>
      {lines.map((line, index) => (
        <div
          className="grid gap-3 border-t pt-3 sm:grid-cols-[minmax(0,2fr)_minmax(0,1fr)_auto]"
          key={line.draftId}
        >
          <FieldScope className="space-y-2">
            <Label>
              {t("procurement.field.item")} <span aria-hidden>*</span>
            </Label>
            <Select
              required
              value={line.projectBoqLineId ? String(line.projectBoqLineId) : ""}
              onValueChange={(value) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index ? { ...item, projectBoqLineId: Number(value) } : item,
                  ),
                )
              }
            >
              <SelectTrigger className="h-auto min-h-9 text-left [&>span]:line-clamp-none [&>span]:break-words">
                <SelectValue placeholder={t("procurement.lookup.boqLinePlaceholder")} />
              </SelectTrigger>
              <SelectContent className="max-w-[calc(100vw-2rem)] break-words">
                {boqLines.map((option) => (
                  <SelectItem value={String(option.id)} key={option.id}>
                    {materialBoqLabel(option, t)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </FieldScope>
          <div className="space-y-2">
            <Label htmlFor={`request-detail-quantity-${index}`}>
              {t("procurement.field.requestedQuantity")} <span aria-hidden>*</span>
            </Label>
            <Input
              id={`request-detail-quantity-${index}`}
              required
              type="number"
              min={0.000001}
              step="any"
              value={line.requestedQuantity}
              onChange={(event) =>
                setLines((current) =>
                  current.map((item, itemIndex) =>
                    itemIndex === index
                      ? { ...item, requestedQuantity: Number(event.target.value) }
                      : item,
                  ),
                )
              }
            />
          </div>
          <div className="self-end">
            <Button
              type="button"
              variant="ghost"
              size="icon"
              title={t("procurement.action.removeLine")}
              aria-label={t("procurement.action.removeLine")}
              disabled={lines.length === 1}
              onClick={() =>
                setLines((current) => current.filter((_, itemIndex) => itemIndex !== index))
              }
            >
              <Trash2 className="h-4 w-4 text-destructive" />
            </Button>
          </div>
          {boqLines.some(
            (option) =>
              option.id === line.projectBoqLineId &&
              line.requestedQuantity > option.remainingQuantity,
          ) && (
            <p className="text-sm text-warning-strong sm:col-span-full">
              {t("procurement.boqExcess.lineWarning")}
            </p>
          )}
        </div>
      ))}
    </div>
  </div>
);

const ReasonField = ({
  value,
  setValue,
  placeholder,
  t,
  required,
  error,
}: {
  value: string;
  setValue: (value: string) => void;
  placeholder?: string;
  t: Translate;
  required: boolean;
  error: string | null;
}) => (
  <div className="space-y-2">
    <Label htmlFor="material-request-reason">
      {t("procurement.field.decisionReason")}
      {required && <span aria-hidden> *</span>}
    </Label>
    <Textarea
      id="material-request-reason"
      required={required}
      aria-invalid={!!error}
      aria-describedby={error ? "material-request-reason-error" : undefined}
      maxLength={2000}
      value={value}
      onChange={(event) => setValue(event.target.value)}
      placeholder={placeholder ?? t("procurement.decision.reasonPlaceholder")}
    />
    {error && (
      <p id="material-request-reason-error" role="alert" className="text-sm text-destructive">
        {error}
      </p>
    )}
  </div>
);

export default MaterialRequestDetailPage;
