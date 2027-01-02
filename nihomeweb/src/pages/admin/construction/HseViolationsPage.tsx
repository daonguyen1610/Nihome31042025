import {
  ArchivedBadge,
  RecordArchiveInfo,
  RecordArchiveViews,
  SiteRecordArchiveActions,
} from "@/components/admin/RecordArchive";
import { hseArchiveApi } from "@/services/admin/constructionApi";
import { useAppSelector } from "@/store";
import { SEVERITY_CLASSES } from "@/components/admin/StatusPill";
import { useUiError } from "@/hooks/useUiError";
import { focusFormField } from "@/lib/formFocus";
import { getUiError } from "@/lib/apiError";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useListPage } from "@/hooks/useListPage";
import { ListPagination } from "@/components/admin/ListPagination";
import { ListPanelFrame, ListTabs, statusTabs } from "@/components/admin/ListLayout";
import { RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { FieldScope } from "@/components/ui/field-scope";
import { cloneElement, isValidElement, useEffect, useId, useState } from "react";
import { personOption, type PersonIdentity } from "@/lib/people";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useSearchParams } from "react-router-dom";
import {
  Check,
  ClipboardCheck,
  FilePenLine,
  Plus,
  Search,
  ShieldAlert,
  Wrench,
  X,
} from "lucide-react";
import { type ScopeProps } from "./constructionScope";
import { PageError, PageLoading } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { PersonChip } from "@/components/admin/PersonChip";
import { HseEvidence } from "./HseEvidence";
import { HseFinePanel } from "./HseFinePanel";
import { HseIncidentPanel } from "./HseIncidentPanel";
import { Checkbox } from "@/components/ui/checkbox";
import { HSE_STATUS_TONE } from "./constructionStatus";
import { Button } from "@/components/ui/button";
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
import { Sheet, SheetContent, SheetHeader, SheetTitle } from "@/components/ui/sheet";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type CorrectHseViolationRequest,
  type HseIncidentKind,
  type HseRecordType,
  type HseViolationFieldsRequest,
  type HseViolationResponse,
  type HseViolationSeverity,
  type HseViolationStatus,
  type OperationalProjectResponse,
  type UpdateHseViolationRequest,
} from "@/services/adminApi";
import { dateTimeLocalToIso, toDateTimeLocalValue, formatDateTime } from "@/lib/displaySettings";
import { randomId } from "@/lib/randomId";
import { groupNumber } from "@/lib/numberFormat";

const STATUSES: HseViolationStatus[] = [
  "Draft",
  "Reported",
  "Confirmed",
  "Remediated",
  "Closed",
  "Rejected",
  "Cancelled",
];
const SEVERITIES: HseViolationSeverity[] = ["Low", "Medium", "High", "Critical"];
const RECORD_TYPES: HseRecordType[] = ["Violation", "Incident"];
const INCIDENT_KINDS: HseIncidentKind[] = [
  "Fatality",
  "SeriousInjury",
  "MachineryIncident",
  "StructureIncident",
  "FireExplosion",
];

interface UserOption extends PersonIdentity {
  id: number;
  name: string;
}

interface HseForm {
  recordType: HseRecordType;
  incidentKinds: HseIncidentKind[];
  seriouslyInjuredCount: string;
  incidentCause: string;
  occurredAt: string;
  location: string;
  category: string;
  severity: HseViolationSeverity;
  description: string;
  regulatoryReference: string;
  responsibleSiteUserId: string;
  remediationOwnerUserId: string;
  remediationDeadline: string;
  remediationNote: string;
  penaltyReference: string;
  penaltyAmount: string;
  reason: string;
}

type FormMode = "create" | "edit" | "correct";
type DecisionAction = "reject" | "cancel" | "remediate" | "reopen" | "close" | null;

const toLocalInputValue = (value: string) => toDateTimeLocalValue(value);

/** Label and hint of the close reason, by the files the record still lacks. */
const MISSING_FILE_TEXT = {
  fix: ["admin.hseViolations.field.noEvidenceReason", "admin.hseViolations.noEvidenceReasonHint"],
  scene: ["admin.hseViolations.field.missingFileReason", "admin.hseViolations.noScenePhotoHint"],
  both: ["admin.hseViolations.field.missingFileReason", "admin.hseViolations.noFilesHint"],
} as const;

// A serious incident also needs photos of the scene, not video; the server applies the same rule.
const missingFiles = (row: HseViolationResponse): keyof typeof MISSING_FILE_TEXT | null => {
  const fix = !row.evidence.some(
    (file) => file.kind === "Remediation" && file.round === row.remediationRound,
  );
  const scene =
    row.incidentKinds.length > 0 &&
    !row.evidence.some(
      (file) => file.kind === "Violation" && file.contentType.startsWith("image/"),
    );
  return fix && scene ? "both" : fix ? "fix" : scene ? "scene" : null;
};

/** A serious incident is reported on save and needs no category or severity. */
const isSerious = (form: HseForm) =>
  form.recordType === "Incident" && form.incidentKinds.length > 0;

const emptyForm = (): HseForm => ({
  recordType: "Violation",
  incidentKinds: [],
  seriouslyInjuredCount: "",
  incidentCause: "",
  occurredAt: toDateTimeLocalValue(new Date()),
  location: "",
  category: "",
  severity: "Low",
  description: "",
  regulatoryReference: "",
  responsibleSiteUserId: "",
  remediationOwnerUserId: "",
  remediationDeadline: "",
  remediationNote: "",
  penaltyReference: "",
  penaltyAmount: "",
  reason: "",
});

