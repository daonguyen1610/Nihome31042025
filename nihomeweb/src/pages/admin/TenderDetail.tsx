import { Fragment } from "react";
import { useConfirm } from "@/components/ui/confirmation";
import { isAxiosError } from "axios";
import { useAppSelector } from "@/store";
import { ReminderDaysField } from "@/components/admin/ReminderDaysField";
import { useResponsibleOptions, withCurrentPerson } from "@/hooks/useResponsibleOptions";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
} from "@/components/admin/RecordArchive";
import { tenderArchiveApi } from "@/services/admin/recordArchiveApi";
import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { getUiError } from "@/lib/apiError";
import { collectLookupPages } from "@/lib/pagination";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { personOption } from "@/lib/people";
import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import {
  AlertTriangle,
  ArrowLeft,
  Calendar,
  CheckCircle2,
  Circle,
  ChevronDown,
  ClipboardList,
  Clock,
  Pencil,
  FileSpreadsheet,
  History,
  Library,
  Loader2,
  Plus,
  Trash2,
  Trophy,
  Upload,
  UserRound,
  X,
  XCircle,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import TenderEstimatePanel from "./TenderEstimatePanel";
import TenderStagePanel, { needsTenderStageApproval } from "./TenderStagePanel";
import {
  countOpenChecklistItems,
  getTenderReadiness,
  isChecklistItemOpen,
  type TenderReadinessStep,
} from "./tenderChecklist";
import { useI18n } from "@/lib/i18n";
import { useBusinessFileCheck } from "@/hooks/useBusinessFileCheck";
import { BUSINESS_FILE_ACCEPT } from "@/lib/businessFileRules";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { PageLoading, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
import { Textarea } from "@/components/ui/textarea";
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  adminApi,
  type CapabilityDocumentResponse,
  type DepartmentWorkPackageResponse,
  type MasterDataOption,
  type OpportunityResponse,
  type TenderAssigneeOptionResponse,
  type TenderChecklistItemResponse,
  type TenderChecklistItemStatus,
  type TenderResponse,
  type TenderStatus,
  type TenderTimelineEvent,
} from "@/services/adminApi";
import {
  daysUntil,
  formatDate as formatDateInZone,
  formatDateTime as formatDateTimeInZone,
  toDateTimeLocalValue,
  toDate,
  todayIsoDate,
} from "@/lib/displaySettings";
import { rfqApi, type RfqHeader } from "@/services/rfqApi";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";
import { PersonChip } from "@/components/admin/PersonChip";
import { TENDER_STATUS_STYLES as STATUS_BADGE_STYLES } from "@/lib/crmStatusStyles";

// ---------------------------- shared helpers ----------------------------

const CHECKLIST_STATUS_STYLES: Record<TenderChecklistItemStatus, string> = {
  NotStarted: STATUS_TONE_CLASSES.muted,
  Preparing: STATUS_TONE_CLASSES.warning,
  Done: STATUS_TONE_CLASSES.success,
  Submitted: STATUS_TONE_CLASSES.info,
  NotApplicable: STATUS_TONE_CLASSES.muted,
};

const CHECKLIST_STATUSES: TenderChecklistItemStatus[] = [
  "NotStarted",
  "Preparing",
  "Done",
  "Submitted",
  "NotApplicable",
];

const DEADLINE_ALERT_DAYS = 3;

const formatDate = (
  iso?: string | null,
  lang: string = "vi",
  options?: Intl.DateTimeFormatOptions,
): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang, options);
  } catch {
    return iso;
  }
};

const formatDateTime = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateTimeInZone(iso, lang);
  } catch {
    return iso;
  }
};

const toDateInputValue = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

const todayDateInputValue = () => todayIsoDate();

// ---------------------------- header ----------------------------

interface HeaderProps {
  tender: TenderResponse;
  canRequestFinance: boolean;
  nextStep?: ReactNode;
  archiveActions: ReactNode;
}

const HeaderCard = ({ tender, canRequestFinance, nextStep, archiveActions }: HeaderProps) => {
  const { t, lang } = useI18n();
  const days = daysUntil(tender.submissionDeadline ?? "");
  const isTerminal =
    tender.status === "Won" || tender.status === "Lost" || tender.status === "Cancelled";
  // The deadline only counts until the file is submitted.
  const awaitsSubmission = tender.status === "Preparing";

  return (
    <div className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card erp-surface">
      <div className="flex flex-col items-stretch gap-3 p-5 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0 flex-1">
          <div className="text-sm text-muted-foreground">
            <Link
              to="/admin/tenders"
              className="inline-flex items-center gap-1 pointer-coarse:py-1.5 transition-colors hover:text-foreground"
            >
              <ArrowLeft className="h-4 w-4" />
              {t("tenders.detail.back")}
            </Link>
          </div>
          <div className="mt-2 flex flex-wrap items-center gap-2.5">
            <h1 className="text-xl font-semibold tracking-tight sm:text-2xl min-w-0 text-foreground [overflow-wrap:anywhere]">
              {tender.name}
            </h1>
            <Badge className={cn("border", STATUS_BADGE_STYLES[tender.status])} variant="outline">
              {t(`tenders.status.${tender.status}`)}
            </Badge>
            <ArchivedBadge record={tender} />
          </div>
          <div className="mt-2 flex min-w-0 flex-wrap items-center gap-x-2.5 gap-y-1.5 text-sm text-muted-foreground">
            <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-medium text-foreground">
              {tender.code}
            </span>
            <span className="font-medium text-foreground/90">
              {tender.customerName} <ArchivedBadge archived={tender.customerArchived} />
            </span>
            <span aria-hidden="true" className="text-border">
              ·
            </span>
            <span className="inline-flex flex-wrap items-center gap-1.5">
              {t("tenders.field.preparer")}:
              {tender.preparerName ? <PersonChip name={tender.preparerName} size="xs" /> : "—"}
            </span>
          </div>
          {tender.stageApproverName && !isTerminal && (
            <p className="mt-2 text-sm [overflow-wrap:anywhere]">
              {t("approvalEmail.awaiting", { name: tender.stageApproverName })}
            </p>
          )}
          <RecordArchiveInfo record={tender} />
        </div>
        <div className="flex flex-wrap gap-2">
          {archiveActions}
          {canRequestFinance && tender.operationalProjectId && tender.status === "Preparing" ? (
            <Button
              asChild
              variant="outline"
              className="h-auto min-h-10 w-full whitespace-normal text-center sm:w-auto sm:shrink-0"
            >
              <Link
                to={`/admin/work-packages?create=1&purpose=FinanceTenderReview&projectId=${tender.operationalProjectId}&tenderId=${tender.id}`}
              >
                <CheckCircle2 className="mr-1 h-4 w-4 shrink-0" />
                {t("tenders.action.requestFinanceReview")}
              </Link>
            </Button>
          ) : null}
        </div>
      </div>

      {nextStep}
      <div className="grid divide-y divide-border/80 border-t border-border/80 sm:grid-cols-3 sm:divide-x sm:divide-y-0">
        <div
          className={cn(
            "px-5 py-3.5",
            !awaitsSubmission
              ? "bg-muted/20"
              : days < 0
                ? "bg-danger-soft"
                : days <= DEADLINE_ALERT_DAYS
                  ? "bg-warning-soft"
                  : "bg-muted/20",
          )}
        >
          <div className="text-xs font-medium text-muted-foreground">
            {t("tenders.field.deadline")}
          </div>
          <div className="mt-1 font-mono text-base font-semibold tabular-nums text-foreground">
            {formatDateTimeInZone(toDate(tender.submissionDeadline ?? ""), lang)}
          </div>
          {awaitsSubmission && tender.submissionDeadline ? (
            <div
              className={cn(
                "mt-1 inline-flex items-center gap-1 text-xs font-medium",
                days < 0
                  ? "text-danger-strong"
                  : days <= DEADLINE_ALERT_DAYS
                    ? "text-warning-strong"
                    : "text-muted-foreground",
              )}
            >
              <Clock className="h-3.5 w-3.5" />
              {days < 0
                ? t("tenders.detail.header.overdue").replace("{days}", groupNumber(-days))
                : t("tenders.detail.header.countdown").replace("{days}", groupNumber(days))}
            </div>
          ) : null}
        </div>
        <div className="bg-muted/20 px-5 py-3.5">
          <div className="text-xs font-medium text-muted-foreground">
            {t("tenders.detail.header.checklistProgress")}
          </div>
          <div className="mt-1.5 flex items-center gap-2.5">
            <Progress
              aria-label={t("tenders.detail.header.checklistProgress")}
              value={tender.checklistCompletionPercent}
              className="h-2 flex-1"
            />
            <span className="font-mono text-base font-semibold tabular-nums text-foreground">
              {tender.checklistCompletionPercent}%
            </span>
          </div>
          <div className="mt-1 text-xs text-muted-foreground">
            {t("tenders.detail.checklist.percentDone").replace(
              "{percent}",
              String(tender.checklistCompletionPercent),
            )}
          </div>
        </div>
        <div className="bg-muted/20 px-5 py-3.5">
          <div className="text-xs font-medium text-muted-foreground">
            {t("tenders.field.openingDate")}
          </div>
          <div className="mt-1 font-mono text-base font-semibold tabular-nums text-foreground">
            {formatDate(tender.openingDate)}
          </div>
          {tender.infoSource ? (
            <div className="mt-1 text-xs text-muted-foreground break-words">
              {t("tenders.field.infoSource")}: {tender.infoSource}
            </div>
          ) : null}
        </div>
      </div>
    </div>
  );
};

// ---------------------------- info tab ----------------------------

const InfoTab = ({
  tender,
  canManage,
  onUploadInvitation,
  onSaved,
}: {
  tender: TenderResponse;
  canManage: boolean;
  onUploadInvitation: (files: File[]) => Promise<void>;
  onSaved: (tender: TenderResponse) => void;
}) => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const editable = canManage && tender.status === "Preparing";
  const personOptions = useResponsibleOptions(editable);
  const [preparer, setPreparer] = useState(tender.preparerUserId?.toString() ?? "none");
  const [reminder, setReminder] = useState(tender.deadlineReminderDays);
  const [saving, setSaving] = useState(false);
  const [saveError, setSaveError] = useState<string | null>(null);
  const save = async () => {
    setSaving(true);
    setSaveError(null);
    try {
      const { data } = await adminApi.updateTender(tender.id, {
        rowVersion: tender.rowVersion,
        preparerUserId: preparer === "none" ? null : Number(preparer),
        deadlineReminderDays: reminder,
      });
      onSaved(data);
      toast({ title: t("tenders.detail.saved") });
    } catch (err) {
      setSaveError(uiError(err));
    } finally {
      setSaving(false);
    }
  };
  const invitationFileRef = useRef<HTMLInputElement>(null);
  // The page heading already shows the code, customer, preparer, status and key dates.
  const rows: [string, string][] = [
    [t("tenders.field.invitationReceivedAt"), formatDateTime(tender.invitationReceivedAt, lang)],
    [t("tenders.field.invitationReference"), tender.invitationReference ?? "—"],
    [t("tenders.field.invitationSource"), tender.invitationSource || "—"],
    [t("tenders.field.invitationReceivedBy"), tender.invitationReceivedByName || "—"],
    [t("tenders.field.invitationPortalUrl"), tender.invitationPortalUrl || "—"],
    [t("tenders.field.submittedAt"), formatDateTime(tender.submittedAt, lang)],
    [t("tenders.field.updatedAt"), formatDateTime(tender.updatedAt, lang)],
  ];

  return (
    <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
      <dl className="grid gap-x-6 gap-y-4 p-5 sm:grid-cols-2 lg:grid-cols-3">
        {rows.map(([label, value]) => (
          <div key={label} className="min-w-0">
            <dt className="text-xs text-muted-foreground">{label}</dt>
            <dd className="mt-1 break-words text-sm font-medium text-foreground">{value}</dd>
          </div>
        ))}
      </dl>
      {editable && (
        <div className="p-5">
          <Button variant="outline" asChild>
            <Link to={`/admin/tenders?edit=${tender.id}`}>
              <Pencil className="mr-1.5 h-4 w-4" />
              {t("tenders.detail.editInfo")}
            </Link>
          </Button>
        </div>
      )}
      <div className="grid gap-3 p-5 sm:grid-cols-2 sm:items-end">
        <FieldScope className="space-y-1">
          <Label>{t("tenders.field.preparer")}</Label>
          <SearchableSelect
            value={preparer}
            onChange={setPreparer}
            disabled={!editable || saving}
            options={[
              { value: "none", label: t("tenders.detail.checklist.noOwner") },
              ...withCurrentPerson(personOptions, tender.preparerUserId, tender.preparerName),
            ]}
          />
        </FieldScope>
        <ReminderDaysField
          id="tender-info-reminder-days"
          value={reminder}
          onChange={setReminder}
          disabled={!editable || saving}
        />
        {!tender.preparerUserId && tender.status === "Preparing" && (
          <p className="text-sm text-muted-foreground sm:col-span-2">
            {t("tenders.preparer.unassignedHint")}
          </p>
        )}
        {saveError && (
          <p className="text-sm text-destructive" role="alert">
            {saveError}
          </p>
        )}
        {editable && (
          <div className="sm:col-span-2">
            <Button
              disabled={
                saving ||
                (preparer === (tender.preparerUserId?.toString() ?? "none") &&
                  reminder === tender.deadlineReminderDays)
              }
              onClick={() => void save()}
            >
              {t("common.save")}
            </Button>
          </div>
        )}
      </div>
      <div className="p-5">
        <div className="flex flex-col gap-2 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h3 className="text-sm font-semibold text-foreground flex items-center gap-2">
              {t("tenders.invitationDocuments.title")}
              <InfoTip>{t("tenders.invitationDocuments.hint")}</InfoTip>
            </h3>
          </div>
          {canManage ? (
            <>
              <input
                ref={invitationFileRef}
                type="file"
                className="hidden"
                accept={BUSINESS_FILE_ACCEPT}
                multiple
                onChange={(event) => {
                  const files = Array.from(event.target.files ?? []);
                  event.target.value = "";
                  if (files.length > 0) void onUploadInvitation(files);
                }}
              />
              <Button
                size="sm"
                variant="outline"
                onClick={() => invitationFileRef.current?.click()}
              >
                <Upload className="mr-1 h-4 w-4" />
                {t("tenders.invitationDocuments.upload")}
              </Button>
            </>
          ) : null}
        </div>
        {tender.invitationDocuments.length === 0 ? (
          <p className="mt-3 text-sm text-muted-foreground">
            {t("tenders.invitationDocuments.empty")}
          </p>
        ) : (
          <ul className="mt-3 space-y-2">
            {tender.invitationDocuments.map((document) => (
              <li key={document.id} className="rounded border bg-muted/30 px-3 py-2 text-sm">
                <span className="break-all font-medium">
                  {document.originalFileName ?? document.externalUrl}
                </span>
                <span className="ml-2 text-xs text-muted-foreground">
                  {formatDateTime(document.createdAt, lang)}
                </span>
                {document.originalFileName && (
                  <AdminFilePreview
                    fileName={document.originalFileName}
                    fetchFile={async () =>
                      (await adminApi.getTenderInvitationDocumentContent(tender.id, document.id))
                        .data
                    }
                  />
                )}
              </li>
            ))}
          </ul>
        )}
      </div>
      {tender.note ? (
        <div className="p-5">
          <div className="text-sm font-semibold text-foreground">{t("tenders.field.note")}</div>
          <p className="mt-2 whitespace-pre-wrap break-words text-sm text-foreground">
            {tender.note}
          </p>
        </div>
      ) : null}
    </div>
  );
};

// ---------------------------- checklist tab ----------------------------

interface ChecklistTabProps {
  tender: TenderResponse;
  planPackages: DepartmentWorkPackageResponse[];
  assignees: TenderAssigneeOptionResponse[] | null;
  canManage: boolean;
  onPatch: (
    itemId: number,
    body: Parameters<typeof adminApi.updateTenderChecklistItem>[2],
  ) => Promise<boolean>;
  onUpload: (itemId: number, file: File) => Promise<void>;
  onCreate: (body: Parameters<typeof adminApi.createTenderChecklistItem>[1]) => Promise<boolean>;
  onDelete: (itemId: number) => Promise<void>;
  onOpenLibrary: (itemId: number) => void;
  isTerminal: boolean;
}