const fromRecord = (row: HseViolationResponse): HseForm => ({
  recordType: row.recordType,
  incidentKinds: row.incidentKinds,
  seriouslyInjuredCount: row.seriouslyInjuredCount == null ? "" : String(row.seriouslyInjuredCount),
  incidentCause: row.incidentCause ?? "",
  occurredAt: toLocalInputValue(row.occurredAt),
  location: row.location,
  category: row.category,
  severity: row.severity,
  description: row.description,
  regulatoryReference: row.regulatoryReference ?? "",
  responsibleSiteUserId: String(row.responsibleSiteUserId),
  remediationOwnerUserId: row.remediationOwnerUserId ? String(row.remediationOwnerUserId) : "",
  remediationDeadline: row.remediationDeadline ? toLocalInputValue(row.remediationDeadline) : "",
  remediationNote: row.remediationNote ?? "",
  penaltyReference: row.penaltyReference ?? "",
  penaltyAmount: row.penaltyAmount == null ? "" : String(row.penaltyAmount),
  reason: "",
});

const dateTime = (value: string | null | undefined, lang: string) =>
  value ? formatDateTime(value, lang) : "-";

export const HseViolationsPanel = ({ projectId, scope = "execute" }: ScopeProps) => {
  const uiError = useUiError();
  const [searchParams] = useSearchParams();
  const sourceViolationId = Number(searchParams.get("violationId"));
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canOpenProject = has(ADMIN_PERMS.operationalProjects);
  const canManage = has(ADMIN_PERMS.constructionHseManage);
  const [archived, setArchived] = useState(false);
  const canConfirm = scope === "review" && has(ADMIN_PERMS.constructionHseConfirm);
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const canClose = scope === "review" && has(ADMIN_PERMS.constructionHseClose);

  const [project, setProject] = useState<OperationalProjectResponse | null>(null);
  const [reloadToken, setReloadToken] = useState(0);
  const [users, setUsers] = useState<UserOption[]>([]);
  const [rows, setRows] = useState<HseViolationResponse[]>([]);
  const [statusCounts, setStatusCounts] = useState<Partial<Record<HseViolationStatus, number>>>({});
  const [status, setStatus] = useState<HseViolationStatus | "all">("all");
  const [search, setSearch] = useState("");
  const deferredSearch = useDebouncedValue(search.trim());
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [detail, setDetail] = useState<HseViolationResponse | null>(null);
  useEffect(() => {
    setDetail(null);
    const sourceId = sourceViolationId;
    if (!Number.isInteger(sourceId) || sourceId <= 0) return;
    let active = true;
    void adminApi
      .getHseViolation(projectId, sourceId)
      .then(({ data }) => {
        if (active) setDetail(data);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [projectId, sourceViolationId, uiError]);

  const [formOpen, setFormOpen] = useState(false);
  const [formMode, setFormMode] = useState<FormMode>("create");
  const [formRecord, setFormRecord] = useState<HseViolationResponse | null>(null);
  const [form, setForm] = useState<HseForm>(() => emptyForm());
  const [saving, setSaving] = useState(false);

  const [decisionAction, setDecisionAction] = useState<DecisionAction>(null);
  const [decisionRecord, setDecisionRecord] = useState<HseViolationResponse | null>(null);
  const [decisionReason, setDecisionReason] = useState("");
  const [remediationOwnerId, setRemediationOwnerId] = useState("");
  const [remediationNote, setRemediationNote] = useState("");
  const [noEvidenceReason, setNoEvidenceReason] = useState("");
  const [incidentCause, setIncidentCause] = useState("");
  const [closeAttempted, setCloseAttempted] = useState(false);
  const [acting, setActing] = useState(false);

  useEffect(() => {
    if (!canOpenProject) return;
    let active = true;
    void adminApi
      .getOperationalProject(projectId)
      .then(({ data }) => {
        if (active) setProject(data);
      })
      .catch((requestError) => {
        if (active) setError(uiError(requestError));
      });
    return () => {
      active = false;
    };
  }, [canOpenProject, projectId, uiError]);

  const [page, setPage] = useListPage(JSON.stringify([projectId, deferredSearch, status]));
  const [total, setTotal] = useState(0);
  useEffect(() => {
    if (!projectId) {
      setRows([]);
      setLoading(false);
      return;
    }
    let active = true;
    setLoading(true);
    setError(null);
    void Promise.all([
      adminApi.listHseViolations(projectId, {
        archived: archived || undefined,
        status: status === "all" ? undefined : status,
        search: deferredSearch || undefined,
        page,
        pageSize: 50,
      }),
      canOpenProject ? adminApi.getOperationalProjectTeam(projectId) : null,
    ])
      .then(([listResponse, teamResponse]) => {
        if (!active) return;
        setRows(listResponse.data.items ?? []);
        setTotal(listResponse.data.total);
        setStatusCounts(listResponse.data.statusCounts ?? {});
        const options = new Map<number, UserOption>();
        if (project?.projectManagerUserId) {
          options.set(project.projectManagerUserId, {
            id: project.projectManagerUserId,
            name: project.projectManagerName ?? `#${project.projectManagerUserId}`,
            roleLabelKey: "designProjects.team.role.ProjectManager",
          });
        }
        for (const member of teamResponse?.data.members.filter((item) => item.isActive) ?? []) {
          options.set(member.userId, { ...member, id: member.userId, name: member.userName });
        }
        setUsers(Array.from(options.values()));
      })
      .catch((requestError) => {
        if (active) setError(uiError(requestError));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [
    archived,
    canOpenProject,
    deferredSearch,
    projectId,
    project,
    status,
    page,
    reloadToken,
    uiError,
  ]);

  const refresh = async (focusId?: number) => {
    if (!projectId) return;
    const { data } = await adminApi.listHseViolations(projectId, {
      status: status === "all" ? undefined : status,
      search: deferredSearch || undefined,
      page,
      pageSize: 50,
    });
    setRows(data.items ?? []);
    setTotal(data.total);
    setStatusCounts(data.statusCounts ?? {});
    if (focusId) {
      const focused = await adminApi.getHseViolation(projectId, focusId);
      setDetail(focused.data);
    }
  };

  const openCreate = () => {
    setForm(emptyForm());
    setFormRecord(null);
    setFormMode("create");
    setFormOpen(true);
  };

  const openEdit = (row: HseViolationResponse, mode: FormMode) => {
    setForm(fromRecord(row));
    setFormRecord(row);
    setFormMode(mode);
    setFormOpen(true);
  };

  const buildFields = (): HseViolationFieldsRequest | null => {
    const serious = isSerious(form);
    if (
      !form.occurredAt ||
      !form.location.trim() ||
      !form.description.trim() ||
      !form.responsibleSiteUserId ||
      (!serious && !form.category.trim())
    )
      return null;
    const occurredAt = dateTimeLocalToIso(form.occurredAt);
    if (!occurredAt) return null;
    const remediationDeadline = dateTimeLocalToIso(form.remediationDeadline);
    // Never drop a deadline the user typed.
    if (form.remediationDeadline && !remediationDeadline) return null;
    return {
      offlineClientId: formRecord?.offlineClientId ?? randomId(),
      occurredAt,
      location: form.location.trim(),
      category: form.category.trim(),
      severity: form.severity,
      recordType: form.recordType,
      incidentKinds: form.recordType === "Incident" ? form.incidentKinds : [],
      seriouslyInjuredCount: form.seriouslyInjuredCount ? Number(form.seriouslyInjuredCount) : null,
      incidentCause: form.incidentCause.trim() || null,
      description: form.description.trim(),
      regulatoryReference: form.regulatoryReference.trim() || null,
      evidenceDocuments: formRecord?.evidenceDocuments ?? [],
      responsibleSiteUserId: Number(form.responsibleSiteUserId),
      remediationOwnerUserId: form.remediationOwnerUserId
        ? Number(form.remediationOwnerUserId)
        : null,
      remediationDeadline,
      remediationNote: form.remediationNote.trim() || null,
      penaltyReference: form.penaltyReference.trim() || null,
      penaltyAmount: form.penaltyAmount ? Number(form.penaltyAmount) : null,
    };
  };

  const saveForm = async () => {
    if (!projectId) return;
    const fields = buildFields();
    if (!fields || (formMode === "correct" && form.reason.trim().length < 3)) {
      toast({ title: t("hse.required"), variant: "destructive" });
      return;
    }
    setSaving(true);
    try {
      let saved: HseViolationResponse;
      if (formMode === "create") {
        saved = (await adminApi.createHseViolation(projectId, fields, randomId())).data;
      } else if (formMode === "edit" && formRecord) {
        const body: UpdateHseViolationRequest = { ...fields, rowVersion: formRecord.rowVersion };
        saved = (await adminApi.updateHseViolation(projectId, formRecord.id, body, randomId()))
          .data;
      } else if (formRecord) {
        const body: CorrectHseViolationRequest = {
          ...fields,
          rowVersion: formRecord.rowVersion,
          reason: form.reason.trim(),
        };
        saved = (await adminApi.correctHseViolation(projectId, formRecord.id, body, randomId()))
          .data;
      } else return;
      setFormOpen(false);
      setDetail(saved);
      await refresh(saved.id);
      toast({ title: t("hse.saved") });
    } catch (requestError) {
      // A closed record cannot take a new declaration, so "record it first" is no way out here.
      const code = (requestError as { response?: { data?: { code?: string } } }).response?.data
        ?.code;
      const newDuties =
        formMode === "correct" &&
        formRecord?.status === "Closed" &&
        code === "HSE_DECLARATIONS_PENDING";
      toast({
        title: newDuties ? t("hse.error.correctionNewDuties") : uiError(requestError),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  const transition = async (
    row: HseViolationResponse,
    action: "report" | "confirm" | "reject" | "remediate" | "cancel" | "close" | "reopen",
    extra: {
      reason?: string;
      remediationOwnerUserId?: number;
      remediationNote?: string;
      noEvidenceReason?: string;
      incidentCause?: string;
    } = {},
  ) => {
    if (!projectId) return;
    setActing(true);
    try {
      const { data } = await adminApi.transitionHseViolation(
        projectId,
        row.id,
        action,
        { ...extra, rowVersion: row.rowVersion },
        randomId(),
      );
      setDetail(data);
      setDecisionAction(null);
      await refresh(data.id);
      toast({
        title: t(action === "reopen" ? "admin.hseViolations.toast.reopened" : "hse.transitioned"),
      });
    } catch (requestError) {
      toast({ title: uiError(requestError), variant: "destructive" });
    } finally {
      setActing(false);
    }
  };

  const openDecision = (row: HseViolationResponse, action: DecisionAction) => {
    setDecisionRecord(row);
    setDecisionAction(action);
    setDecisionReason("");
    setRemediationOwnerId(row.remediationOwnerUserId ? String(row.remediationOwnerUserId) : "");
    setRemediationNote(row.remediationNote ?? "");
    setNoEvidenceReason("");
    setIncidentCause(row.incidentCause ?? "");
    setCloseAttempted(false);
  };

  const closing = decisionAction === "close" ? decisionRecord : null;
  const missing = closing ? missingFiles(closing) : null;
  const causeMissing = Boolean(closing?.incidentKinds.length) && !incidentCause.trim();
  const reasonShort = missing !== null && noEvidenceReason.trim().length < 3;

  const submitDecision = async () => {
    if (!decisionRecord || !decisionAction) return;
    if (decisionAction === "remediate") {
      if (!remediationOwnerId || !remediationNote.trim()) {
        toast({ title: t("hse.required"), variant: "destructive" });
        return;
      }
      await transition(decisionRecord, "remediate", {
        remediationOwnerUserId: Number(remediationOwnerId),
        remediationNote: remediationNote.trim(),
        incidentCause: incidentCause.trim() || undefined,
      });
      return;
    }
    if (decisionAction === "close") {
      setCloseAttempted(true);
      if (causeMissing || reasonShort) {
        focusFormField(causeMissing ? "incidentCause" : "noEvidenceReason");
        return;
      }
      await transition(decisionRecord, "close", {
        noEvidenceReason: noEvidenceReason.trim() || undefined,
        incidentCause: incidentCause.trim() || undefined,
      });
      return;
    }
    if (!decisionReason.trim()) return;
    await transition(decisionRecord, decisionAction, { reason: decisionReason.trim() });
  };

  const isOverdue = (row: HseViolationResponse) =>
    row.status === "Confirmed" &&
    Boolean(row.remediationDeadline) &&
    new Date(row.remediationDeadline!).getTime() < Date.now();

  const isOwnReport = (row: HseViolationResponse) =>
    row.reportedByUserId === currentUserId ||
    row.events.some((event) => event.type === "Created" && event.createdByUserId === currentUserId);

  const actionButtons = (row: HseViolationResponse) => (
    <div className="flex flex-wrap gap-2 empty:hidden [&>button]:h-auto [&>button]:min-h-9 [&>button]:max-w-full [&>button]:whitespace-normal pointer-coarse:[&>button]:min-h-11">
      {!row.archivedAt && (
        <>
          {canManage && row.status === "Draft" && (
            <>
              <Button size="sm" variant="outline" onClick={() => openEdit(row, "edit")}>
                <FilePenLine className="mr-2 h-4 w-4" />
                {t("hse.edit")}
              </Button>
              <Button size="sm" onClick={() => void transition(row, "report")}>
                <ShieldAlert className="mr-2 h-4 w-4" />
                {t("hse.action.report")}
              </Button>
            </>
          )}
          {canConfirm && row.status === "Reported" && (
            <>
              <Button
                size="sm"
                disabled={isOwnReport(row)}
                onClick={() => void transition(row, "confirm")}
              >
                <Check className="mr-2 h-4 w-4" />
                {t("hse.action.confirm")}
              </Button>
              <Button
                size="sm"
                variant="destructiveOutline"
                disabled={isOwnReport(row)}
                onClick={() => openDecision(row, "reject")}
              >
                <X className="mr-2 h-4 w-4" />
                {t("hse.action.reject")}
              </Button>
              {isOwnReport(row) && (
                <p className="w-full text-sm text-muted-foreground">
                  {t("hse.independentReviewRequired")}
                </p>
              )}
            </>
          )}
          {canManage && row.status === "Confirmed" && (
            <Button size="sm" onClick={() => openDecision(row, "remediate")}>
              <Wrench className="mr-2 h-4 w-4" />
              {t("hse.action.remediate")}
            </Button>
          )}
          {canConfirm && row.status === "Confirmed" && (
            <Button size="sm" variant="outline" onClick={() => openDecision(row, "cancel")}>
              <X className="mr-2 h-4 w-4" />
              {t("hse.action.cancel")}
            </Button>
          )}
          {canClose && row.status === "Remediated" && (
            <>
              <Button
                size="sm"
                disabled={row.closeExcludedUserIds.includes(currentUserId ?? 0)}
                onClick={() =>
                  !missingFiles(row) && (row.incidentKinds.length === 0 || row.incidentCause)
                    ? void transition(row, "close")
                    : openDecision(row, "close")
                }
              >
                <ClipboardCheck className="mr-2 h-4 w-4" />
                {t("hse.action.close")}
              </Button>
              {row.closeExcludedUserIds.includes(currentUserId ?? 0) && (
                <p className="w-full text-sm text-muted-foreground">
                  {t("admin.hseViolations.closeNotAllowed")}
                </p>
              )}
            </>
          )}
          {canConfirm && row.status === "Remediated" && (
            <Button size="sm" variant="outline" onClick={() => openDecision(row, "reopen")}>
              <X className="mr-2 h-4 w-4" />
              {t("admin.hseViolations.action.reopen")}
            </Button>
          )}
          {canConfirm && ["Confirmed", "Remediated", "Closed"].includes(row.status) && (
            <Button size="sm" variant="outline" onClick={() => openEdit(row, "correct")}>
              <FilePenLine className="mr-2 h-4 w-4" />
              {t("hse.correct")}
            </Button>
          )}
        </>
      )}
      <SiteRecordArchiveActions
        record={row}
        name={row.code}
        api={hseArchiveApi(projectId)}
        module="construction.hse"
        onChanged={() => {
          if (detail?.id === row.id) setDetail(null);
          setReloadToken((value) => value + 1);
        }}
      />
    </div>
  );

  return (
    <>
      <div className="space-y-4">
        <ListPanelFrame
          views={
            <ListTabs
              label={t("hse.field.status")}
              tabs={statusTabs(
                t("hse.allStatuses"),
                STATUSES,
                statusCounts,
                status === "all" ? "" : status,
                (item) => t(`hse.status.${item}`),
              )}
              value={status === "all" ? "" : status}
              onChange={(next) => setStatus(next || "all")}
            />
          }
          toolbar={
            <div className="flex w-full flex-wrap items-center gap-2">
              <div className="relative min-w-0 flex-1 basis-56 sm:max-w-md">
                <Search
                  className="pointer-events-none absolute left-3 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                  aria-hidden
                />
                <Input
                  id="hse-search"
                  type="search"
                  aria-label={t("hse.search")}
                  value={search}
                  placeholder={t("hse.searchPlaceholder")}
                  onChange={(event) => setSearch(event.target.value)}
                  className="pl-9 max-md:min-h-11"
                />
              </div>
              <div className="ml-auto flex flex-wrap items-center gap-2">
                <RecordArchiveViews
                  archived={archived}
                  onChange={(next) => {
                    setArchived(next);
                    setPage(1);
                    setDetail(null);
                  }}
                />
                {canManage && !archived && (
                  <Button onClick={openCreate}>
                    <Plus className="mr-2 h-4 w-4" />
                    {t("hse.new")}
                  </Button>
                )}
              </div>
            </div>
          }
          footer={
            <ListPagination
              page={page}
              pageSize={50}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <div className="p-3">
              <PageError message={error} onRetry={() => setReloadToken((value) => value + 1)} />
            </div>
          ) : (
            <RegisterTable
              label={t("nav.constructionHse")}
              rows={rows}
              emptyMessage={t(archived ? "recordArchive.empty" : "hse.empty")}
              onOpen={(row) => setDetail(row)}
              columns={[
                {
                  header: t("hse.field.description"),
                  className: "w-1/2",
                  cell: (row) => (
                    <>
                      <RecordName
                        title={<span className="line-clamp-2">{row.description}</span>}
                        code={row.code}
                        meta={[row.location, dateTime(row.occurredAt, lang)]}
                      />
                      {row.incidentKinds.length > 0 && (
                        <p className="text-xs font-medium text-destructive">
                          {row.incidentKinds
                            .map((kind) => t(`hse.incidentKind.${kind}`))
                            .join(", ")}
                          {row.pendingDuties.length > 0 &&
                            row.status !== "Rejected" &&
                            row.status !== "Cancelled" &&
                            ` · ${t("hse.duty.pendingBadge")}`}
                        </p>
                      )}
                      <RecordArchiveInfo record={row} />
                    </>
                  ),
                },
                {
                  header: t("hse.field.responsible"),
                  cell: (row) => (
                    <PersonChip
                      name={row.responsibleSiteUserName ?? `#${row.responsibleSiteUserId}`}
                      size="xs"
                    />
                  ),
                },
                {
                  header: t("hse.field.severity"),
                  cell: (row) => (
                    <span className={SEVERITY_CLASSES[row.severity]}>
                      {t(`hse.severity.${row.severity}`)}
                    </span>
                  ),
                },
                {
                  header: t("hse.field.status"),
                  cell: (row) => (
                    <span className="inline-flex flex-wrap items-center gap-2">
                      <ConstructionStatusBadge tone={HSE_STATUS_TONE[row.status]}>
                        {t(`hse.status.${row.status}`)}
                      </ConstructionStatusBadge>
                      {isOverdue(row) && (
                        <ConstructionStatusBadge tone="danger">
                          {t("admin.hseViolations.overdue")}
                        </ConstructionStatusBadge>
                      )}
                      <ArchivedBadge record={row} />
                    </span>
                  ),
                },
              ]}
            />
          )}
        </ListPanelFrame>
      </div>

      <Sheet
        open={Boolean(detail)}
        onOpenChange={(open) => {
          if (!open) setDetail(null);
        }}
      >
        <SheetContent className="w-full overflow-y-auto sm:max-w-xl">
          {detail && (
            <div className="min-w-0 space-y-5 [overflow-wrap:anywhere]">
              <SheetHeader>
                <SheetTitle className="flex flex-wrap items-center gap-x-3 gap-y-1 pr-7">
                  <span>{detail.code}</span>
                  <ConstructionStatusBadge tone={HSE_STATUS_TONE[detail.status]}>
                    {t(`hse.status.${detail.status}`)}
                  </ConstructionStatusBadge>
                  {isOverdue(detail) && (
                    <ConstructionStatusBadge tone="danger">
                      {t("admin.hseViolations.overdue")}
                    </ConstructionStatusBadge>
                  )}
                  <ArchivedBadge record={detail} />
                </SheetTitle>
              </SheetHeader>
              <div className="min-w-0 divide-y divide-border/80">
                <div className="flex flex-col gap-3 pb-4">
                  <p className="text-sm font-semibold text-foreground">{detail.description}</p>
                  <p className="text-xs text-muted-foreground">
                    {detail.recordType === "Incident" && `${t("hse.recordType.Incident")} · `}
                    {[detail.category, detail.location].filter(Boolean).join(" — ")}
                  </p>
                  {detail.remediationNote && (
                    <div className="text-sm">
                      <p className="font-semibold text-foreground">
                        {t("hse.field.remediationNote")}
                      </p>
                      <p className="mt-1">{detail.remediationNote}</p>
                    </div>
                  )}
                  {canManage &&
                    detail.status === "Draft" &&
                    !detail.evidence.some((file) => file.kind === "Violation") && (
                      <p className="text-sm text-muted-foreground">
                        {t("admin.hseViolations.evidence.noPhotoWarning")}
                      </p>
                    )}
                  {actionButtons(detail)}
                </div>
                <dl className="grid gap-x-6 gap-y-4 py-4 sm:grid-cols-2">
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">{t("hse.field.occurredAt")}</dt>
                    <dd className="mt-1 font-mono text-sm font-medium tabular-nums">
                      {dateTime(detail.occurredAt, lang)}
                    </dd>
                  </div>
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">{t("hse.field.severity")}</dt>
                    <dd className="mt-1 text-sm font-medium">
                      <span className={SEVERITY_CLASSES[detail.severity]}>
                        {t(`hse.severity.${detail.severity}`)}
                      </span>
                    </dd>
                  </div>
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">{t("hse.field.responsible")}</dt>
                    <dd className="mt-1 text-sm font-medium">
                      <PersonChip
                        name={detail.responsibleSiteUserName ?? `#${detail.responsibleSiteUserId}`}
                        size="xs"
                      />
                    </dd>
                  </div>
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">
                      {t("hse.field.remediationOwner")}
                    </dt>
                    <dd className="mt-1 text-sm font-medium">
                      {detail.remediationOwnerUserName ? (
                        <PersonChip name={detail.remediationOwnerUserName} size="xs" />
                      ) : (
                        "—"
                      )}
                    </dd>
                  </div>
                </dl>
                {detail.incidentKinds.length > 0 && (
                  <HseIncidentPanel
                    key={`incident-${detail.id}`}
                    projectId={projectId}
                    record={detail}
                    canManage={canManage}
                    isProjectManager={project?.projectManagerUserId === currentUserId}
                    onChanged={(next) => {
                      setDetail((current) => (current?.id === next.id ? next : current));
                      setRows((current) => current.map((row) => (row.id === next.id ? next : row)));
                    }}
                  />
                )}
                <HseEvidence
                  key={detail.id}
                  projectId={projectId}
                  record={detail}
                  canManage={canManage}
                  onChanged={(next) => {
                    // A long upload must not reopen a record the user has already left.
                    setDetail((current) => (current?.id === next.id ? next : current));
                    setRows((current) => current.map((row) => (row.id === next.id ? next : row)));
                  }}
                />
                {detail.recordType === "Violation" &&
                  ["Confirmed", "Remediated", "Closed", "Cancelled"].includes(detail.status) &&
                  (has(ADMIN_PERMS.constructionHseConfirm) ||
                    has(ADMIN_PERMS.constructionHseFineApprove) ||
                    has(ADMIN_PERMS.financePaymentsManage) ||
                    has(ADMIN_PERMS.financeCorrectionsReverse)) && (
                    <HseFinePanel
                      key={`fine-${detail.id}`}
                      projectId={projectId}
                      record={detail}
                      canManage={canManage}
                      onRecordChanged={(next) => {
                        setDetail((current) => (current?.id === next.id ? next : current));
                        setRows((current) =>
                          current.map((row) => (row.id === next.id ? next : row)),
                        );
                      }}
                    />
                  )}
                <section className="pt-4">
                  <h2 className="mb-3 text-sm font-semibold text-foreground">{t("hse.history")}</h2>
                  <ol className="space-y-3 border-l border-border pl-4">
                    {detail.events.map((event) => (
                      <li key={event.id} className="text-sm">
                        <p className="font-semibold text-foreground">
                          {event.type === "Correction"
                            ? t("hse.correct")
                            : event.type === "Declaration"
                              ? t("hse.event.declaration")
                              : t(`hse.status.${event.toStatus}`)}
                        </p>
                        <p className="text-xs text-muted-foreground">
                          {dateTime(event.createdAt, lang)} -{" "}
                          {event.createdByName ?? `#${event.createdByUserId}`}
                        </p>
                        {event.reason && (
                          <p className="mt-1 text-foreground">
                            {event.type === "Declaration"
                              ? // The line starts with the duty's code.
                                event.reason.replace(/^\w+/, (duty) => t(`hse.duty.${duty}`))
                              : event.reason}
                          </p>
                        )}
                      </li>
                    ))}
                  </ol>
                </section>
              </div>
            </div>
          )}
        </SheetContent>
      </Sheet>

      <Dialog open={formOpen} onOpenChange={setFormOpen}>
        <DialogContent className="max-h-[92vh] max-w-2xl overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {formMode === "create"
                ? t("hse.new")
                : formMode === "edit"
                  ? t("hse.edit")
                  : t("hse.correct")}
            </DialogTitle>
          </DialogHeader>
          {formMode !== "correct" && (
            <p className="text-sm text-muted-foreground">{t("hse.formIntro")}</p>
          )}
          <div className="grid gap-4 sm:grid-cols-2">
            <Field label={t("hse.field.recordType")}>
              <Select
                value={form.recordType}
                onValueChange={(value) => setForm({ ...form, recordType: value as HseRecordType })}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {RECORD_TYPES.map((item) => (
                    <SelectItem key={item} value={item}>
                      {t(`hse.recordType.${item}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </Field>
            {form.recordType === "Incident" && (
              <fieldset className="space-y-2 sm:col-span-2">
                <legend className="text-sm font-medium">{t("hse.field.incidentKinds")}</legend>
                <p className="text-xs text-muted-foreground">{t("hse.hint.incidentKinds")}</p>
                {INCIDENT_KINDS.map((kind) => (
                  <label key={kind} className="flex min-h-11 items-center gap-2 text-sm sm:min-h-8">
                    <Checkbox
                      checked={form.incidentKinds.includes(kind)}
                      onCheckedChange={(checked) =>
                        setForm({
                          ...form,
                          incidentKinds: checked
                            ? [...form.incidentKinds, kind]
                            : form.incidentKinds.filter((item) => item !== kind),
                          severity: checked ? "Critical" : form.severity,
                        })
                      }
                    />
                    {t(`hse.incidentKind.${kind}`)}
                  </label>
                ))}
                {isSerious(form) &&
                  form.incidentKinds.some((kind) => !formRecord?.incidentKinds.includes(kind)) && (
                    <p role="alert" className="text-sm text-destructive">
                      {t(
                        formMode === "correct"
                          ? "hse.incident.correctionSendsAlert"
                          : "hse.incident.saveSendsAlert",
                      )}
                    </p>
                  )}
              </fieldset>
            )}
            {form.recordType === "Incident" && form.incidentKinds.includes("SeriousInjury") && (
              <Field
                label={t("hse.field.seriouslyInjuredCount")}
                hint={t("hse.hint.seriouslyInjuredCount")}
              >
                <Input
                  type="number"
                  min="1"
                  step="1"
                  value={form.seriouslyInjuredCount}
                  onChange={(event) =>
                    setForm({ ...form, seriouslyInjuredCount: event.target.value })
                  }
                />
              </Field>
            )}
            <Field
              label={t("hse.field.occurredAt")}
              hint={t(
                form.recordType === "Incident"
                  ? "hse.hint.incidentOccurredAt"
                  : "hse.hint.occurredAt",
              )}
              required
            >
              <Input
                type="datetime-local"
                value={form.occurredAt}
                onChange={(event) => setForm({ ...form, occurredAt: event.target.value })}
              />
            </Field>
            <Field label={t("hse.field.location")} hint={t("hse.hint.location")} required>
              <Input
                value={form.location}
                maxLength={300}
                placeholder={t("hse.placeholder.location")}
                onChange={(event) => setForm({ ...form, location: event.target.value })}
              />
            </Field>
            <Field
              label={t(
                form.recordType === "Incident"
                  ? "hse.field.incidentCategory"
                  : "hse.field.category",
              )}
              hint={t(
                form.recordType === "Incident" ? "hse.hint.incidentCategory" : "hse.hint.category",
              )}
              required={!isSerious(form)}
            >
              <Input
                value={form.category}
                maxLength={100}
                placeholder={t(
                  form.recordType === "Incident"
                    ? "hse.placeholder.incidentCategory"
                    : "hse.placeholder.category",
                )}
                onChange={(event) => setForm({ ...form, category: event.target.value })}
              />
            </Field>
            <Field label={t("hse.field.severity")}>
              <Select
                value={form.severity}
                onValueChange={(value) =>
                  setForm({ ...form, severity: value as HseViolationSeverity })
                }
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {SEVERITIES.map((item) => (
                    <SelectItem key={item} value={item}>
                      {t(`hse.severity.${item}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </Field>
            <div className="sm:col-span-2">
              <Field label={t("hse.field.description")} hint={t("hse.hint.description")} required>
                <Textarea
                  value={form.description}
                  maxLength={4000}
                  rows={4}
                  placeholder={t("hse.placeholder.description")}
                  onChange={(event) => setForm({ ...form, description: event.target.value })}
                />
              </Field>
            </div>
            <Field
              label={t("hse.field.responsible")}
              hint={t(
                form.recordType === "Incident"
                  ? "hse.hint.incidentResponsible"
                  : "hse.hint.responsible",
              )}
              required
            >
              <UserSelect
                value={form.responsibleSiteUserId}
                users={users}
                onChange={(value) => setForm({ ...form, responsibleSiteUserId: value })}
              />
            </Field>
            <Field
              label={t("hse.field.regulatoryReference")}
              hint={t("hse.hint.regulatoryReference")}
            >
              <Input
                value={form.regulatoryReference}
                maxLength={500}
                placeholder={t("hse.placeholder.regulatoryReference")}
                onChange={(event) => setForm({ ...form, regulatoryReference: event.target.value })}
              />
            </Field>
            <Field label={t("hse.field.remediationOwner")} hint={t("hse.hint.remediationOwner")}>
              <UserSelect
                value={form.remediationOwnerUserId}
                users={users}
                optional
                onChange={(value) => setForm({ ...form, remediationOwnerUserId: value })}
              />
            </Field>
            <Field
              label={t("hse.field.remediationDeadline")}
              hint={t("hse.hint.remediationDeadline")}
            >
              <Input
                type="datetime-local"
                value={form.remediationDeadline}
                onChange={(event) => setForm({ ...form, remediationDeadline: event.target.value })}
              />
            </Field>
            <div className="sm:col-span-2">
              <Field label={t("hse.field.remediationNote")} hint={t("hse.hint.remediationNote")}>
                <Textarea
                  value={form.remediationNote}
                  maxLength={4000}
                  onChange={(event) => setForm({ ...form, remediationNote: event.target.value })}
                />
              </Field>
            </div>
            {form.recordType === "Incident" && (
              <div className="sm:col-span-2">
                <Field label={t("hse.field.incidentCause")} hint={t("hse.hint.incidentCause")}>
                  <Textarea
                    value={form.incidentCause}
                    maxLength={4000}
                    onChange={(event) => setForm({ ...form, incidentCause: event.target.value })}
                  />
                </Field>
              </div>
            )}
            {canConfirm && (
              <>
                <Field
                  label={t("hse.field.penaltyReference")}
                  hint={t("hse.hint.penaltyReference")}
                >
                  <Input
                    value={form.penaltyReference}
                    maxLength={200}
                    onChange={(event) => setForm({ ...form, penaltyReference: event.target.value })}
                  />
                </Field>
                <Field label={t("hse.field.penaltyAmount")} hint={t("hse.hint.penaltyAmount")}>
                  <Input
                    type="number"
                    min="0"
                    step="0.01"
                    value={form.penaltyAmount}
                    onChange={(event) => setForm({ ...form, penaltyAmount: event.target.value })}
                  />
                </Field>
              </>
            )}
            {formMode === "correct" && (
              <div className="sm:col-span-2">
                <Field label={t("hse.field.reason")} hint={t("hse.hint.reason")} required>
                  <Textarea
                    value={form.reason}
                    minLength={3}
                    maxLength={2000}
                    onChange={(event) => setForm({ ...form, reason: event.target.value })}
                  />
                </Field>
              </div>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setFormOpen(false)}>
              {t("hse.cancel")}
            </Button>
            <Button disabled={saving} onClick={() => void saveForm()}>
              {t("hse.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={Boolean(decisionAction)}
        onOpenChange={(open) => {
          if (!open) setDecisionAction(null);
        }}
      >
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {decisionAction === "reopen"
                ? t("admin.hseViolations.action.reopen")
                : decisionAction
                  ? t(`hse.action.${decisionAction}`)
                  : ""}
            </DialogTitle>
          </DialogHeader>
          {(decisionAction === "remediate" || decisionAction === "close") &&
            (decisionRecord?.incidentKinds.length ?? 0) > 0 && (
              <Field
                label={t("hse.field.incidentCause")}
                hint={t("hse.hint.incidentCause")}
                required={decisionAction === "close"}
                field="incidentCause"
                error={
                  closeAttempted && causeMissing ? t("hse.error.incidentCauseRequired") : undefined
                }
              >
                <Textarea
                  value={incidentCause}
                  maxLength={4000}
                  onChange={(event) => setIncidentCause(event.target.value)}
                />
              </Field>
            )}
          {decisionAction === "remediate" ? (
            <div className="space-y-4">
              <Field label={t("hse.field.remediationOwner")} required>
                <UserSelect
                  value={remediationOwnerId}
                  users={users}
                  onChange={setRemediationOwnerId}
                />
              </Field>
              <Field
                label={t("hse.field.remediationNote")}
                hint={t("hse.hint.remediationNote")}
                required
              >
                <Textarea
                  value={remediationNote}
                  maxLength={4000}
                  onChange={(event) => setRemediationNote(event.target.value)}
                />
              </Field>
            </div>
          ) : decisionAction === "close" ? (
            !missing ? null : (
              <Field
                label={t(MISSING_FILE_TEXT[missing][0])}
                hint={t(MISSING_FILE_TEXT[missing][1])}
                required
                field="noEvidenceReason"
                error={
                  closeAttempted && reasonShort ? t("admin.hseViolations.reasonLength") : undefined
                }
              >
                <Textarea
                  value={noEvidenceReason}
                  minLength={3}
                  maxLength={500}
                  onChange={(event) => setNoEvidenceReason(event.target.value)}
                />
              </Field>
            )
          ) : (
            <Field
              label={t("hse.field.reason")}
              hint={
                decisionAction === "reopen"
                  ? t("admin.hseViolations.dialog.reopenDescription")
                  : t("hse.hint.reason")
              }
              required
            >
              <Textarea
                value={decisionReason}
                maxLength={2000}
                onChange={(event) => setDecisionReason(event.target.value)}
              />
            </Field>
          )}
          <DialogFooter>
            <Button variant="outline" onClick={() => setDecisionAction(null)}>
              {t("hse.cancel")}
            </Button>
            <Button disabled={acting} onClick={() => void submitDecision()}>
              {t("hse.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </>
  );
};

const Field = ({
  label,
  hint,
  required = false,
  field,
  error,
  children,
}: {
  label: string;
  hint?: string;
  required?: boolean;
  field?: string;
  error?: string;
  children: React.ReactNode;
}) => {
  const hintId = useId();
  const errorId = useId();
  const describedBy = [hint && hintId, error && errorId].filter(Boolean).join(" ");
  return (
    <FieldScope className="space-y-1.5" data-form-field={field}>
      <Label>
        {label}
        {required && (
          <span className="ml-0.5 text-destructive" aria-hidden="true">
            *
          </span>
        )}
      </Label>
      {isValidElement(children)
        ? cloneElement(children as React.ReactElement<Record<string, unknown>>, {
            "aria-describedby": describedBy || undefined,
            "aria-required": required || undefined,
            "aria-invalid": error ? true : undefined,
          })
        : children}
      {hint && (
        <p id={hintId} className="text-xs text-muted-foreground">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </FieldScope>
  );
};

const UserSelect = ({
  value,
  users,
  optional = false,
  onChange,
}: {
  value: string;
  users: UserOption[];
  optional?: boolean;
  onChange: (value: string) => void;
}) => {
  const { t } = useI18n();
  return (
    <SearchableSelect
      ariaLabel={t("people.select")}
      value={value || (optional ? "none" : "")}
      onChange={(next) => onChange(next === "none" ? "" : next)}
      options={[
        ...(optional ? [{ value: "none", label: t("designProjects.team.value.none") }] : []),
        ...users.map((user) => ({ ...personOption(user, t), value: String(user.id) })),
      ]}
    />
  );
};