const ChecklistTab = ({
  tender,
  planPackages,
  assignees,
  canManage,
  onPatch,
  onUpload,
  onCreate,
  onDelete,
  onOpenLibrary,
  isTerminal,
}: ChecklistTabProps) => {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  const { has } = usePermissions();
  const canReadLibrary = has(ADMIN_PERMS.capabilityDocs);
  const uiError = useUiError();
  const disabled = !canManage || isTerminal;
  const gateLocked =
    tender.status === "Preparing" &&
    tender.stage === "Submission" &&
    !tender.gateTwoApprovedAt &&
    Boolean(tender.stageApproverUserId || tender.gateTwoCheckedAt);
  const canEdit = (item: TenderChecklistItemResponse) =>
    !disabled && !(gateLocked && item.isRequired);
  const canProgress = (item: TenderChecklistItemResponse) =>
    !isTerminal &&
    !tender.archivedAt &&
    !(gateLocked && item.isRequired) &&
    (canManage || (item.ownerUserId === currentUserId && has(ADMIN_PERMS.workPackagesProgress)));
  const statusChoices = (item: TenderChecklistItemResponse) => {
    const uploadedBy = item.evidenceRevisions?.find(
      (evidence) => evidence.id === item.currentEvidenceId,
    )?.createdByUserId;
    return CHECKLIST_STATUSES.filter(
      (status) =>
        status === item.status ||
        (canManage
          ? (status !== "NotApplicable" || !item.isRequired) &&
            (status !== "Submitted" ||
              (currentUserId !== uploadedBy && currentUserId !== item.completedByUserId))
          : status === "Preparing" || status === "Done"),
    );
  };
  const [sections, setSections] = useState<
    Awaited<ReturnType<typeof adminApi.listTenderPlanSections>>["data"]
  >([]);
  const [sectionsError, setSectionsError] = useState<string | null>(null);
  const [noteDrafts, setNoteDrafts] = useState<Record<number, string>>({});
  useEffect(() => {
    let ignore = false;
    void adminApi
      .listTenderPlanSections(lang)
      .then(({ data }) => {
        if (!ignore) {
          setSections(data);
          setSectionsError(null);
        }
      })
      .catch((error) => {
        if (!ignore) setSectionsError(uiError(error));
      });
    return () => {
      ignore = true;
    };
  }, [lang, uiError]);
  const activeSections = sections.filter((section) => section.isActive);
  const sectionName = (code: string) =>
    sections.find((section) => section.code === code)?.name ?? code;
  const submissionDay = toDateTimeLocalValue(tender.submissionDeadline).slice(0, 10);
  const [savingId, setSavingId] = useState<number | null>(null);
  const [fileInputTarget, setFileInputTarget] = useState<number | null>(null);
  const [createOpen, setCreateOpen] = useState(false);
  const [onlyOpen, setOnlyOpen] = useState(false);
  const [newSection, setNewSection] = useState("");
  const [newNote, setNewNote] = useState("");
  const [newTitle, setNewTitle] = useState("");
  const [newRequired, setNewRequired] = useState(false);
  const [newDocumentKind, setNewDocumentKind] = useState("Custom");
  const [newWorkTaskId, setNewWorkTaskId] = useState<string>("unlinked");
  const [notApplicableItem, setNotApplicableItem] = useState<TenderChecklistItemResponse | null>(
    null,
  );
  const [notApplicableReason, setNotApplicableReason] = useState("");
  const fileInputRef = useRef<HTMLInputElement>(null);

  const handleStatus = async (
    item: TenderChecklistItemResponse,
    next: TenderChecklistItemStatus,
  ) => {
    if (item.status === next) return;
    if (next === "NotApplicable") {
      setNotApplicableItem(item);
      setNotApplicableReason(item.notApplicableReason ?? "");
      return;
    }
    setSavingId(item.id);
    try {
      await onPatch(item.id, { status: next });
    } finally {
      setSavingId(null);
    }
  };

  const createItem = async () => {
    const title = newTitle.trim();
    if (!title || !newSection) return;
    try {
      const saved = await onCreate({
        title,
        sectionCode: newSection,
        note: newNote.trim() || null,
        isRequired: newRequired,
        documentKind: newDocumentKind,
        workTaskId: newWorkTaskId === "unlinked" ? null : Number(newWorkTaskId),
      });
      if (!saved) return;
      setNewNote("");
      setNewTitle("");
      setNewRequired(false);
      setNewDocumentKind("Custom");
      setNewWorkTaskId("unlinked");
      setCreateOpen(false);
    } catch {
      // Parent displays the API error; keep the dialog open for correction.
    }
  };

  const markNotApplicable = async () => {
    if (!notApplicableItem || !notApplicableReason.trim()) return;
    try {
      const saved = await onPatch(notApplicableItem.id, {
        status: "NotApplicable",
        isRequired: false,
        notApplicableReason: notApplicableReason.trim(),
      });
      if (!saved) return;
      setNotApplicableItem(null);
      setNotApplicableReason("");
    } catch {
      // Parent displays the API error; keep the dialog open for correction.
    }
  };

  const handleDeadline = async (item: TenderChecklistItemResponse, iso: string) => {
    const today = todayDateInputValue();
    if (iso && iso < today) {
      toast({
        title: t("common.error"),
        description: t("tenders.detail.checklist.deadlinePast"),
        variant: "destructive",
      });
      return;
    }
    if (iso && submissionDay && iso > submissionDay) {
      toast({
        title: t("common.error"),
        description: t("tenders.detail.checklist.deadlineAfterSubmission"),
        variant: "destructive",
      });
      return;
    }
    setSavingId(item.id);
    try {
      if (!iso) {
        await onPatch(item.id, { clearInternalDeadline: true });
      } else {
        // Parse the date-input value as UTC midnight so the value
        // round-trips through .slice(0, 10) without a timezone-driven
        // off-by-one on positive UTC offsets (e.g. Asia/Ho_Chi_Minh).
        await onPatch(item.id, { internalDeadline: `${iso}T00:00:00.000Z` });
      }
    } finally {
      setSavingId(null);
    }
  };

  const handleOwner = async (item: TenderChecklistItemResponse, value: string) => {
    const nextOwnerId = value === "unassigned" ? null : Number(value);
    if (item.ownerUserId === nextOwnerId) return;
    setSavingId(item.id);
    try {
      await onPatch(
        item.id,
        nextOwnerId == null ? { clearOwner: true } : { ownerUserId: nextOwnerId },
      );
    } finally {
      setSavingId(null);
    }
  };

  const planTasks = planPackages.flatMap((workPackage) =>
    workPackage.tasks.map((task) => ({
      ...task,
      packageName: workPackage.name,
    })),
  );

  const handleWorkTask = async (item: TenderChecklistItemResponse, value: string) => {
    setSavingId(item.id);
    try {
      await onPatch(
        item.id,
        value === "unlinked" ? { clearWorkTask: true } : { workTaskId: Number(value) },
      );
    } finally {
      setSavingId(null);
    }
  };

  const triggerUpload = (itemId: number) => {
    setFileInputTarget(itemId);
    setTimeout(() => fileInputRef.current?.click(), 0);
  };

  const onFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    const target = fileInputTarget;
    e.target.value = "";
    if (!file || target == null) return;
    setSavingId(target);
    try {
      await onUpload(target, file);
    } finally {
      setSavingId(null);
      setFileInputTarget(null);
    }
  };

  const openCount = countOpenChecklistItems(tender.checklistItems);
  // The order never changes, so a row does not jump away while its status is being edited.
  const visibleItems = onlyOpen
    ? tender.checklistItems.filter(isChecklistItemOpen)
    : tender.checklistItems;

  const sectionCodes = [
    ...new Set([
      ...sections.map((section) => section.code),
      ...visibleItems.map((item) => item.sectionCode),
    ]),
  ];
  const groups = sectionCodes
    .map((code) => ({
      code,
      items: visibleItems.filter((item) => item.sectionCode === code),
    }))
    .filter(({ items }) => items.length > 0);
  const rowNumbers = new Map(
    groups.flatMap(({ items }) => items).map((item, index) => [item.id, index + 1]),
  );
  const rowDetails = (item: TenderChecklistItemResponse) => (
    <div className="mt-1 space-y-1 text-xs text-muted-foreground">
      <div>{t(`tenders.detail.checklist.documentKind.${item.documentKind}`)}</div>
      {/* Side by side when the table has room, so a row stays short. */}
      <div className="grid gap-1 xl:min-w-[20rem] xl:grid-cols-2">
        {canEdit(item) && activeSections.length > 0 && (
          <Select
            value={item.sectionCode}
            disabled={savingId === item.id}
            onValueChange={(sectionCode) => void onPatch(item.id, { sectionCode })}
          >
            <SelectTrigger aria-label={t("tenders.plan.section")} className="h-8">
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {!activeSections.some((section) => section.code === item.sectionCode) &&
                item.sectionCode && (
                  <SelectItem value={item.sectionCode} disabled>
                    {sectionName(item.sectionCode)}
                  </SelectItem>
                )}
              {activeSections.map((section) => (
                <SelectItem key={section.code} value={section.code}>
                  {section.name}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        )}
        {canEdit(item) ? (
          <Input
            value={noteDrafts[item.id] ?? item.note ?? ""}
            onChange={(event) => {
              const value = event.currentTarget.value;
              setNoteDrafts((drafts) => ({ ...drafts, [item.id]: value }));
            }}
            maxLength={4000}
            aria-label={t("tenders.field.note")}
            placeholder={t("tenders.field.note")}
            onBlur={(event) => {
              const draft = event.currentTarget.value;
              const value = draft.trim();
              if (value !== (item.note ?? "")) {
                void onPatch(item.id, { note: value || null }).then((saved) => {
                  if (!saved) return;
                  setNoteDrafts((drafts) => {
                    if (drafts[item.id] !== draft) return drafts;
                    const remaining = { ...drafts };
                    delete remaining[item.id];
                    return remaining;
                  });
                });
              }
            }}
          />
        ) : (
          item.note && <div>{item.note}</div>
        )}
      </div>
    </div>
  );

  return (
    <div className="space-y-3">
      {sectionsError && (
        <p role="alert" className="text-sm text-destructive">
          {sectionsError}
        </p>
      )}
      {gateLocked && (
        <p className="text-sm text-muted-foreground">{t("tenders.plan.gateTwoLocked")}</p>
      )}
      {tender.status === "Preparing" &&
        tender.checklistItems.some(
          (item) => item.isRequired && (item.ownerUserId == null || item.internalDeadline == null),
        ) && <p className="text-sm text-muted-foreground">{t("tenders.plan.assignRequired")}</p>}
      {canManage && !isTerminal && (
        <p className="text-xs text-muted-foreground">{t("tenders.plan.assigneeHint")}</p>
      )}
      <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <h2 className="text-base font-semibold text-foreground">
            {t("tenders.detail.checklist.title")}
          </h2>
          <div className="mt-0.5 text-xs text-muted-foreground">
            {t("tenders.detail.checklist.percentDone").replace(
              "{percent}",
              String(tender.checklistCompletionPercent),
            )}
          </div>
          <p
            className="mt-1 text-sm font-medium text-foreground"
            data-testid="tender-checklist-summary"
          >
            {openCount > 0
              ? t("tenders.detail.checklist.summary.open", { count: openCount })
              : t("tenders.detail.checklist.summary.allDone")}
          </p>
        </div>
        {!disabled && (
          <Button
            size="sm"
            variant="outline"
            onClick={() => setCreateOpen(true)}
            data-testid="tender-checklist-add"
          >
            <Plus className="mr-1 h-4 w-4" />
            {t("tenders.detail.checklist.add")}
          </Button>
        )}
      </div>

      <input
        ref={fileInputRef}
        type="file"
        className="hidden"
        onChange={onFileChange}
        accept={BUSINESS_FILE_ACCEPT}
      />

      <div
        role="group"
        aria-label={t("tenders.detail.checklist.filter.label")}
        className="flex flex-wrap gap-2"
      >
        {(
          [
            { open: false, key: "all", count: tender.checklistItems.length },
            { open: true, key: "open", count: openCount },
          ] as const
        ).map((option) => (
          <Button
            key={option.key}
            type="button"
            size="sm"
            variant={onlyOpen === option.open ? "secondary" : "outline"}
            aria-pressed={onlyOpen === option.open}
            className={cn("min-h-11 sm:min-h-9", onlyOpen === option.open && "font-semibold")}
            data-testid={`tender-checklist-filter-${option.key}`}
            onClick={() => setOnlyOpen(option.open)}
          >
            {t(`tenders.detail.checklist.filter.${option.key}`, { count: option.count })}
          </Button>
        ))}
      </div>
      {onlyOpen && visibleItems.length === 0 ? (
        <p className="rounded-lg border border-border p-3 text-sm text-muted-foreground">
          {t("tenders.detail.checklist.filter.emptyOpen")}
        </p>
      ) : null}

      {/* Desktop table */}
      <div className="hidden max-w-full overflow-x-auto rounded-lg border border-border bg-card xl:block">
        <table className="min-w-full text-sm">
          <thead className="bg-muted/30 text-left text-xs text-muted-foreground">
            <tr>
              <th scope="col" className="px-2 py-2">
                {t("tenders.plan.rowNumber")}
              </th>
              <th className="px-2 py-2">{t("tenders.detail.checklist.header.title")}</th>
              <th className="px-2 py-2">{t("tenders.detail.checklist.header.status")}</th>
              <th className="px-2 py-2">{t("tenders.detail.checklist.header.owner")}</th>
              <th className="px-2 py-2">{t("tenders.detail.checklist.header.deadline")}</th>
              <th className="px-2 py-2">{t("tenders.detail.checklist.header.file")}</th>
              <th className="px-2 py-2 text-right">
                {t("tenders.detail.checklist.header.action")}
              </th>
            </tr>
          </thead>
          <tbody>
            {groups.map(({ code, items }) => (
              <Fragment key={code}>
                <tr className="border-t bg-muted/40">
                  <th scope="rowgroup" colSpan={7} className="px-2 py-2 text-left">
                    {sectionName(code)}
                  </th>
                </tr>
                {items.map((item) => (
                  <tr
                    key={item.id}
                    className="border-t align-top"
                    data-testid={`tender-checklist-row-${item.templateCode ?? item.id}-desktop`}
                  >
                    <td className="px-2 py-2 tabular-nums">
                      {groupNumber(rowNumbers.get(item.id))}
                    </td>
                    <td className="px-2 py-2 font-medium text-foreground">
                      <div>{item.title}</div>
                      {rowDetails(item)}
                      <label className="mt-1 flex items-center gap-1 text-xs font-normal text-muted-foreground">
                        <input
                          type="checkbox"
                          checked={item.isRequired}
                          disabled={!canEdit(item) || gateLocked || savingId === item.id}
                          onChange={(event) =>
                            void onPatch(item.id, { isRequired: event.target.checked })
                          }
                        />
                        {t("tenders.detail.checklist.required")}
                      </label>
                      <Badge variant="outline" className="mt-1 text-xs font-normal">
                        {t(
                          item.templateCode === "capability" && !item.capabilityDocumentId
                            ? "tenders.detail.checklist.sharedDocumentRequired"
                            : item.capabilityDocumentId
                              ? "tenders.detail.checklist.sharedDocument"
                              : "tenders.detail.checklist.packageDocument",
                        )}
                      </Badge>
                      <ArchivedBadge archived={item.capabilityDocumentArchived} />
                    </td>
                    <td className="px-2 py-2">
                      <Select
                        value={item.status}
                        disabled={!canProgress(item) || savingId === item.id}
                        onValueChange={(v) =>
                          void handleStatus(item, v as TenderChecklistItemStatus)
                        }
                      >
                        <SelectTrigger
                          aria-label={t("tenders.detail.checklist.header.status")}
                          className={cn(
                            "h-8 w-36 justify-start [&>svg]:ml-auto",
                            CHECKLIST_STATUS_STYLES[item.status],
                            // It is a field, so it keeps its box.
                            "border-input bg-card px-3 text-xs",
                          )}
                        >
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {statusChoices(item).map((s) => (
                            <SelectItem key={s} value={s}>
                              {t(`tenders.detail.checklist.itemStatus.${s}`)}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </td>
                    <td className="w-56 max-w-56 px-2 py-2 text-xs text-foreground">
                      {canEdit(item) && assignees ? (
                        <SearchableSelect
                          value={item.ownerUserId == null ? "unassigned" : String(item.ownerUserId)}
                          disabled={savingId === item.id}
                          onChange={(value) => void handleOwner(item, value)}
                          ariaLabel={t("tenders.detail.checklist.assign")}
                          data-testid={`tender-checklist-owner-${item.templateCode ?? item.id}-desktop`}
                          options={[
                            {
                              value: "unassigned",
                              label: t("tenders.detail.checklist.noOwner"),
                            },
                            ...assignees.map((person) => personOption(person, t)),
                          ]}
                        />
                      ) : (
                        (item.ownerName ?? <span className="text-muted-foreground">—</span>)
                      )}
                      <Select
                        value={item.workTaskId == null ? "unlinked" : String(item.workTaskId)}
                        disabled={!canEdit(item) || savingId === item.id}
                        onValueChange={(value) => void handleWorkTask(item, value)}
                      >
                        <SelectTrigger
                          className="mt-1 h-8 w-full text-xs"
                          aria-label={t("tenders.detail.checklist.workTask")}
                        >
                          <SelectValue placeholder={t("tenders.detail.checklist.workTask")} />
                        </SelectTrigger>
                        <SelectContent>
                          <SelectItem value="unlinked">
                            {t("tenders.detail.checklist.noWorkTask")}
                          </SelectItem>
                          {planTasks.map((task) => (
                            <SelectItem key={task.id} value={String(task.id)}>
                              {task.departmentCode} · {task.title}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </td>
                    <td className="px-2 py-2">
                      <Input
                        type="date"
                        value={toDateInputValue(item.internalDeadline)}
                        min={todayDateInputValue()}
                        max={submissionDay || undefined}
                        aria-label={t("tenders.detail.checklist.setDeadline")}
                        className="h-8 w-36 text-xs"
                        disabled={!canEdit(item) || savingId === item.id}
                        onChange={(e) => void handleDeadline(item, e.target.value)}
                      />
                    </td>
                    <td className="px-2 py-2">
                      {item.filePath ? (
                        <AdminFilePreview
                          url={item.filePath}
                          fileName={item.originalFileName}
                          showLabel
                          label={item.originalFileName ?? t("common.previewFile")}
                          variant="ghost"
                          testId={`tender-checklist-preview-${item.templateCode ?? item.id}-desktop`}
                          fetchFile={async () =>
                            (await adminApi.getTenderChecklistFileContent(tender.id, item.id)).data
                          }
                        />
                      ) : (
                        <span className="text-xs text-muted-foreground">
                          {t("tenders.detail.checklist.noFile")}
                        </span>
                      )}
                    </td>
                    <td className="px-2 py-2 text-right">
                      {canProgress(item) ? (
                        <div className="flex flex-col items-end gap-1">
                          {item.templateCode === "capability" && canReadLibrary ? (
                            <Button
                              variant="ghost"
                              size="sm"
                              disabled={savingId === item.id}
                              onClick={() => onOpenLibrary(item.id)}
                              data-testid={`tender-checklist-library-${item.templateCode ?? item.id}-desktop`}
                            >
                              <Library className="h-3.5 w-3.5" />
                              <span className="ml-1 text-xs">
                                {t("tenders.detail.checklist.pickFromLibrary")}
                              </span>
                            </Button>
                          ) : null}
                          {item.templateCode !== "capability" ? (
                            <Button
                              variant="ghost"
                              size="sm"
                              disabled={savingId === item.id}
                              onClick={() => triggerUpload(item.id)}
                              data-testid={`tender-checklist-upload-${item.templateCode ?? item.id}-desktop`}
                            >
                              {savingId === item.id ? (
                                <Loader2 className="h-3.5 w-3.5 animate-spin" />
                              ) : (
                                <Upload className="h-3.5 w-3.5" />
                              )}
                              <span className="ml-1 text-xs">
                                {item.filePath
                                  ? t("tenders.detail.checklist.replace")
                                  : t("tenders.detail.checklist.upload")}
                              </span>
                            </Button>
                          ) : null}
                          {canEdit(item) && !item.templateCode && !item.filePath ? (
                            <Button
                              variant="ghost"
                              size="icon"
                              disabled={savingId === item.id}
                              aria-label={t("tenders.detail.checklist.delete")}
                              onClick={() => void onDelete(item.id).catch(() => undefined)}
                            >
                              <Trash2 className="h-3.5 w-3.5 text-destructive" />
                            </Button>
                          ) : null}
                        </div>
                      ) : null}
                    </td>
                  </tr>
                ))}
              </Fragment>
            ))}
          </tbody>
        </table>
      </div>

      {/* Mobile cards */}
      <div className="grid min-w-0 grid-cols-1 gap-2 xl:hidden">
        {groups.map(({ code, items }) => (
          <Fragment key={code}>
            <h3 className="px-1 pt-2 text-sm font-semibold">{sectionName(code)}</h3>
            {items.map((item) => (
              <div
                key={item.id}
                className="rounded-lg border border-border bg-card p-3"
                data-testid={`tender-checklist-row-${item.templateCode ?? item.id}-mobile`}
              >
                <div className="flex items-start justify-between gap-2">
                  <div className="min-w-0">
                    <div className="break-words text-sm font-medium text-foreground">
                      {t("tenders.plan.rowNumber")} {groupNumber(rowNumbers.get(item.id))} ·{" "}
                      {item.title}
                    </div>
                    <label className="mt-1 flex items-center gap-1 text-xs text-muted-foreground">
                      <input
                        type="checkbox"
                        checked={item.isRequired}
                        disabled={!canEdit(item) || gateLocked || savingId === item.id}
                        onChange={(event) =>
                          void onPatch(item.id, { isRequired: event.target.checked })
                        }
                      />
                      {t("tenders.detail.checklist.required")}
                    </label>
                    <Badge variant="outline" className="mt-1 text-xs font-normal">
                      {t(
                        item.templateCode === "capability" && !item.capabilityDocumentId
                          ? "tenders.detail.checklist.sharedDocumentRequired"
                          : item.capabilityDocumentId
                            ? "tenders.detail.checklist.sharedDocument"
                            : "tenders.detail.checklist.packageDocument",
                      )}
                    </Badge>
                    <ArchivedBadge archived={item.capabilityDocumentArchived} />
                    <div className="mt-2 text-xs text-muted-foreground" aria-hidden="true">
                      {t("tenders.detail.checklist.header.owner")}
                    </div>
                    {canEdit(item) && assignees ? (
                      <SearchableSelect
                        value={item.ownerUserId == null ? "unassigned" : String(item.ownerUserId)}
                        disabled={savingId === item.id}
                        onChange={(value) => void handleOwner(item, value)}
                        ariaLabel={t("tenders.detail.checklist.assign")}
                        data-testid={`tender-checklist-owner-${item.templateCode ?? item.id}-mobile`}
                        options={[
                          { value: "unassigned", label: t("tenders.detail.checklist.noOwner") },
                          ...assignees.map((person) => personOption(person, t)),
                        ]}
                      />
                    ) : (
                      <div className="mt-0.5 text-xs text-muted-foreground">
                        {item.ownerName ?? "—"}
                      </div>
                    )}
                    <Select
                      value={item.workTaskId == null ? "unlinked" : String(item.workTaskId)}
                      disabled={!canEdit(item) || savingId === item.id}
                      onValueChange={(value) => void handleWorkTask(item, value)}
                    >
                      <SelectTrigger
                        className="mt-2 h-9 w-full text-xs"
                        aria-label={t("tenders.detail.checklist.workTask")}
                      >
                        <SelectValue placeholder={t("tenders.detail.checklist.workTask")} />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="unlinked">
                          {t("tenders.detail.checklist.noWorkTask")}
                        </SelectItem>
                        {planTasks.map((task) => (
                          <SelectItem key={task.id} value={String(task.id)}>
                            {task.departmentCode} · {task.title}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </div>
                  <Badge
                    variant="outline"
                    className={cn(
                      "max-w-[45%] shrink-0 whitespace-normal text-right text-xs leading-tight",
                      CHECKLIST_STATUS_STYLES[item.status],
                    )}
                  >
                    {t(`tenders.detail.checklist.itemStatus.${item.status}`)}
                  </Badge>
                </div>
                {rowDetails(item)}
                <div className="mt-2 grid min-w-0 grid-cols-2 gap-2 text-xs text-muted-foreground">
                  <span aria-hidden="true">{t("tenders.detail.checklist.header.status")}</span>
                  <span aria-hidden="true">{t("tenders.detail.checklist.header.deadline")}</span>
                </div>
                <div className="mt-1 grid min-w-0 grid-cols-2 gap-2">
                  <Select
                    value={item.status}
                    disabled={!canProgress(item) || savingId === item.id}
                    onValueChange={(v) => void handleStatus(item, v as TenderChecklistItemStatus)}
                  >
                    <SelectTrigger
                      aria-label={t("tenders.detail.checklist.header.status")}
                      className="h-8 text-xs"
                    >
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {statusChoices(item).map((s) => (
                        <SelectItem key={s} value={s}>
                          {t(`tenders.detail.checklist.itemStatus.${s}`)}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                  <Input
                    type="date"
                    value={toDateInputValue(item.internalDeadline)}
                    min={todayDateInputValue()}
                    max={submissionDay || undefined}
                    aria-label={t("tenders.detail.checklist.setDeadline")}
                    className="h-8 text-xs"
                    disabled={!canEdit(item) || savingId === item.id}
                    onChange={(e) => void handleDeadline(item, e.target.value)}
                  />
                </div>
                <div className="mt-2 text-xs">
                  {item.filePath ? (
                    <AdminFilePreview
                      url={item.filePath}
                      fileName={item.originalFileName}
                      showLabel
                      label={item.originalFileName ?? t("common.previewFile")}
                      variant="ghost"
                      testId={`tender-checklist-preview-${item.templateCode ?? item.id}-mobile`}
                      fetchFile={async () =>
                        (await adminApi.getTenderChecklistFileContent(tender.id, item.id)).data
                      }
                    />
                  ) : (
                    <span className="text-muted-foreground">
                      {t("tenders.detail.checklist.noFile")}
                    </span>
                  )}
                  {canProgress(item) ? (
                    <div className="mt-2 grid grid-cols-1 gap-2">
                      {item.templateCode === "capability" && canReadLibrary ? (
                        <Button
                          variant="outline"
                          size="sm"
                          disabled={savingId === item.id}
                          onClick={() => onOpenLibrary(item.id)}
                          data-testid={`tender-checklist-library-${item.templateCode ?? item.id}-mobile`}
                        >
                          <Library className="h-3.5 w-3.5" />
                          <span className="ml-1">
                            {t("tenders.detail.checklist.pickFromLibrary")}
                          </span>
                        </Button>
                      ) : null}
                      {item.templateCode !== "capability" ? (
                        <Button
                          variant="outline"
                          size="sm"
                          disabled={savingId === item.id}
                          onClick={() => triggerUpload(item.id)}
                          data-testid={`tender-checklist-upload-${item.templateCode ?? item.id}-mobile`}
                        >
                          {savingId === item.id ? (
                            <Loader2 className="h-3.5 w-3.5 animate-spin" />
                          ) : (
                            <Upload className="h-3.5 w-3.5" />
                          )}
                          <span className="ml-1">
                            {item.filePath
                              ? t("tenders.detail.checklist.replace")
                              : t("tenders.detail.checklist.upload")}
                          </span>
                        </Button>
                      ) : null}
                      {canEdit(item) && !item.templateCode && !item.filePath ? (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => void onDelete(item.id).catch(() => undefined)}
                        >
                          <Trash2 className="mr-1 h-3.5 w-3.5" />
                          {t("tenders.detail.checklist.delete")}
                        </Button>
                      ) : null}
                    </div>
                  ) : null}
                </div>
              </div>
            ))}
          </Fragment>
        ))}
      </div>

      {tender.submissions.length > 0 ? (
        <section
          className="space-y-2 rounded-lg border border-info/30 bg-info-soft/50 p-3 sm:p-4"
          data-testid="tender-submission-snapshots"
        >
          <div>
            <h3 className="text-sm font-semibold text-info-strong flex items-center gap-2">
              {t("tenders.detail.checklist.snapshotTitle")}
              <InfoTip>{t("tenders.detail.checklist.snapshotHint")}</InfoTip>
            </h3>
          </div>
          {tender.submissions.map((submission) => (
            <div key={submission.id} className="rounded-md border border-info/40 bg-card p-3">
              <div className="flex flex-col gap-1 text-xs text-muted-foreground sm:flex-row sm:flex-wrap sm:items-center sm:gap-x-3">
                <span className="font-semibold text-foreground">#{submission.sequence}</span>
                <span>{formatDateTime(submission.submittedAt, lang)}</span>
                <span className="break-words">{submission.submittedByName ?? "—"}</span>
                <span>
                  {groupNumber(submission.itemCount)} {t("tenders.detail.checklist.snapshotItems")}
                </span>
                <span>{submission.submissionChannel}</span>
                {submission.receiptReference ? <span>{submission.receiptReference}</span> : null}
              </div>
              <ul className="mt-2 grid gap-1 sm:grid-cols-2">
                {submission.items.map((item) => (
                  <li
                    key={item.checklistItemId}
                    className="min-w-0 rounded bg-muted/30 px-2 py-1.5 text-xs text-foreground"
                  >
                    <div className="break-words font-medium">{item.title}</div>
                    {item.sectionCode && <div>{sectionName(item.sectionCode)}</div>}
                    {item.ownerName && (
                      <div>
                        {t("tenders.detail.checklist.header.owner")} {item.ownerName}
                      </div>
                    )}
                    {item.internalDeadline && (
                      <div>{formatDateTime(item.internalDeadline, lang)}</div>
                    )}
                    {item.note && <div className="break-words">{item.note}</div>}
                    <div className="mt-0.5 flex flex-wrap gap-x-2 text-xs text-muted-foreground">
                      <span>{t(`tenders.detail.checklist.itemStatus.${item.status}`)}</span>
                      <span>
                        {item.isRequired
                          ? t("tenders.detail.checklist.required")
                          : t("tenders.detail.checklist.optional")}
                      </span>
                      {item.originalFileName ? (
                        <span className="break-all">{item.originalFileName}</span>
                      ) : null}
                    </div>
                  </li>
                ))}
              </ul>
            </div>
          ))}
        </section>
      ) : null}

      <Dialog
        open={createOpen}
        onOpenChange={(open) => {
          if (!open) setNewRequired(false);
          setCreateOpen(open);
        }}
      >
        <DialogContent className="w-[calc(100vw-2rem)] max-w-md">
          <DialogHeader>
            <DialogTitle>{t("tenders.detail.checklist.add")}</DialogTitle>
          </DialogHeader>
          <div className="space-y-3">
            <FieldScope className="space-y-1">
              <Label>{t("tenders.plan.section")}</Label>
              <Select value={newSection} onValueChange={setNewSection}>
                <SelectTrigger aria-label={t("tenders.plan.section")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {activeSections.map((section) => (
                    <SelectItem key={section.code} value={section.code}>
                      {section.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("tenders.field.note")}</Label>
              <Input
                value={newNote}
                maxLength={4000}
                onChange={(event) => setNewNote(event.target.value)}
              />
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("tenders.detail.checklist.customTitle")}</Label>
              <Input
                data-testid="tender-checklist-custom-title"
                value={newTitle}
                onChange={(event) => setNewTitle(event.target.value)}
                maxLength={300}
              />
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("tenders.detail.checklist.documentKind")}</Label>
              <Select value={newDocumentKind} onValueChange={setNewDocumentKind}>
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {[
                    "Legal",
                    "BidSecurity",
                    "Boq",
                    "MethodStatement",
                    "Drawings",
                    "Schedule",
                    "Custom",
                  ].map((kind) => (
                    <SelectItem key={kind} value={kind}>
                      {t(`tenders.detail.checklist.documentKind.${kind}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope className="space-y-1">
              <Label>{t("tenders.detail.checklist.workTask")}</Label>
              <Select value={newWorkTaskId} onValueChange={setNewWorkTaskId}>
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="unlinked">
                    {t("tenders.detail.checklist.noWorkTask")}
                  </SelectItem>
                  {planTasks.map((task) => (
                    <SelectItem key={task.id} value={String(task.id)}>
                      {task.departmentCode} · {task.packageName} · {task.title}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <label className="flex items-center gap-2 text-sm">
              <input
                data-testid="tender-checklist-custom-required"
                type="checkbox"
                checked={newRequired}
                onChange={(event) => setNewRequired(event.target.checked)}
              />
              {t("tenders.detail.checklist.required")}
            </label>
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCreateOpen(false)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="tender-checklist-custom-save"
              disabled={!newTitle.trim() || !newSection || (gateLocked && newRequired)}
              onClick={() => void createItem()}
            >
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={notApplicableItem != null}
        onOpenChange={(open) => !open && setNotApplicableItem(null)}
      >
        <DialogContent className="w-[calc(100vw-2rem)] max-w-md">
          <DialogHeader>
            <DialogTitle>{t("tenders.detail.checklist.notApplicableTitle")}</DialogTitle>
            <DialogDescription>{notApplicableItem?.title}</DialogDescription>
          </DialogHeader>
          <FieldScope className="space-y-1">
            <Label>{t("tenders.detail.checklist.notApplicableReason")}</Label>
            <Textarea
              data-testid="tender-checklist-na-reason"
              value={notApplicableReason}
              onChange={(event) => setNotApplicableReason(event.target.value)}
              maxLength={500}
            />
          </FieldScope>
          <DialogFooter>
            <Button variant="outline" onClick={() => setNotApplicableItem(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              data-testid="tender-checklist-na-save"
              disabled={!notApplicableReason.trim()}
              onClick={() => void markNotApplicable()}
            >
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
};

// ---------------------------- tender plan tab ----------------------------

const READINESS_ICON = { done: CheckCircle2, active: Clock, todo: Circle } as const;
const READINESS_TONE = {
  done: "text-success-strong",
  active: "text-warning-strong",
  todo: "text-muted-foreground",
} as const;

/** What must be true before the bid goes out, stated in words so colour is never the only signal. */
const TenderReadinessList = ({ steps }: { steps: TenderReadinessStep[] }) => {
  const { t } = useI18n();
  return (
    <section data-testid="tender-readiness" aria-labelledby="tender-readiness-title">
      <h3 id="tender-readiness-title" className="text-sm font-semibold text-foreground">
        {t("tenders.readiness.title")}
      </h3>
      <ul className="mt-2 divide-y divide-border rounded-lg border border-border bg-card text-sm">
        {steps.map((step) => {
          const state = step.done ? "done" : step.active ? "active" : "todo";
          const Icon = READINESS_ICON[state];
          return (
            <li key={step.key} className="flex items-start justify-between gap-3 px-3 py-2">
              <span className="flex min-w-0 items-start gap-2">
                <Icon
                  aria-hidden="true"
                  className={cn("mt-0.5 h-4 w-4 shrink-0", READINESS_TONE[state])}
                />
                <span className="min-w-0 break-words">{t(`tenders.readiness.${step.key}`)}</span>
              </span>
              <span className={cn("shrink-0 text-xs font-medium", READINESS_TONE[state])}>
                {t(`tenders.readiness.state.${state}`)}
              </span>
            </li>
          );
        })}
      </ul>
    </section>
  );
};

/** The one step the tender waits on, with the action that moves it when this person may take it. */
const TenderNextStep = ({
  tender,
  steps,
  openCount,
  canManage,
  onOpenTab,
}: {
  tender: TenderResponse;
  steps: TenderReadinessStep[];
  openCount: number;
  canManage: boolean;
  onOpenTab: (tab: "checklist" | "plan" | "estimate") => void;
}) => {
  const { t } = useI18n();
  const step = steps.find((item) => item.active);
  if (!step) return null;
  const actionVariant =
    needsTenderStageApproval(tender) && (canManage || tender.stageApproverUserId != null)
      ? "outline"
      : "default";
  let text: string;
  let action: ReactNode = null;
  if (step.key === "planning") {
    const canAssign = canManage && tender.status === "Preparing" && tender.operationalProjectId;
    text = t(canAssign ? "tenders.next.planning.manager" : "tenders.next.planning.waiting");
    if (canAssign)
      action = (
        <Button
          variant={actionVariant}
          size="sm"
          className="h-auto min-h-9 w-full whitespace-normal py-2 sm:w-auto pointer-coarse:min-h-11"
          onClick={() => onOpenTab("plan")}
        >
          <ClipboardList className="mr-2 h-4 w-4" />
          {t("tenders.next.planning.action")}
        </Button>
      );
  } else if (step.key === "dossier") {
    text =
      openCount > 0
        ? t("tenders.next.dossier.open", { count: openCount })
        : t("tenders.next.dossier.verify");
    action = (
      <Button
        variant={actionVariant}
        size="sm"
        className="h-auto min-h-9 w-full whitespace-normal py-2 sm:w-auto pointer-coarse:min-h-11"
        onClick={() => onOpenTab("checklist")}
      >
        {t("tenders.next.dossier.action")}
      </Button>
    );
  } else if (step.key === "finance") {
    text = t("tenders.next.finance");
  } else if (step.key === "estimate") {
    text = t("tenders.next.estimate");
    action = (
      <Button
        variant={actionVariant}
        size="sm"
        className="h-auto min-h-9 w-full whitespace-normal py-2 sm:w-auto pointer-coarse:min-h-11"
        onClick={() => onOpenTab("estimate")}
      >
        {t("tenders.next.submit.action")}
      </Button>
    );
  } else if (step.key === "gate") {
    text = t("tenders.next.gate");
  } else {
    text = t("tenders.next.submit");
    action = (
      <Button
        variant={actionVariant}
        size="sm"
        className="h-auto min-h-9 w-full whitespace-normal py-2 sm:w-auto pointer-coarse:min-h-11"
        onClick={() => onOpenTab("estimate")}
      >
        {t("tenders.next.submit.action")}
      </Button>
    );
  }
  return (
    <section
      data-testid="tender-next-step"
      aria-label={t("tenders.next.title")}
      className="flex flex-col gap-2 border-t border-border px-5 py-3 sm:flex-row sm:items-center sm:justify-between"
    >
      <p className="min-w-0 text-sm text-foreground">
        <span className="font-semibold">{t("tenders.next.title")}: </span>
        {text}
      </p>
      {action}
    </section>
  );
};

const TenderPlanTab = ({
  tender,
  packages,
  readiness,
  canManage,
  loadError,
  onRetry,
}: {
  tender: TenderResponse;
  packages: DepartmentWorkPackageResponse[];
  readiness: TenderReadinessStep[];
  canManage: boolean;
  loadError: string | null;
  onRetry: () => void;
}) => {
  const { t, lang } = useI18n();
  const active = packages.filter((item) => item.status !== "Cancelled");
  const complete = readiness.find((step) => step.key === "planning")?.done ?? false;
  return (
    <div className="space-y-3" data-testid="tender-plan-tab">
      <TenderReadinessList steps={readiness} />
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0">
          <h2 className="text-base font-semibold text-foreground flex items-center gap-2">
            {t("tenders.plan.title")}
            <InfoTip>{t("tenders.plan.help")}</InfoTip>
          </h2>
        </div>
        {canManage && tender.status === "Preparing" && tender.operationalProjectId ? (
          <Button asChild className="w-full shrink-0 sm:w-auto">
            <Link
              to={`/admin/work-packages?create=1&purpose=TenderPlanning&projectId=${tender.operationalProjectId}&tenderId=${tender.id}`}
            >
              <ClipboardList className="mr-2 h-4 w-4" />
              {t("tenders.plan.assignDepartment")}
            </Link>
          </Button>
        ) : null}
      </div>
      {loadError ? (
        <div
          className="flex flex-col gap-3 rounded-lg border border-destructive/20 bg-destructive/10 p-3 text-sm text-danger-strong sm:flex-row sm:items-center sm:justify-between"
          role="alert"
        >
          <span>{loadError}</span>
          <Button variant="outline" size="sm" className="shrink-0" onClick={onRetry}>
            {t("common.retry")}
          </Button>
        </div>
      ) : (
        <div
          className={cn(
            "rounded-lg border p-3 text-sm",
            complete
              ? "border-success/30 bg-success-soft text-success-strong"
              : "border-warning/40 bg-warning-soft text-warning-strong",
          )}
        >
          {active.length === 0
            ? t("tenders.plan.noDepartmentPackages")
            : complete
              ? t("tenders.plan.ready")
              : t("tenders.plan.inProgress")}
        </div>
      )}
      <div className="grid gap-3 lg:grid-cols-2">
        {packages.map((item) => (
          <Link
            key={item.id}
            to={`/admin/work-packages/${item.id}`}
            className="min-w-0 rounded-lg border bg-card p-4 transition hover:border-primary/40"
          >
            <div className="flex min-w-0 items-start justify-between gap-2">
              <div className="min-w-0">
                <div className="truncate font-medium">
                  {item.code} · {item.name}
                </div>
                <div className="text-sm text-muted-foreground">
                  {t(item.departmentLabelKey)} · {item.leadUserName}
                </div>
              </div>
              <Badge variant="outline" className="shrink-0">
                {t(`workPackages.status.${item.status}`)}
              </Badge>
            </div>
            <div className="mt-3 flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
              <span>
                {formatDate(item.plannedStart, lang, { timeZone: "UTC" })} →{" "}
                {formatDate(item.plannedEnd, lang, { timeZone: "UTC" })}
              </span>
              <span>{item.progressPercent}%</span>
              <span>
                {groupNumber(item.tasks.length)} {t("tenders.plan.tasks")}
              </span>
            </div>
            <Progress
              aria-label={`${item.code} · ${item.name}`}
              className="mt-2 h-2"
              value={item.progressPercent}
            />
          </Link>
        ))}
      </div>
      <TenderRfqSection tender={tender} />
    </div>
  );
};

// ---------------------------- supplier quotes (M-03) ----------------------------

/** QT-02 step 3: the RFQs Procurement sends to suppliers for this bid, and a shortcut to raise one. */
const TenderRfqSection = ({ tender }: { tender: TenderResponse }) => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const projectId = tender.operationalProjectId;
  const canView = has("proc.rfqs.view") && !!projectId;
  const [rows, setRows] = useState<RfqHeader[]>([]);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    if (!canView || !projectId) return;
    let cancelled = false;
    rfqApi
      .list(projectId, { sourceTenderId: tender.id, pageSize: 100 })
      .then((response) => {
        if (!cancelled) setRows(response.data.items);
      })
      .catch((e) => {
        if (!cancelled) setError(uiError(e));
      });
    return () => {
      cancelled = true;
    };
  }, [canView, projectId, tender.id, uiError]);
  if (!canView) return null;
  const scoped = `/admin/procurement-control/rfqs?projectId=${projectId}&sourceTenderId=${tender.id}`;
  return (
    <section className="space-y-2" data-testid="tender-rfqs">
      <div className="flex flex-col gap-2 sm:flex-row sm:items-start sm:justify-between">
        <div className="min-w-0">
          <h2 className="text-base font-semibold text-foreground flex items-center gap-2">
            {t("tenders.rfqs.title")}
            <InfoTip>{t("tenders.rfqs.help")}</InfoTip>
          </h2>
        </div>
        <Button asChild variant="outline" className="w-full shrink-0 sm:w-auto">
          <Link to={scoped}>
            {has("proc.rfqs.manage") && !tender.archivedAt && tender.status === "Preparing"
              ? t("tenders.rfqs.create")
              : t("tenders.rfqs.open")}
          </Link>
        </Button>
      </div>
      {error ? (
        <p role="alert" className="text-sm text-danger-strong">
          {error}
        </p>
      ) : rows.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("tenders.rfqs.empty")}</p>
      ) : (
        <ul className="divide-y rounded-lg border">
          {rows.map((row) => (
            <li
              key={row.id}
              className="flex flex-wrap items-center justify-between gap-2 p-3 text-sm"
            >
              <Link className="min-w-0 font-medium underline" to={`${scoped}&rfqId=${row.id}`}>
                {row.code} · {row.title}
              </Link>
              <span className="flex items-center gap-3 text-xs text-muted-foreground">
                <span>
                  {groupNumber(row.receivedCount)}/{groupNumber(row.invitedCount)}{" "}
                  {t("tenders.rfqs.quotes")}
                </span>
                <span>{formatDate(row.dueAt, lang)}</span>
                <Badge variant="outline">{t(`rfq.status.${row.status}`)}</Badge>
              </span>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
};

// ---------------------------- library picker ----------------------------

interface LibraryPickerProps {
  open: boolean;
  onClose: () => void;
  tender: TenderResponse;
  targetItemId: number | null;
  onSubmit: (
    assignments: { checklistItemId: number; capabilityDocumentId: number }[],
  ) => Promise<boolean>;
}

const LibraryPicker = ({ open, onClose, tender, targetItemId, onSubmit }: LibraryPickerProps) => {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const [docs, setDocs] = useState<CapabilityDocumentResponse[]>([]);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [selectedDocId, setSelectedDocId] = useState<number | null>(null);
  const [submitting, setSubmitting] = useState(false);
  const targetItem = tender.checklistItems.find((item) => item.id === targetItemId);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    (async () => {
      try {
        const { data } = await collectLookupPages((page) =>
          adminApi.listCapabilityDocuments({ pageSize: 100, page }),
        );
        if (!cancelled) setDocs(data.items ?? []);
      } catch (err) {
        if (!cancelled) setError(uiError(err));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, uiError]);

  useEffect(() => {
    if (open) {
      setSelectedDocId(null);
    }
  }, [open, targetItemId]);

  const confirm = async () => {
    if (targetItemId == null) return;
    if (selectedDocId == null) return;
    setSubmitting(true);
    try {
      if (await onSubmit([{ checklistItemId: targetItemId, capabilityDocumentId: selectedDocId }]))
        onClose();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-h-[85vh] w-[95vw] max-w-3xl overflow-y-auto sm:w-full">
        <DialogHeader>
          <DialogTitle>{t("tenders.detail.library.title")}</DialogTitle>
          <DialogDescription>{t("tenders.detail.library.subtitle")}</DialogDescription>
        </DialogHeader>

        <div className="mt-2 space-y-3">
          <div>
            <span className="text-xs">{t("tenders.detail.library.pickTarget")}</span>
            <div
              className="mt-1 rounded-md border bg-muted/30 px-3 py-2 text-sm font-medium"
              data-testid="tender-library-target"
            >
              {targetItem?.title ?? "—"}
            </div>
          </div>

          {loading ? (
            <div className="flex items-center justify-center py-8 text-muted-foreground">
              <Loader2 className="mr-2 h-4 w-4 animate-spin" />
              {t("common.loading")}
            </div>
          ) : error ? (
            <p className="text-sm text-destructive">{error}</p>
          ) : docs.length === 0 ? (
            <p className="text-sm text-muted-foreground">{t("tenders.detail.library.empty")}</p>
          ) : (
            <RadioGroup
              className="grid max-h-80 gap-2 overflow-y-auto"
              value={selectedDocId != null ? String(selectedDocId) : ""}
              onValueChange={(value) => setSelectedDocId(Number(value))}
            >
              {docs.map((d) => (
                <label
                  key={d.id}
                  className={cn(
                    "flex cursor-pointer items-start gap-3 rounded-md border p-2.5 text-sm hover:bg-muted/30",
                    selectedDocId === d.id && "border-info/30 bg-info-soft",
                  )}
                >
                  <RadioGroupItem value={String(d.id)} className="mt-0.5" />
                  <div className="min-w-0 flex-1">
                    <div className="break-words font-medium text-foreground">{d.name}</div>
                    <div className="mt-0.5 flex flex-wrap gap-2 text-xs text-muted-foreground">
                      <span>{d.tagLabel ?? d.tagCode}</span>
                      {d.originalFileName ? <span>· {d.originalFileName}</span> : null}
                    </div>
                  </div>
                </label>
              ))}
            </RadioGroup>
          )}
        </div>

        <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
          <Button variant="outline" onClick={onClose} disabled={submitting}>
            {t("common.cancel")}
          </Button>
          <Button
            onClick={() => void confirm()}
            disabled={submitting || targetItemId == null || selectedDocId == null}
          >
            {submitting ? (
              <Loader2 className="mr-1 h-4 w-4 animate-spin" />
            ) : (
              <Library className="mr-1 h-4 w-4" />
            )}
            {t("tenders.detail.library.confirm")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};

// ---------------------------- mark won / lost dialogs ----------------------------

type WonContinuation = { opportunityId: number } | { createOpportunity: true };

interface MarkWonDialogProps {
  open: boolean;
  onClose: () => void;
  tender: TenderResponse;
  onSubmit: (continuation: WonContinuation, note: string | null) => Promise<void>;
}

const MarkWonDialog = ({ open, onClose, tender, onSubmit }: MarkWonDialogProps) => {
  const uiError = useUiError();
  const { t } = useI18n();
  const [opps, setOpps] = useState<OpportunityResponse[]>([]);
  const [loading, setLoading] = useState(false);
  const [oppId, setOppId] = useState<number | null>(null);
  // The won bid usually is the deal itself, so opening a new opportunity (with
  // its project) is the default; linking an existing one stays available.
  const [mode, setMode] = useState<"new" | "existing">("new");
  const [note, setNote] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    setOppId(null);
    setMode("new");
    setNote("");
    (async () => {
      try {
        const { data } = await collectLookupPages((page) =>
          adminApi.listOpportunities({
            customerId: tender.customerId,
            pageSize: 100,
            page,
          }),
        );
        if (!cancelled)
          setOpps(
            (data.items ?? []).filter(
              (item) =>
                item.operationalProjectId === tender.operationalProjectId &&
                item.stage !== "Won" &&
                item.stage !== "Lost",
            ),
          );
      } catch (err) {
        if (!cancelled) setError(uiError(err));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, tender.customerId, tender.operationalProjectId, uiError]);

  const confirm = async () => {
    if (mode === "existing" && oppId == null) {
      setError(t("tenders.detail.result.opportunityRequired"));
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      await onSubmit(
        mode === "new" ? { createOpportunity: true } : { opportunityId: oppId! },
        note.trim() || null,
      );
      onClose();
    } catch (err) {
      setError(uiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle>{t("tenders.detail.result.markWonTitle")}</DialogTitle>
          <DialogDescription>{t("tenders.detail.result.continueHint")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <div
            className="grid gap-2"
            role="radiogroup"
            aria-label={t("tenders.detail.result.continueHint")}
          >
            {(["new", "existing"] as const).map((option) => (
              <button
                key={option}
                type="button"
                role="radio"
                aria-checked={mode === option}
                data-testid={`tender-won-mode-${option}`}
                disabled={submitting || (option === "existing" && !loading && opps.length === 0)}
                onClick={() => {
                  setMode(option);
                  setError(null);
                }}
                className={cn(
                  "rounded-md border p-3 text-left text-sm transition-colors disabled:cursor-not-allowed disabled:opacity-50",
                  mode === option ? "border-primary bg-primary/5" : "hover:bg-muted/50",
                )}
              >
                <span className="font-medium">{t(`tenders.detail.result.mode.${option}`)}</span>
                <span className="mt-0.5 block text-xs text-muted-foreground">
                  {t(`tenders.detail.result.mode.${option}Hint`)}
                </span>
              </button>
            ))}
          </div>
          {mode === "existing" && (
            <FieldScope>
              <Label className="text-xs">{t("tenders.detail.result.pickOpportunity")}</Label>
              {loading ? (
                <div className="mt-1 flex items-center gap-2 text-sm text-muted-foreground">
                  <Loader2 className="h-4 w-4 animate-spin" />
                  {t("common.loading")}
                </div>
              ) : opps.length === 0 ? (
                <p className="mt-1 text-xs text-destructive">
                  {t("tenders.detail.result.noOpportunity")}
                </p>
              ) : (
                <Select
                  value={oppId != null ? String(oppId) : ""}
                  onValueChange={(v) => setOppId(Number(v))}
                >
                  <SelectTrigger className="mt-1 h-9">
                    <SelectValue placeholder={t("tenders.detail.result.opportunityPlaceholder")} />
                  </SelectTrigger>
                  <SelectContent>
                    {opps.map((o) => (
                      <SelectItem key={o.id} value={String(o.id)}>
                        {o.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              )}
            </FieldScope>
          )}
          <FieldScope>
            <Label className="text-xs">{t("tenders.detail.result.note")}</Label>
            <Textarea
              className="mt-1"
              rows={3}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              placeholder={t("tenders.detail.result.notePlaceholder")}
              disabled={submitting}
            />
          </FieldScope>
          {error ? <p className="text-sm text-destructive">{error}</p> : null}
        </div>
        <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
          <Button variant="outline" onClick={onClose} disabled={submitting}>
            {t("common.cancel")}
          </Button>
          <Button
            data-testid="tender-won-confirm"
            onClick={() => void confirm()}
            disabled={submitting || (mode === "existing" && opps.length === 0)}
          >
            {submitting ? (
              <Loader2 className="mr-1 h-4 w-4 animate-spin" />
            ) : (
              <Trophy className="mr-1 h-4 w-4" />
            )}
            {t("tenders.detail.result.markWon")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};

interface MarkLostDialogProps {
  open: boolean;
  onClose: () => void;
  onSubmit: (reasonCode: string, note: string | null) => Promise<void>;
}

const MarkLostDialog = ({ open, onClose, onSubmit }: MarkLostDialogProps) => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const [reasons, setReasons] = useState<MasterDataOption[]>([]);
  const [loading, setLoading] = useState(false);
  const [reasonCode, setReasonCode] = useState<string>("");
  const [note, setNote] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    let cancelled = false;
    setLoading(true);
    setError(null);
    setReasonCode("");
    setNote("");
    (async () => {
      try {
        const { data } = await adminApi.getMasterDataOptions("opportunity_lost_reason", lang);
        if (!cancelled) setReasons((data ?? []).filter((r) => r.isActive));
      } catch (err) {
        if (!cancelled) setError(uiError(err));
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [open, lang, uiError]);

  const confirm = async () => {
    if (!reasonCode) {
      setError(t("tenders.detail.result.reasonRequired"));
      return;
    }
    setSubmitting(true);
    setError(null);
    try {
      await onSubmit(reasonCode, note.trim() || null);
      onClose();
    } catch (err) {
      setError(uiError(err));
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Dialog open={open} onOpenChange={(o) => !o && onClose()}>
      <DialogContent className="max-w-md">
        <DialogHeader>
          <DialogTitle>{t("tenders.detail.result.markLostTitle")}</DialogTitle>
          <DialogDescription>{t("tenders.detail.result.reason")}</DialogDescription>
        </DialogHeader>
        <div className="space-y-3">
          <FieldScope>
            <Label className="text-xs">{t("tenders.detail.result.reason")}</Label>
            {loading ? (
              <div className="mt-1 flex items-center gap-2 text-sm text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" />
                {t("common.loading")}
              </div>
            ) : (
              <Select value={reasonCode} onValueChange={setReasonCode}>
                <SelectTrigger className="mt-1 h-9">
                  <SelectValue placeholder={t("tenders.detail.result.reasonPlaceholder")} />
                </SelectTrigger>
                <SelectContent>
                  {reasons.map((r) => (
                    <SelectItem key={r.code} value={r.code}>
                      {r.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )}
          </FieldScope>
          <FieldScope>
            <Label className="text-xs">{t("tenders.detail.result.note")}</Label>
            <Textarea
              className="mt-1"
              rows={3}
              value={note}
              onChange={(e) => setNote(e.target.value)}
              placeholder={t("tenders.detail.result.notePlaceholder")}
              disabled={submitting}
            />
          </FieldScope>
          {error ? <p className="text-sm text-destructive">{error}</p> : null}
        </div>
        <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
          <Button variant="outline" onClick={onClose} disabled={submitting}>
            {t("common.cancel")}
          </Button>
          <Button variant="destructive" onClick={() => void confirm()} disabled={submitting}>
            {submitting ? (
              <Loader2 className="mr-1 h-4 w-4 animate-spin" />
            ) : (
              <XCircle className="mr-1 h-4 w-4" />
            )}
            {t("tenders.detail.result.markLost")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};

// ---------------------------- result & history tab ----------------------------

interface ResultTabProps {
  tender: TenderResponse;
  timeline: TenderTimelineEvent[] | null;
  timelineLoading: boolean;
  canMarkResult: boolean;
  isTerminal: boolean;
  onMarkWonClick: () => void;
  onMarkLostClick: () => void;
}

const ResultTab = ({
  tender,
  timeline,
  timelineLoading,
  canMarkResult,
  isTerminal,
  onMarkWonClick,
  onMarkLostClick,
}: ResultTabProps) => {
  const { t, lang } = useI18n();
  const [historyOpen, setHistoryOpen] = useState(false);

  return (
    <div className="erp-surface divide-y divide-border/80 rounded-xl border border-border bg-card">
      <div className="p-5">
        <h2 className="text-base font-semibold text-foreground">
          {t("tenders.detail.tab.result")}
        </h2>

        {tender.status === "Won" ? (
          <div className="mt-3">
            <div className="inline-flex items-center gap-2 text-sm font-semibold text-success-strong">
              <Trophy className="h-4 w-4" />
              {t("tenders.detail.result.wonBadge")}
            </div>
            <dl className="mt-3 grid gap-x-6 gap-y-4 text-sm sm:grid-cols-2">
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.opportunity")}
                </dt>
                <dd className="break-words font-medium text-foreground">
                  {tender.wonOpportunityId != null ? (
                    <Link
                      to={`/admin/opportunities/${tender.wonOpportunityId}`}
                      className="underline underline-offset-2"
                    >
                      {tender.wonOpportunityName ?? t("common.view")}
                    </Link>
                  ) : (
                    "—"
                  )}
                  <ArchivedBadge archived={tender.wonOpportunityArchived} />
                </dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.closedAt")}
                </dt>
                <dd className="font-medium text-foreground">
                  {formatDateTime(tender.closedAt, lang)}
                </dd>
              </div>
            </dl>
            {tender.note ? (
              <div className="mt-2">
                <div className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.note")}
                </div>
                <p className="text-sm text-foreground">{tender.note}</p>
              </div>
            ) : null}
            {tender.wonOpportunityId && tender.operationalProjectId ? (
              <Button asChild className="mt-3 w-full sm:w-auto">
                <Link
                  to={`/admin/contracts?opportunityId=${tender.wonOpportunityId}&operationalProjectId=${tender.operationalProjectId}&customerId=${tender.customerId}`}
                >
                  {t("tenders.detail.result.createContract")}
                </Link>
              </Button>
            ) : null}
          </div>
        ) : tender.status === "Lost" ? (
          <div className="mt-3">
            <div className="inline-flex items-center gap-2 text-sm font-semibold text-danger-strong">
              <XCircle className="h-4 w-4" />
              {t("tenders.detail.result.lostBadge")}
            </div>
            <dl className="mt-3 grid gap-x-6 gap-y-4 text-sm sm:grid-cols-2">
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.reason")}
                </dt>
                <dd className="font-medium text-foreground">
                  {tender.lostReasonLabel ?? tender.lostReasonCode ?? "—"}
                </dd>
              </div>
              <div>
                <dt className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.closedAt")}
                </dt>
                <dd className="font-medium text-foreground">
                  {formatDateTime(tender.closedAt, lang)}
                </dd>
              </div>
            </dl>
            {tender.lostNote ? (
              <div className="mt-2">
                <div className="text-xs text-muted-foreground">
                  {t("tenders.detail.result.note")}
                </div>
                <p className="text-sm text-foreground">{tender.lostNote}</p>
              </div>
            ) : null}
          </div>
        ) : tender.status === "Cancelled" ? (
          <div className="mt-3">
            <div className="inline-flex items-center gap-2 text-sm font-semibold text-foreground">
              <X className="h-4 w-4" />
              {t("tenders.detail.result.cancelledBadge")}
            </div>
          </div>
        ) : (
          <p className="mt-2 text-sm text-muted-foreground">
            {t("tenders.detail.result.summaryOpen")}
          </p>
        )}

        {!isTerminal && tender.status === "Submitted" && canMarkResult ? (
          <div className="mt-4 flex flex-wrap gap-2">
            <Button onClick={onMarkWonClick} size="sm">
              <Trophy className="mr-1 h-4 w-4" />
              {t("tenders.detail.result.markWon")}
            </Button>
            <Button
              variant="outline"
              className="border-destructive/20 text-destructive hover:bg-destructive/10"
              size="sm"
              onClick={onMarkLostClick}
            >
              <XCircle className="mr-1 h-4 w-4" />
              {t("tenders.detail.result.markLost")}
            </Button>
          </div>
        ) : !isTerminal ? (
          <p className="mt-3 text-xs text-muted-foreground">
            {tender.status === "Preparing"
              ? t("tenders.lifecycle.resultRequiresSubmitted")
              : t("tenders.detail.markResultForbidden")}
          </p>
        ) : null}
      </div>

      {/* History (collapsed) */}
      <div>
        <button
          type="button"
          className="flex w-full items-center justify-between px-5 py-3 text-left"
          onClick={() => setHistoryOpen((v) => !v)}
        >
          <span className="inline-flex items-center gap-2 text-sm font-semibold text-foreground">
            <History className="h-4 w-4" />
            {t("tenders.detail.history.title")}
          </span>
          <ChevronDown
            className={cn("h-4 w-4 transition-transform", historyOpen && "rotate-180")}
          />
        </button>
        {historyOpen ? (
          <div className="border-t border-border/80 p-5">
            {timelineLoading ? (
              <div className="flex items-center gap-2 text-sm text-muted-foreground">
                <Loader2 className="h-4 w-4 animate-spin" />
                {t("common.loading")}
              </div>
            ) : !timeline || timeline.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t("tenders.detail.history.empty")}</p>
            ) : (
              <ol className="space-y-2">
                {timeline.map((ev) => (
                  <li key={ev.id} className="flex items-start gap-2 text-sm">
                    <div className="mt-1 h-2 w-2 rounded-full bg-border" />
                    <div className="min-w-0 flex-1">
                      <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                        <Calendar className="h-3 w-3" />
                        <span>{formatDateTime(ev.occurredAt, lang)}</span>
                        {ev.userName ? (
                          <span className="inline-flex items-center gap-1">
                            <UserRound className="h-3 w-3" />
                            {ev.userName}
                          </span>
                        ) : null}
                        <span className="rounded bg-muted px-1.5 py-0.5 font-mono">
                          {ev.action}
                        </span>
                      </div>
                      {ev.message ? (
                        <div className="mt-0.5 break-words text-sm text-foreground">
                          {ev.message}
                        </div>
                      ) : null}
                    </div>
                  </li>
                ))}
              </ol>
            )}
          </div>
        ) : null}
      </div>
    </div>
  );
};

// ---------------------------- page shell ----------------------------

const AdminTenderDetail = () => {
  const uiError = useUiError();
  const { id } = useParams<{ id: string }>();
  const tenderId = Number(id);
  const confirmAction = useConfirm();
  const checklistWriteQueue = useRef(Promise.resolve(false));
  const { t } = useI18n();
  const { toast } = useToast();
  const fileCheck = useBusinessFileCheck("tenders");
  const { has } = usePermissions();
  const canMarkResult = has(ADMIN_PERMS.tendersMarkResult);
  const canSubmit = has(ADMIN_PERMS.tendersSubmit);
  const canApproveEstimate = has(ADMIN_PERMS.tendersApproveEstimate);
  const navigate = useNavigate();

  const [tender, setTenderState] = useState<TenderResponse | null>(null);
  const latestTender = useRef<TenderResponse | null>(null);
  const setTender = useCallback((value: TenderResponse) => {
    latestTender.current = value;
    setTenderState(value);
  }, []);
  const readOnly = Boolean(tender?.archivedAt);
  const canManage = !readOnly && has(ADMIN_PERMS.tendersManage);
  const canAssignDepartment = canManage && has(ADMIN_PERMS.workPackagesManage);
  const [activeTab, setActiveTab] = useState("checklist");
  const [estimateApproved, setEstimateApproved] = useState<boolean | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [timeline, setTimeline] = useState<TenderTimelineEvent[] | null>(null);
  const [timelineLoading, setTimelineLoading] = useState(false);
  const [assignees, setAssignees] = useState<TenderAssigneeOptionResponse[] | null>(null);
  const [planPackages, setPlanPackages] = useState<DepartmentWorkPackageResponse[]>([]);
  const [financePackages, setFinancePackages] = useState<DepartmentWorkPackageResponse[]>([]);
  const [planError, setPlanError] = useState<string | null>(null);

  const [libraryTargetItemId, setLibraryTargetItemId] = useState<number | null>(null);
  const [markWonOpen, setMarkWonOpen] = useState(false);
  const [markLostOpen, setMarkLostOpen] = useState(false);

  // silent keeps the page mounted, so typed notes and open forms survive a reload.
  const fetchTender = useCallback(
    async (silent = false) => {
      if (!Number.isFinite(tenderId)) return;
      if (!silent) setLoading(true);
      setError(null);
      try {
        const { data } = await adminApi.getTender(tenderId);
        setTender(data);
      } catch (err) {
        if (!silent) setError(uiError(err));
      } finally {
        setLoading(false);
      }
    },
    [tenderId, uiError, setTender],
  );

  const fetchTimeline = useCallback(async () => {
    if (!Number.isFinite(tenderId)) return;
    setTimelineLoading(true);
    try {
      const { data } = await adminApi.getTenderTimeline(tenderId, 100);
      setTimeline(data);
    } catch {
      setTimeline([]);
    } finally {
      setTimelineLoading(false);
    }
  }, [tenderId]);

  const fetchPlan = useCallback(async () => {
    if (!Number.isFinite(tenderId)) return;
    setPlanError(null);
    try {
      const { data } = await collectLookupPages((page) =>
        adminApi.listWorkPackages({ sourceTenderId: tenderId, pageSize: 100, page }),
      );
      setPlanPackages(
        data.items.filter(
          (item) => item.purpose === "TenderPlanning" || item.purpose === "General",
        ),
      );
      setFinancePackages(data.items.filter((item) => item.purpose === "FinanceTenderReview"));
      // The estimate tab keeps this current once it is opened; a failed load leaves it unknown.
      const estimates = await adminApi.listTenderEstimates(tenderId).catch(() => null);
      setEstimateApproved(
        estimates ? estimates.data.some((item) => item.status === "Approved") : null,
      );
    } catch (cause) {
      setPlanPackages([]);
      setFinancePackages([]);
      setPlanError(uiError(cause, t("tenders.plan.loadError")));
    }
  }, [t, tenderId, uiError]);

  useEffect(() => {
    void fetchTender();
    void fetchTimeline();
    void fetchPlan();
  }, [fetchPlan, fetchTender, fetchTimeline]);

  useEffect(() => {
    if (!canManage) return;
    let cancelled = false;
    adminApi
      .listTenderAssigneeOptions()
      .then(({ data }) => {
        if (!cancelled) setAssignees(data);
      })
      .catch(() => {
        if (!cancelled) {
          setAssignees(null);
          toast({
            title: t("common.error"),
            description: t("tenders.detail.checklist.assigneeLoadFailed"),
            variant: "destructive",
          });
        }
      });
    return () => {
      cancelled = true;
    };
  }, [canManage, t, toast]);

  const isTerminal = useMemo(
    () => tender?.status === "Won" || tender?.status === "Lost" || tender?.status === "Cancelled",
    [tender?.status],
  );
  const readinessSteps = useMemo(
    () =>
      tender ? getTenderReadiness(tender, planPackages, financePackages, estimateApproved) : [],
    [tender, planPackages, financePackages, estimateApproved],
  );
  const stepDone = (key: string) => readinessSteps.find((step) => step.key === key)?.done ?? false;

  // Not memoised: the deadline can pass while the page stays open.
  const deadlineDays =
    tender?.status === "Preparing" ? daysUntil(tender.submissionDeadline ?? "") : -1;
  // A passed deadline is shown as overdue in the header, not as "near".
  const showDeadlineAlert =
    deadlineDays >= 0 &&
    deadlineDays <= DEADLINE_ALERT_DAYS &&
    (tender?.checklistCompletionPercent ?? 100) < 100;

  // ----- action handlers -----

  const runChecklistWrite = async (
    required: boolean | ((tender: TenderResponse) => boolean),
    send: (version: string) => ReturnType<typeof adminApi.updateTenderChecklistItem>,
  ) => {
    const write = checklistWriteQueue.current.then(async () => {
      const tender = latestTender.current;
      if (!tender || tender.id !== tenderId) return false;
      try {
        if (
          (typeof required === "function" ? required(tender) : required) &&
          tender.status === "Preparing" &&
          tender.gateTwoApprovedAt &&
          !(await confirmAction(t("tenders.plan.confirmGateTwoReset"), {
            confirmLabel: t("common.save"),
          }))
        )
          return false;
        const { data, headers } = await send(tender.rowVersion);
        const rowVersion =
          typeof headers.etag === "string" ? headers.etag.replace(/^"|"$/g, "") : data.rowVersion;
        setTender({ ...data, rowVersion });
        toast({ title: t("tenders.detail.saved") });
        void fetchTimeline();
        return true;
      } catch (err) {
        toast({ title: t("common.error"), description: uiError(err), variant: "destructive" });
        if (isAxiosError(err) && err.response?.status === 409) await fetchTender(true);
        return false;
      }
    });
    checklistWriteQueue.current = write.catch(() => false);
    return write;
  };

  const handleChecklistPatch = (
    itemId: number,
    body: Parameters<typeof adminApi.updateTenderChecklistItem>[2],
  ) =>
    runChecklistWrite(
      (current) =>
        Boolean(
          body.isRequired || current.checklistItems.find((item) => item.id === itemId)?.isRequired,
        ),
      (version) => adminApi.updateTenderChecklistItem(tenderId, itemId, body, version),
    );

  const handleUpload = async (itemId: number, file: File) => {
    const problem = fileCheck.problemFor(file);
    if (problem) {
      toast({ title: t("designFiles.refusedTitle"), description: problem, variant: "destructive" });
      return;
    }
    await runChecklistWrite(
      (current) => Boolean(current.checklistItems.find((item) => item.id === itemId)?.isRequired),
      (version) => adminApi.uploadTenderChecklistFile(tenderId, itemId, file, version),
    );
  };

  const handleInvitationUpload = async (files: File[]) => {
    const failed: string[] = [];
    let uploaded = 0;
    for (const file of files) {
      const problem = fileCheck.problemFor(file);
      if (problem) {
        failed.push(problem);
        continue;
      }
      try {
        const { data } = await adminApi.uploadTenderInvitationDocument(tenderId, file);
        setTender(data);
        uploaded += 1;
      } catch (err) {
        failed.push(`${file.name}: ${uiError(err)}`);
      }
    }
    if (uploaded > 0) toast({ title: t("tenders.detail.saved") });
    if (failed.length > 0) {
      toast({
        title: t("common.error"),
        description: failed.join(" · "),
        variant: "destructive",
      });
    }
  };

  const handleChecklistCreate = (body: Parameters<typeof adminApi.createTenderChecklistItem>[1]) =>
    runChecklistWrite(body.isRequired, (version) =>
      adminApi.createTenderChecklistItem(tenderId, body, version),
    );

  const handleChecklistDelete = async (itemId: number) => {
    await runChecklistWrite(
      (current) => Boolean(current.checklistItems.find((item) => item.id === itemId)?.isRequired),
      (version) => adminApi.deleteTenderChecklistItem(tenderId, itemId, version),
    );
  };

  const handleAttachFromLibrary = (
    assignments: { checklistItemId: number; capabilityDocumentId: number }[],
  ) =>
    runChecklistWrite(
      (current) =>
        current.checklistItems.some(
          (item) =>
            item.isRequired &&
            assignments.some((assignment) => assignment.checklistItemId === item.id),
        ),
      (version) =>
        adminApi.attachTenderChecklistFromLibrary(tenderId, { items: assignments }, version),
    );

  const handleMarkWon = async (continuation: WonContinuation, note: string | null) => {
    const { data } = await adminApi.markTenderWon(tenderId, { ...continuation, note });
    setTender(data);
    toast({ title: t("tenders.detail.result.wonBadge") });
    void fetchTimeline();
  };

  const handleMarkLost = async (reasonCode: string, note: string | null) => {
    const { data } = await adminApi.markTenderLost(tenderId, { reasonCode, note });
    setTender(data);
    toast({ title: t("tenders.detail.result.lostBadge") });
    void fetchTimeline();
  };

  // ----- render -----

  if (!Number.isFinite(tenderId)) {
    return (
      <AdminLayout>
        <div className="p-4">
          <PageError
            message={t("tenders.detail.notFound")}
            onRetry={() => navigate("/admin/tenders")}
          />
        </div>
      </AdminLayout>
    );
  }

  return (
    <AdminLayout>
      <div className="min-w-0 space-y-4">
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => void fetchTender()} />
        ) : !tender ? (
          <PageError message={t("tenders.detail.notFound")} onRetry={() => void fetchTender()} />
        ) : (
          <>
            <HeaderCard
              tender={tender}
              canRequestFinance={canManage}
              archiveActions={
                <RecordArchiveActions
                  record={tender}
                  name={tender.name}
                  api={tenderArchiveApi}
                  canArchive={
                    (tender.status === "Preparing" || canMarkResult) &&
                    has(ADMIN_PERMS.tendersArchive)
                  }
                  canRestore={
                    (tender.status === "Preparing" || canMarkResult) &&
                    has(ADMIN_PERMS.tendersRestore)
                  }
                  canPurge={has(ADMIN_PERMS.tendersPurge)}
                  showArchivedInfo={false}
                  onChanged={(change) => {
                    if (change === "purged") navigate("/admin/tenders");
                    else {
                      void fetchTender();
                      void fetchTimeline();
                    }
                  }}
                />
              }
              nextStep={
                planError || readOnly ? null : (
                  <TenderNextStep
                    tender={tender}
                    steps={readinessSteps}
                    openCount={countOpenChecklistItems(tender.checklistItems)}
                    canManage={canManage}
                    onOpenTab={setActiveTab}
                  />
                )
              }
            />

            <TenderStagePanel
              tender={tender}
              canManage={canManage}
              onChanged={(updated) => {
                setTender(updated);
                void fetchTimeline();
              }}
            />

            {!readOnly && showDeadlineAlert ? (
              <div className="flex items-start gap-2 rounded-lg border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong">
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                <p>
                  {t("tenders.detail.alert.deadlineNear")
                    .replace("{days}", groupNumber(deadlineDays))
                    .replace("{percent}", String(tender.checklistCompletionPercent))}
                </p>
              </div>
            ) : null}

            <Tabs value={activeTab} onValueChange={setActiveTab} className="min-w-0 w-full">
              <ScrollableTabsList
                data-testid="tender-detail-tabs"
                previousLabel={t("common.prev")}
                nextLabel={t("common.next")}
              >
                <TabsTrigger
                  value="info"
                  className="h-full min-w-0 whitespace-normal px-2 py-2 text-center text-xs sm:text-sm"
                >
                  <CheckCircle2 className="mr-1 h-4 w-4 shrink-0" />
                  {t("tenders.detail.tab.info")}
                </TabsTrigger>
                <TabsTrigger
                  value="checklist"
                  className="h-full min-w-0 whitespace-normal px-2 py-2 text-center text-xs sm:text-sm"
                >
                  <Library className="mr-1 h-4 w-4 shrink-0" />
                  {t("tenders.detail.tab.checklist")}
                </TabsTrigger>
                <TabsTrigger
                  value="plan"
                  data-testid="tender-plan-tab-trigger"
                  className="h-full min-w-0 whitespace-normal px-2 py-2 text-center text-xs sm:text-sm"
                >
                  <Calendar className="mr-1 h-4 w-4 shrink-0" />
                  {t("tenders.detail.tab.planAssign")}
                </TabsTrigger>
                <TabsTrigger
                  value="estimate"
                  data-testid="tender-estimate-tab"
                  className="h-full min-w-0 whitespace-normal px-2 py-2 text-center text-xs sm:text-sm"
                >
                  <FileSpreadsheet className="mr-1 h-4 w-4 shrink-0" />
                  {t("tenders.estimate.title")}
                </TabsTrigger>
                <TabsTrigger
                  value="result"
                  className="col-span-2 h-full min-w-0 whitespace-normal px-2 py-2 text-center text-xs sm:col-span-1 sm:text-sm"
                >
                  <Trophy className="mr-1 h-4 w-4 shrink-0" />
                  {t("tenders.detail.tab.resultHistory")}
                </TabsTrigger>
              </ScrollableTabsList>

              <TabsContent value="info" className="mt-3">
                <InfoTab
                  key={tender.rowVersion}
                  tender={tender}
                  onSaved={setTender}
                  canManage={canManage && !isTerminal}
                  onUploadInvitation={handleInvitationUpload}
                />
              </TabsContent>

              <TabsContent value="checklist" className="mt-3">
                <ChecklistTab
                  tender={tender}
                  planPackages={planPackages}
                  assignees={assignees}
                  canManage={canManage}
                  onPatch={handleChecklistPatch}
                  onUpload={handleUpload}
                  onCreate={handleChecklistCreate}
                  onDelete={handleChecklistDelete}
                  onOpenLibrary={setLibraryTargetItemId}
                  isTerminal={!!isTerminal}
                />
              </TabsContent>

              <TabsContent value="plan" className="mt-3">
                <TenderPlanTab
                  tender={tender}
                  packages={planPackages}
                  readiness={readinessSteps}
                  canManage={canAssignDepartment}
                  loadError={planError}
                  onRetry={() => void fetchPlan()}
                />
              </TabsContent>

              <TabsContent value="estimate" className="mt-3">
                <TenderEstimatePanel
                  tender={tender}
                  canManage={canManage}
                  canSubmit={canSubmit}
                  canMarkResult={canMarkResult}
                  canApprove={canApproveEstimate}
                  planReady={stepDone("planning")}
                  financeReady={stepDone("finance")}
                  onTenderChanged={setTender}
                  onApprovedChange={setEstimateApproved}
                />
              </TabsContent>

              <TabsContent value="result" className="mt-3">
                <ResultTab
                  tender={tender}
                  timeline={timeline}
                  timelineLoading={timelineLoading}
                  canMarkResult={canMarkResult && !readOnly}
                  isTerminal={!!isTerminal}
                  onMarkWonClick={() => setMarkWonOpen(true)}
                  onMarkLostClick={() => setMarkLostOpen(true)}
                />
              </TabsContent>
            </Tabs>

            <LibraryPicker
              open={!readOnly && libraryTargetItemId != null}
              onClose={() => setLibraryTargetItemId(null)}
              tender={tender}
              targetItemId={libraryTargetItemId}
              onSubmit={handleAttachFromLibrary}
            />
            <MarkWonDialog
              open={!readOnly && markWonOpen}
              onClose={() => setMarkWonOpen(false)}
              tender={tender}
              onSubmit={handleMarkWon}
            />
            <MarkLostDialog
              open={!readOnly && markLostOpen}
              onClose={() => setMarkLostOpen(false)}
              onSubmit={handleMarkLost}
            />
          </>
        )}
      </div>
    </AdminLayout>
  );
};

export default AdminTenderDetail;
