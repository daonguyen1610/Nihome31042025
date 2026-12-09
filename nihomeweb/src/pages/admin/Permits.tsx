import { Theme } from "@astryxdesign/core/theme";
import { neutralTheme } from "@astryxdesign/theme-neutral";
import { Button as AstryxButton } from "@astryxdesign/core/Button";
import { EmptyState } from "@astryxdesign/core/EmptyState";
import { Heading } from "@astryxdesign/core/Heading";
import { HStack } from "@astryxdesign/core/HStack";
import { Icon as AstryxIcon, type IconProps } from "@astryxdesign/core/Icon";
import { Layout, LayoutContent, StackItem } from "@astryxdesign/core/Layout";
import { Pagination } from "@astryxdesign/core/Pagination";
import { ProgressBar } from "@astryxdesign/core/ProgressBar";
import { SegmentedControl, SegmentedControlItem } from "@astryxdesign/core/SegmentedControl";
import { Selector } from "@astryxdesign/core/Selector";
import { StatusDot, type StatusDotProps } from "@astryxdesign/core/StatusDot";
import { Table, pixel, proportional, type TableColumn } from "@astryxdesign/core/Table";
import { Text } from "@astryxdesign/core/Text";
import { TextInput } from "@astryxdesign/core/TextInput";
import { VStack } from "@astryxdesign/core/VStack";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { collectLookupPages } from "@/lib/pagination";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { useConfirm } from "@/components/ui/confirmation";
import { personOption, type PersonIdentity } from "@/lib/people";
import { type ReactNode, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import {
  AlertTriangle,
  BadgeCheck,
  Building2,
  CheckCircle2,
  CircleDashed,
  ClipboardCheck,
  Clock,
  Droplets,
  Eye,
  FileCheck2,
  FilePlus2,
  FileText,
  FileUp,
  Filter,
  Flame,
  Footprints,
  History,
  Leaf,
  ListChecks,
  Pencil,
  Plus,
  RefreshCcw,
  Search,
  Send,
  ShieldAlert,
  ShieldCheck,
  Trash2,
  XCircle,
  Zap,
  type LucideIcon,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminDocumentUpload from "@/components/admin/AdminDocumentUpload";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import LegalActivationWizard from "@/components/admin/LegalActivationWizard";
import LegalChecklistTemplates from "@/components/admin/LegalChecklistTemplates";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { newIdempotencyKey } from "@/lib/api";
import { isManagedDocumentPath } from "@/lib/url";
import { PageLoading, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { PageHeader } from "@/components/admin/ListLayout";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import {
  adminApi,
  PERMIT_STATUSES,
  type CreatePermitChecklistItemRequest,
  type DepartmentWorkTaskResponse,
  type OperationalProjectListItemResponse,
  type MasterDataOption,
  type PermitChecklistItemResponse,
  type PermitChecklistHistoryResponse,
  type PermitChecklistListParams,
  type PermitChecklistRiskSummary,
  type PermitDocumentKind,
  type PermitStatus,
  type UpdatePermitChecklistItemRequest,
} from "@/services/adminApi";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";

// ------------------------------- helpers -------------------------------

const PERMIT_STATUS_ICON: Record<PermitStatus, LucideIcon> = {
  NotStarted: CircleDashed,
  Preparing: Pencil,
  Submitted: Send,
  UnderReview: Clock,
  NeedMoreDocs: FilePlus2,
  Issued: BadgeCheck,
  Rejected: XCircle,
  Expired: ShieldAlert,
};

const permitTypeIcon = (code?: string | null): LucideIcon => {
  const value = (code ?? "").toLowerCase();
  if (value.includes("pccc") || value.includes("fire")) return Flame;
  if (value.includes("dien") || value.includes("electric")) return Zap;
  if (value.includes("moi-truong") || value.includes("environment")) return Leaf;
  if (value.includes("nuoc") || value.includes("water")) return Droplets;
  if (value.includes("via-he")) return Footprints;
  if (value.includes("an-toan") || value.includes("safety")) return ShieldCheck;
  if (value.includes("hoan-cong") || value.includes("completion")) return ClipboardCheck;
  if (value.includes("gpxd") || value.includes("xay-dung") || value.includes("building"))
    return Building2;
  return FileText;
};

const STATUS_BADGE: Record<PermitStatus, string> = {
  NotStarted: "border-border bg-muted/30 text-foreground",
  Preparing: "border-info/30 bg-info-soft text-info-strong",
  Submitted: "border-info/40 bg-info-soft text-info-strong",
  UnderReview: "border-warning/40 bg-warning-soft text-warning-strong",
  NeedMoreDocs: "border-warning/40 bg-warning-soft text-warning-strong",
  Issued: "border-success/30 bg-success-soft text-success-strong",
  Rejected: "border-destructive/20 bg-destructive/10 text-destructive",
  Expired: "border-destructive/20 bg-destructive/10 text-destructive",
};

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

const permitTypeTone = (code?: string | null) => {
  const value = (code ?? "").toLowerCase();
  if (value.includes("pccc") || value.includes("fire"))
    return "border-warning/40 bg-warning-soft text-warning-strong";
  if (value.includes("dien") || value.includes("electric"))
    return "border-warning/40 bg-warning-soft text-warning-strong";
  if (value.includes("moi-truong") || value.includes("environment"))
    return "border-success/30 bg-success-soft text-success-strong";
  if (value.includes("nuoc") || value.includes("water"))
    return "border-info/40 bg-info-soft text-info-strong";
  if (value.includes("via-he") || value.includes("an-toan") || value.includes("safety"))
    return "border-success/40 bg-success-soft text-success-strong";
  if (value.includes("hoan-cong") || value.includes("completion"))
    return "border-info/40 bg-info-soft text-info-strong";
  if (value.includes("gpxd") || value.includes("xay-dung") || value.includes("building"))
    return "border-info/30 bg-info-soft text-info-strong";
  return "border-border/70 bg-muted/60 text-muted-foreground";
};

const PermitTypeGlyph = ({ code, className }: { code?: string | null; className?: string }) => {
  const Icon = permitTypeIcon(code);
  return (
    <span
      className={cn(
        "flex h-9 w-9 shrink-0 items-center justify-center rounded-lg border",
        permitTypeTone(code),
        className,
      )}
      aria-hidden="true"
    >
      <Icon className="h-4 w-4" />
    </span>
  );
};

const PermitStatusBadge = ({ status, className }: { status: PermitStatus; className?: string }) => {
  const { t } = useI18n();
  const Icon = PERMIT_STATUS_ICON[status];
  return (
    <Badge
      variant="outline"
      className={cn("gap-1 whitespace-nowrap", STATUS_BADGE[status], className)}
    >
      <Icon className="h-3.5 w-3.5" aria-hidden="true" />
      {t(`permits.status.${status}`)}
    </Badge>
  );
};

const nextActionIcon = (tone: NextTone): LucideIcon => {
  if (tone === "danger") return AlertTriangle;
  if (tone === "warning") return Clock;
  if (tone === "info") return Clock;
  if (tone === "success") return CheckCircle2;
  return CircleDashed;
};

const toDateInputValue = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

type NextTone = "danger" | "warning" | "info" | "success" | "muted";
const NEXT_TONE: Record<NextTone, string> = {
  danger: "text-destructive",
  warning: "text-warning-strong",
  info: "text-info-strong",
  success: "text-success-strong",
  muted: "text-muted-foreground",
};
const NEXT_BANNER: Record<NextTone, string> = {
  danger: "border-destructive/20 bg-destructive/10 text-danger-strong",
  warning: "border-warning/40 bg-warning-soft text-warning-strong",
  info: "border-info/30 bg-info-soft text-info-strong",
  success: "border-success/30 bg-success-soft text-success-strong",
  muted: "border-border bg-muted/30 text-foreground",
};

const permitNextStep = (
  row: PermitChecklistItemResponse,
  t: (key: string, params?: Record<string, string | number>) => string,
  lang: string,
): { text: string; tone: NextTone } => {
  if (row.status === "Expired") return { text: t("permits.next.expired"), tone: "danger" };
  if (row.status === "Rejected") return { text: t("permits.next.rejected"), tone: "danger" };
  if (row.status === "NeedMoreDocs")
    return { text: t("permits.next.needMoreDocs"), tone: "warning" };
  if (row.status === "Issued") {
    if (row.isExpiringSoon && row.expiresAt)
      return {
        text: t("permits.next.renewSoon", { date: formatDate(row.expiresAt, lang) }),
        tone: "warning",
      };
    if (row.expiresAt)
      return {
        text: t("permits.next.validUntil", { date: formatDate(row.expiresAt, lang) }),
        tone: "success",
      };
    return { text: t("permits.next.valid"), tone: "success" };
  }
  if (row.status === "Submitted" || row.status === "UnderReview")
    return { text: t("permits.next.underReview"), tone: "info" };
  if (row.status === "NotStarted" || row.status === "Preparing") {
    if (row.isOverdue) return { text: t("permits.next.submitOverdue"), tone: "danger" };
    return { text: t("permits.next.notSubmitted"), tone: "info" };
  }
  if (row.isOverdue) return { text: t("permits.next.submitOverdue"), tone: "danger" };
  return { text: "", tone: "muted" };
};

type PermitRow = { [K in keyof PermitChecklistItemResponse]: PermitChecklistItemResponse[K] };
type PermitRiskFlag = "overdue" | "dueSoon" | "expiringSoon";
type Translate = (key: string, params?: Record<string, string | number>) => string;

const STATUS_DOT_VARIANT: Record<PermitStatus, StatusDotProps["variant"]> = {
  NotStarted: "neutral",
  Preparing: "accent",
  Submitted: "accent",
  UnderReview: "warning",
  NeedMoreDocs: "warning",
  Issued: "success",
  Rejected: "error",
  Expired: "error",
};

const NEXT_ICON_COLOR: Record<NextTone, IconProps["color"]> = {
  danger: "error",
  warning: "warning",
  info: "info",
  success: "success",
  muted: "secondary",
};

const RISK_FILTERS = [
  {
    flag: "overdue",
    labelKey: "permits.risk.overdue",
    count: (risk: PermitChecklistRiskSummary) => risk.overdue,
  },
  {
    flag: "dueSoon",
    labelKey: "permits.risk.dueSoon",
    count: (risk: PermitChecklistRiskSummary) => risk.dueSoon,
  },
  {
    flag: "expiringSoon",
    labelKey: "permits.risk.expiringSoon",
    count: (risk: PermitChecklistRiskSummary) => risk.expiringSoon,
  },
] as const;

const StatusLine = ({
  variant,
  label,
  isStrong,
}: {
  variant: StatusDotProps["variant"];
  label: string;
  isStrong?: boolean;
}) => (
  <HStack gap={2} vAlign="center">
    <StatusDot variant={variant} label={label} />
    <Text weight={isStrong ? "medium" : undefined} type={isStrong ? "body" : "supporting"}>
      {label}
    </Text>
  </HStack>
);

const PermitsTable = ({
  rows,
  canManage,
  lang,
  t,
  onView,
  onEdit,
}: {
  rows: PermitChecklistItemResponse[];
  canManage: boolean;
  lang: string;
  t: Translate;
  onView: (row: PermitChecklistItemResponse) => void;
  onEdit: (row: PermitChecklistItemResponse) => void;
}) => {
  const columns: TableColumn<PermitRow>[] = [
    {
      key: "project",
      header: t("permits.field.project"),
      width: proportional(2),
      renderCell: (r) => (
        <VStack gap={0.5}>
          <Text weight="medium">{r.operationalProjectName ?? "—"}</Text>
          <Text type="supporting">{r.operationalProjectCode ?? "—"}</Text>
        </VStack>
      ),
    },
    {
      key: "permitType",
      header: t("permits.field.permitType"),
      width: proportional(2),
      renderCell: (r) => (
        <HStack gap={2} vAlign="start">
          <AstryxIcon icon={permitTypeIcon(r.permitTypeCode)} size="sm" color="secondary" />
          <VStack gap={0.5}>
            <Text weight="medium">{r.permitTypeLabel ?? r.permitTypeCode}</Text>
            <Text type="supporting">
              {[r.isRequired ? t("legalTemplates.required") : null, r.issuingAgency ?? "—"]
                .filter(Boolean)
                .join(" · ")}
            </Text>
          </VStack>
        </HStack>
      ),
    },
    {
      key: "people",
      header: t("permits.table.people"),
      width: proportional(2),
      renderCell: (r) => (
        <VStack gap={0.5}>
          <Text>{r.ownerName ?? "—"}</Text>
          <Text type="supporting">{r.approverName ?? "—"}</Text>
        </VStack>
      ),
    },
    {
      key: "progress",
      header: t("permits.field.progress"),
      width: pixel(144),
      renderCell: (r) => (
        <VStack gap={1}>
          <HStack gap={2} hAlign="between">
            <Text type="supporting">{taskStatusLabel(t, r.workTaskStatus)}</Text>
            <Text hasTabularNumbers>{r.progressPercent}%</Text>
          </HStack>
          <ProgressBar
            label={taskStatusLabel(t, r.workTaskStatus)}
            isLabelHidden
            value={r.progressPercent}
            variant={r.progressPercent >= 100 ? "success" : "neutral"}
          />
        </VStack>
      ),
    },
    {
      key: "status",
      header: t("permits.field.status"),
      width: proportional(3),
      renderCell: (r) => {
        const next = permitNextStep(r, t, lang);
        return (
          <VStack gap={1}>
            <StatusLine
              variant={STATUS_DOT_VARIANT[r.status]}
              label={t(`permits.status.${r.status}`)}
              isStrong
            />
            {r.isOverdue ? (
              <StatusLine variant="error" label={t("permits.risk.overduePill")} />
            ) : null}
            {r.isDueSoon ? (
              <StatusLine variant="warning" label={t("permits.risk.dueSoonPill")} />
            ) : null}
            {r.isExpiringSoon ? (
              <StatusLine variant="warning" label={t("permits.risk.expiringSoonPill")} />
            ) : null}
            {r.returnCount > 0 ? (
              <Text type="supporting">{t("permits.returnCount", { count: r.returnCount })}</Text>
            ) : null}
            {next.text ? (
              <HStack gap={1} vAlign="start">
                <AstryxIcon
                  icon={nextActionIcon(next.tone)}
                  size="sm"
                  color={NEXT_ICON_COLOR[next.tone]}
                />
                <Text type="supporting">{next.text}</Text>
              </HStack>
            ) : null}
          </VStack>
        );
      },
    },
    {
      key: "dates",
      header: t("permits.table.dates"),
      width: pixel(152),
      renderCell: (r) => (
        <VStack gap={0.5}>
          <Text type="supporting">
            {t("permits.field.targetDeadlineShort")}: {formatDate(r.targetDeadline, lang)}
          </Text>
          <Text type="supporting">
            {t("permits.field.expiresAtShort")}: {formatDate(r.expiresAt, lang)}
          </Text>
        </VStack>
      ),
    },
    {
      key: "actions",
      header: t("common.actions"),
      width: pixel(80),
      align: "end",
      renderCell: (r) => (
        <HStack gap={1} hAlign="end">
          <AstryxButton
            variant="ghost"
            isIconOnly
            label={t("common.view")}
            icon={<AstryxIcon icon={Eye} size="sm" />}
            onClick={() => onView(r)}
          />
          {canManage ? (
            <AstryxButton
              variant="ghost"
              isIconOnly
              label={t("common.edit")}
              icon={<AstryxIcon icon={Pencil} size="sm" />}
              onClick={() => onEdit(r)}
            />
          ) : null}
        </HStack>
      ),
    },
  ];
  return (
    <Table
      data={rows.map((r) => ({ ...r }))}
      columns={columns}
      idKey="id"
      density="balanced"
      dividers="rows"
      hasHover
      verticalAlign="top"
    />
  );
};

const WORK_TASK_STATUSES = [
  "Planned",
  "InProgress",
  "Completed",
  "Verified",
  "Cancelled",
  "Disabled",
] as const;
const taskStatusLabel = (
  t: (key: string, params?: Record<string, string | number>) => string,
  status?: string | null,
) =>
  status && (WORK_TASK_STATUSES as readonly string[]).includes(status)
    ? t(`workPackages.taskStatus.${status}`)
    : (status ?? "—");

const PERMIT_HISTORY_ACTIONS = [
  "Updated",
  "StatusChanged",
  "SubmittedPackageUploaded",
  "IssuedPermitUploaded",
  "SeededLegalScenario",
] as const;
const historyActionLabel = (
  t: (key: string, params?: Record<string, string | number>) => string,
  action: string,
) =>
  (PERMIT_HISTORY_ACTIONS as readonly string[]).includes(action)
    ? t(`permits.historyAction.${action}`)
    : t("permits.historyAction.Other");

const permitStatusLabel = (
  t: (key: string, params?: Record<string, string | number>) => string,
  status?: string | null,
) =>
  status && PERMIT_STATUSES.includes(status as PermitStatus)
    ? t(`permits.status.${status}`)
    : (status ?? "—");

const fileDisplayName = (path?: string | null) => {
  if (!path) return null;
  const name = path.split("/").pop() ?? path;
  try {
    return decodeURIComponent(name);
  } catch {
    return name;
  }
};

/** Local YYYY-MM-DD → `${YYYY-MM-DD}T00:00:00.000Z`. Keeps the picked
 * calendar date intact across the UTC+7 boundary. */
const toUtcMidnight = (yyyyMmDd: string): string => (yyyyMmDd ? `${yyyyMmDd}T00:00:00.000Z` : "");

interface UserOption extends PersonIdentity {
  id: number;
  fullName: string;
}

interface PermitForm {
  projectId: number | null;
  permitTypeCode: string;
  status: PermitStatus;
  issuingAgency: string;
  ownerUserId: number | null;
  targetDeadline: string;
  submittedAt: string;
  issuedAt: string;
  expiresAt: string;
  note: string;
  /** Only when the status moves to Bổ sung hồ sơ (QT-04 bước 4). */
  agencyRequest: string;
  needsRevision: "" | "yes" | "no";
  designDeadline: string;
  designerUserId: number | null;
}

const emptyForm = (): PermitForm => ({
  projectId: null,
  permitTypeCode: "",
  status: "NotStarted",
  issuingAgency: "",
  ownerUserId: null,
  targetDeadline: "",
  submittedAt: "",
  issuedAt: "",
  expiresAt: "",
  note: "",
  agencyRequest: "",
  needsRevision: "",
  designDeadline: "",
  designerUserId: null,
});

const formFrom = (row: PermitChecklistItemResponse): PermitForm => ({
  projectId: row.operationalProjectId,
  permitTypeCode: row.permitTypeCode,
  status: row.status,
  issuingAgency: row.issuingAgency ?? "",
  ownerUserId: row.ownerUserId ?? null,
  targetDeadline: toDateInputValue(row.targetDeadline),
  submittedAt: toDateInputValue(row.submittedAt),
  issuedAt: toDateInputValue(row.issuedAt),
  expiresAt: toDateInputValue(row.expiresAt),
  note: row.note ?? "",
  agencyRequest: "",
  needsRevision: "",
  designDeadline: "",
  designerUserId: null,
});

// -------------------------------- page ---------------------------------

const AdminPermits = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const confirmAction = useConfirm();
  const [searchParams] = useSearchParams();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.permitsManage);
  const canPickUser = has(ADMIN_PERMS.peopleDirectory);

  // list state
  const [rows, setRows] = useState<PermitChecklistItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [risk, setRisk] = useState<PermitChecklistRiskSummary>({
    overdue: 0,
    dueSoon: 0,
    expiringSoon: 0,
    totalOpen: 0,
  });
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // filters
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [projectId, setProjectId] = useState<number | null>(() => {
    const value = Number(searchParams.get("operationalProjectId"));
    return Number.isInteger(value) && value > 0 ? value : null;
  });
  const [permitTypeCode, setPermitTypeCode] = useState<string>("");
  const [status, setStatus] = useState<PermitStatus | "">("");
  const [ownerUserId, setOwnerUserId] = useState<number | null>(null);
  const [approverUserId, setApproverUserId] = useState<number | null>(null);
  const [flag, setFlag] = useState<"" | "overdue" | "dueSoon" | "expiringSoon">("");
  const [filtersOpen, setFiltersOpen] = useState(false);
  const [page, setPage] = useState(1);
  const pageSize = 20;

  // lookups
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [permitTypes, setPermitTypes] = useState<MasterDataOption[]>([]);
  const [users, setUsers] = useState<UserOption[]>([]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const [projResp, typesResp] = await Promise.all([
          collectLookupPages((page) =>
            adminApi.listOperationalProjects({ pageSize: 200, page }),
          ).catch(() => ({
            data: { total: 0, page: 1, pageSize: 200, items: [] },
          })),
          adminApi.getMasterDataOptions("permit_type", lang).catch(() => ({ data: [] })),
        ]);
        if (cancelled) return;
        setProjects(projResp.data.items ?? []);
        setPermitTypes((typesResp.data ?? []).filter((o) => o.isActive));

        if (canPickUser) {
          try {
            const { data } = await adminApi.getPeopleDirectory();
            if (!cancelled) {
              setUsers(
                (data.items ?? []).map((u) => ({
                  ...u,
                  id: u.id,
                  fullName: u.fullName ?? u.email ?? `#${u.id}`,
                })),
              );
            }
          } catch {
            // no permission → filter stays hidden
          }
        }
      } catch {
        // non-fatal
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [canPickUser, lang]);

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: PermitChecklistListParams = { page, pageSize };
      if (settledSearch.trim()) params.search = settledSearch.trim();
      if (projectId != null) params.operationalProjectId = projectId;
      if (permitTypeCode) params.permitTypeCode = permitTypeCode;
      if (status) params.status = status;
      if (ownerUserId != null) params.ownerUserId = ownerUserId;
      if (approverUserId != null) params.approverUserId = approverUserId;
      if (flag === "overdue") params.overdue = true;
      if (flag === "dueSoon") params.dueSoon = true;
      if (flag === "expiringSoon") params.expiringSoon = true;
      const { data } = await adminApi.listPermits(params);
      if (!isCurrent()) return;
      setRows(data.items ?? []);
      setTotal(data.total ?? 0);
      setRisk(data.risk);
    } catch (err) {
      if (!isCurrent()) return;
      setError(uiError(err));
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [
    startListRequest,
    page,
    settledSearch,
    projectId,
    permitTypeCode,
    status,
    ownerUserId,
    approverUserId,
    flag,
    uiError,
    toast,
    t,
  ]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const hasActiveFilter =
    search.trim().length > 0 ||
    projectId != null ||
    permitTypeCode !== "" ||
    status !== "" ||
    ownerUserId != null ||
    approverUserId != null ||
    flag !== "";

  const advancedFilterCount = [
    projectId != null,
    permitTypeCode !== "",
    status !== "",
    ownerUserId != null,
    approverUserId != null,
    flag !== "",
  ].filter(Boolean).length;
  const projectOptions = useMemo(
    () =>
      projects.map((p) => ({
        value: String(p.id),
        label: `${p.code} — ${p.name}`,
      })),
    [projects],
  );
  const userOptions = useMemo(() => users.map((u) => personOption(u, t)), [users, t]);

  const resetFilters = () => {
    setSearch("");
    setProjectId(null);
    setPermitTypeCode("");
    setStatus("");
    setOwnerUserId(null);
    setApproverUserId(null);
    setFlag("");
    setPage(1);
  };

  // -------- CRUD dialogs --------
  const [dialogMode, setDialogMode] = useState<"create" | "edit" | null>(null);
  const [editing, setEditing] = useState<PermitChecklistItemResponse | null>(null);
  const [viewing, setViewing] = useState<PermitChecklistItemResponse | null>(null);
  const [permitHistory, setPermitHistory] = useState<PermitChecklistHistoryResponse[]>([]);
  const [viewTask, setViewTask] = useState<DepartmentWorkTaskResponse | null>(null);
  const [taskProgress, setTaskProgress] = useState(1);
  const [taskRejectReason, setTaskRejectReason] = useState("");
  const [taskSaving, setTaskSaving] = useState(false);
  const [setupProjectId, setSetupProjectId] = useState<number | null>(null);
  const openedPermitIdRef = useRef<number | null>(null);
  const [pendingDelete, setPendingDelete] = useState<PermitChecklistItemResponse | null>(null);
  const [form, setForm] = useState<PermitForm | null>(null);
  const [saving, setSaving] = useState(false);
  const [deleting, setDeleting] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [designTeam, setDesignTeam] = useState<{ userId: number; name: string }[]>([]);
  /** The authority sends the permit back: Pháp lý records the request and, for drawings, a design task. */
  const returning =
    dialogMode === "edit" && editing?.status !== "NeedMoreDocs" && form?.status === "NeedMoreDocs";

  useEffect(() => {
    if (!returning || !editing) return;
    void adminApi
      .getPermitDesignTeam(editing.id)
      .then(({ data }) => setDesignTeam(data))
      .catch(() => setDesignTeam([]));
  }, [returning, editing]);

  useEffect(() => {
    const permitId = Number(searchParams.get("permitId"));
    if (!Number.isInteger(permitId) || permitId <= 0 || openedPermitIdRef.current === permitId)
      return;
    openedPermitIdRef.current = permitId;
    void adminApi
      .getPermit(permitId)
      .then(({ data }) => setViewing(data))
      .catch((err) =>
        toast({
          title: t("common.error"),
          description: uiError(err),
          variant: "destructive",
        }),
      );
  }, [searchParams, t, toast, uiError]);

  useEffect(() => {
    if (!viewing) {
      setPermitHistory([]);
      setViewTask(null);
      setTaskRejectReason("");
      return;
    }
    let cancelled = false;
    void Promise.all([
      adminApi
        .getPermitHistory(viewing.id)
        .then(({ data }) => data)
        .catch(() => []),
      viewing.workPackageId && viewing.workTaskId
        ? adminApi
            .getWorkPackage(viewing.workPackageId)
            .then(({ data }) => data.tasks.find((task) => task.id === viewing.workTaskId) ?? null)
            .catch(() => null)
        : Promise.resolve(null),
    ]).then(([history, task]) => {
      if (cancelled) return;
      setPermitHistory(history);
      setViewTask(task);
      setTaskProgress(Math.max(1, Math.min(99, task?.progressPercent || 1)));
    });
    return () => {
      cancelled = true;
    };
  }, [viewing]);

  const refreshViewedPermit = async () => {
    if (!viewing) return;
    const [{ data: permit }, task] = await Promise.all([
      adminApi.getPermit(viewing.id),
      viewing.workPackageId && viewing.workTaskId
        ? adminApi
            .getWorkPackage(viewing.workPackageId)
            .then(({ data }) => data.tasks.find((item) => item.id === viewing.workTaskId) ?? null)
        : Promise.resolve(null),
    ]);
    setViewing(permit);
    setViewTask(task);
    setTaskProgress(Math.max(1, Math.min(99, task?.progressPercent || 1)));
    await fetchList();
  };

  const updateViewedTaskProgress = async (complete: boolean) => {
    if (!viewing?.workPackageId || !viewTask) return;
    if (
      complete &&
      viewTask.hasSubtasks &&
      !(await confirmAction(t("workPackages.confirm.completeParent"), {
        destructive: false,
        confirmLabel: t("workPackages.action.completeTask"),
      }))
    )
      return;
    setTaskSaving(true);
    try {
      await adminApi.updateWorkTaskProgress(
        viewing.workPackageId,
        viewTask.id,
        {
          progressPercent: complete ? 100 : taskProgress,
          status: complete ? "Completed" : "InProgress",
          confirmSubtasksCompletion: complete && viewTask.hasSubtasks,
          rowVersion: viewTask.rowVersion,
        },
        newIdempotencyKey(),
      );
      await refreshViewedPermit();
    } catch (cause) {
      toast({
        title: t("common.error"),
        description: uiError(cause),
        variant: "destructive",
      });
    } finally {
      setTaskSaving(false);
    }
  };

  const decideViewedTask = async (approve: boolean) => {
    if (!viewing?.workPackageId || !viewTask || (!approve && !taskRejectReason.trim())) return;
    setTaskSaving(true);
    try {
      if (approve) {
        await adminApi.verifyWorkTask(
          viewing.workPackageId,
          viewTask.id,
          viewTask.rowVersion,
          newIdempotencyKey(),
        );
        toast({ title: t("workPackages.toast.verified") });
      } else {
        await adminApi.rejectWorkTask(
          viewing.workPackageId,
          viewTask.id,
          viewTask.rowVersion,
          taskRejectReason.trim(),
          newIdempotencyKey(),
        );
        setTaskRejectReason("");
        toast({ title: t("workPackages.toast.returned") });
      }
      await refreshViewedPermit();
    } catch (cause) {
      toast({
        title: t("common.error"),
        description: uiError(cause),
        variant: "destructive",
      });
    } finally {
      setTaskSaving(false);
    }
  };

  const openCreate = () => {
    setEditing(null);
    setForm(emptyForm());
    setFormError(null);
    setDialogMode("create");
  };

  const openEdit = (row: PermitChecklistItemResponse) => {
    setEditing(row);
    setForm(formFrom(row));
    setFormError(null);
    setDialogMode("edit");
  };

  const closeForm = () => {
    setDialogMode(null);
    setEditing(null);
    setForm(null);
    setFormError(null);
  };

  const submitForm = async () => {
    if (!form || !dialogMode) return;
    setFormError(null);
    if (dialogMode === "create" && (!form.projectId || !form.permitTypeCode)) {
      setFormError(t("permits.form.projectTypeRequired"));
      return;
    }
    setSaving(true);
    try {
      if (dialogMode === "create") {
        const payload: CreatePermitChecklistItemRequest = {
          operationalProjectId: form.projectId!,
          permitTypeCode: form.permitTypeCode,
          status: form.status,
          issuingAgency: form.issuingAgency.trim() || null,
          ownerUserId: form.ownerUserId,
          targetDeadline: toUtcMidnight(form.targetDeadline) || null,
          submittedAt: toUtcMidnight(form.submittedAt) || null,
          issuedAt: toUtcMidnight(form.issuedAt) || null,
          expiresAt: toUtcMidnight(form.expiresAt) || null,
          note: form.note.trim() || null,
        };
        await adminApi.createPermit(payload);
        toast({ title: t("permits.created") });
        closeForm();
        setPage(1);
        await fetchList();
        return;
      }
      if (!editing) return;
      // Compute an explicit patch payload — Clear* flags are used only when
      // the field was previously set and the operator wiped it clean.
      const payload: UpdatePermitChecklistItemRequest = { status: form.status };
      if (returning) {
        if (!form.agencyRequest.trim()) {
          setFormError(t("permits.return.requestRequired"));
          return;
        }
        if (!form.needsRevision) {
          setFormError(t("permits.return.revisionRequired"));
          return;
        }
        if (form.needsRevision === "yes" && !form.designDeadline) {
          setFormError(t("permits.return.deadlineRequired"));
          return;
        }
        payload.agencyRequest = form.agencyRequest.trim();
        payload.needsDrawingRevision = form.needsRevision === "yes";
        if (form.needsRevision === "yes") {
          payload.designDeadline = toUtcMidnight(form.designDeadline);
          payload.designerUserId = form.designerUserId;
        }
      }
      const nextAgency = form.issuingAgency.trim();
      if (nextAgency !== (editing.issuingAgency ?? "")) {
        if (nextAgency.length === 0) payload.clearIssuingAgency = true;
        else payload.issuingAgency = nextAgency;
      }
      if ((form.ownerUserId ?? null) !== (editing.ownerUserId ?? null)) {
        if (form.ownerUserId == null) payload.clearOwner = true;
        else payload.ownerUserId = form.ownerUserId;
      }
      applyDatePatch("targetDeadline", form.targetDeadline, editing.targetDeadline, payload);
      applyDatePatch("submittedAt", form.submittedAt, editing.submittedAt, payload);
      applyDatePatch("issuedAt", form.issuedAt, editing.issuedAt, payload);
      applyDatePatch("expiresAt", form.expiresAt, editing.expiresAt, payload);
      const nextNote = form.note.trim();
      if (nextNote !== (editing.note ?? "")) {
        if (nextNote.length === 0) payload.clearNote = true;
        else payload.note = nextNote;
      }

      await adminApi.updatePermit(editing.id, payload);
      toast({ title: t("permits.updated") });
      closeForm();
      await fetchList();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  const deletePermit = async () => {
    if (!pendingDelete) return;
    setDeleting(true);
    try {
      await adminApi.deletePermit(pendingDelete.id);
      setPendingDelete(null);
      toast({ title: t("permits.deleted") });
      if (rows.length === 1 && page > 1) setPage((current) => current - 1);
      else await fetchList();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setDeleting(false);
    }
  };

  const uploadPermitFile = async (id: number, kind: PermitDocumentKind, file: File) => {
    const { data } = await adminApi.uploadPermitDocument(id, kind, file);
    const path = kind === "SubmittedPackage" ? data.submittedFilePath : data.issuedFilePath;
    if (!path) throw new Error(t("common.documentUpload.error"));
    return path;
  };

  const refreshPermitAfterUpload = async (id: number) => {
    const { data } = await adminApi.getPermit(id);
    setEditing((current) => (current?.id === id ? data : current));
    setViewing((current) => (current?.id === id ? data : current));
    await fetchList();
    toast({ title: t("permits.document.uploaded") });
  };

  const applyDatePatch = (
    key: "targetDeadline" | "submittedAt" | "issuedAt" | "expiresAt",
    nextLocal: string,
    prev: string | null | undefined,
    payload: UpdatePermitChecklistItemRequest,
  ) => {
    const prevLocal = toDateInputValue(prev);
    if (nextLocal === prevLocal) return;
    const clearKey =
      key === "targetDeadline"
        ? "clearTargetDeadline"
        : key === "submittedAt"
          ? "clearSubmittedAt"
          : key === "issuedAt"
            ? "clearIssuedAt"
            : "clearExpiresAt";
    if (nextLocal.length === 0) {
      (payload as Record<string, unknown>)[clearKey] = true;
    } else {
      (payload as Record<string, unknown>)[key] = toUtcMidnight(nextLocal);
    }
  };

  const viewingNext = viewing ? permitNextStep(viewing, t, lang) : null;
  const viewingPermitReady =
    viewing != null &&
    viewing.status === "Issued" &&
    Boolean(viewing.issuedAt) &&
    Boolean(viewing.issuedFilePath);

  // ----------------------------- render -----------------------------

  return (
    <AdminLayout>
      <Theme theme={neutralTheme} mode="light">
        <Layout
          height="auto"
          content={
            <LayoutContent padding={0}>
              <VStack padding={4} gap={6}>
                <HStack gap={3} vAlign="start" wrap="wrap">
                  <StackItem size="fill">
                    <VStack gap={1}>
                      <Heading level={1}>{t("permits.title")}</Heading>
                      <Text type="supporting">{t("permits.subtitle")}</Text>
                    </VStack>
                  </StackItem>
                  {canManage ? (
                    <VStack gap={1} hAlign="end">
                      <AstryxButton
                        variant="primary"
                        label={t("permits.setupLegal")}
                        icon={<AstryxIcon icon={Plus} size="sm" />}
                        isDisabled={!projectId}
                        onClick={() => projectId && setSetupProjectId(projectId)}
                      />
                      {!projectId ? (
                        <Text type="supporting">{t("permits.setupLegalHint")}</Text>
                      ) : null}
                    </VStack>
                  ) : null}
                </HStack>

                {has("permit.templates.view") ? <LegalChecklistTemplates /> : null}

                <HStack gap={3} vAlign="center" hAlign="between" wrap="wrap">
                  <SegmentedControl
                    label={t("permits.risk.open")}
                    value={flag || "all"}
                    onChange={(value) => {
                      setFlag(value === "all" ? "" : (value as PermitRiskFlag));
                      setPage(1);
                    }}
                  >
                    <SegmentedControlItem
                      value="all"
                      label={`${t("common.all")} (${risk.totalOpen})`}
                    />
                    {RISK_FILTERS.map(({ flag: riskFlag, labelKey, count }) => (
                      <SegmentedControlItem
                        key={riskFlag}
                        value={riskFlag}
                        label={`${t(labelKey)} (${count(risk)})`}
                      />
                    ))}
                  </SegmentedControl>
                  <VStack width={300}>
                    <TextInput
                      label={t("permits.filter.searchLabel")}
                      isLabelHidden
                      value={search}
                      onChange={(value) => {
                        setSearch(value);
                        setPage(1);
                      }}
                      placeholder={t("permits.filter.search")}
                      startIcon={<AstryxIcon icon={Search} size="sm" />}
                    />
                  </VStack>
                </HStack>

                <HStack gap={3} vAlign="end" wrap="wrap">
                  <Selector
                    label={t("permits.field.status")}
                    placeholder={t("permits.filter.allStatuses")}
                    hasClear
                    value={status || null}
                    options={PERMIT_STATUSES.map((s) => ({
                      value: s,
                      label: t(`permits.status.${s}`),
                    }))}
                    onChange={(value) => {
                      setStatus((value ?? "") as PermitStatus | "");
                      setPage(1);
                    }}
                  />
                  <Selector
                    label={t("permits.field.permitType")}
                    placeholder={t("permits.filter.allTypes")}
                    hasClear
                    value={permitTypeCode || null}
                    options={permitTypes.map((c) => ({ value: c.code, label: c.name }))}
                    onChange={(value) => {
                      setPermitTypeCode(value ?? "");
                      setPage(1);
                    }}
                  />
                  {projectOptions.length > 0 ? (
                    <Selector
                      label={t("permits.field.project")}
                      placeholder={t("permits.filter.allProjects")}
                      hasClear
                      hasSearch
                      value={projectId != null ? String(projectId) : null}
                      options={projectOptions}
                      onChange={(value) => {
                        setProjectId(value ? Number(value) : null);
                        setPage(1);
                      }}
                    />
                  ) : null}
                  {canPickUser && userOptions.length > 0 ? (
                    <>
                      <Selector
                        label={t("permits.field.owner")}
                        placeholder={t("permits.filter.allOwners")}
                        hasClear
                        hasSearch
                        value={ownerUserId != null ? String(ownerUserId) : null}
                        options={userOptions}
                        onChange={(value) => {
                          setOwnerUserId(value ? Number(value) : null);
                          setPage(1);
                        }}
                      />
                      <Selector
                        label={t("permits.field.approver")}
                        placeholder={t("permits.filter.allApprovers")}
                        hasClear
                        hasSearch
                        value={approverUserId != null ? String(approverUserId) : null}
                        options={userOptions}
                        onChange={(value) => {
                          setApproverUserId(value ? Number(value) : null);
                          setPage(1);
                        }}
                      />
                    </>
                  ) : null}
                  <AstryxButton
                    isIconOnly
                    label={t("common.refresh")}
                    icon={<AstryxIcon icon={RefreshCcw} size="sm" />}
                    isLoading={loading}
                    onClick={() => void fetchList()}
                  />
                  <AstryxButton
                    variant="ghost"
                    isIconOnly
                    icon={<AstryxIcon icon={XCircle} size="sm" />}
                    label={t("common.reset")}
                    isDisabled={loading}
                    onClick={resetFilters}
                  />
                </HStack>

                {loading ? (
                  <PageLoading />
                ) : error ? (
                  <PageError message={error} onRetry={() => void fetchList()} />
                ) : rows.length === 0 ? (
                  <EmptyState
                    title={hasActiveFilter ? t("permits.emptyFiltered") : t("permits.empty")}
                    actions={
                      hasActiveFilter ? (
                        <AstryxButton label={t("common.reset")} onClick={resetFilters} />
                      ) : undefined
                    }
                  />
                ) : (
                  <VStack gap={4}>
                    <PermitsTable
                      rows={rows}
                      canManage={canManage}
                      lang={lang}
                      t={t}
                      onView={setViewing}
                      onEdit={openEdit}
                    />
                    <HStack gap={3} vAlign="center" hAlign="between" wrap="wrap">
                      <Text type="supporting">
                        {t("permits.total").replace("{count}", String(total))}
                      </Text>
                      {totalPages > 1 ? (
                        <Pagination
                          variant="compact"
                          page={page}
                          totalPages={totalPages}
                          onChange={setPage}
                        />
                      ) : null}
                    </HStack>
                  </VStack>
                )}
              </VStack>
            </LayoutContent>
          }
        />
      </Theme>

      {/* Create / edit dialog */}
      <Dialog open={dialogMode !== null} onOpenChange={(open) => (!open ? closeForm() : undefined)}>
        <DialogContent
          className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden"
          data-testid="permit-form-dialog"
        >
          <DialogHeader className="shrink-0 break-words pr-6">
            <DialogTitle>
              {t(dialogMode === "create" ? "permits.form.createTitle" : "permits.form.title")}
            </DialogTitle>
            <DialogDescription>
              {dialogMode === "edit" && editing ? (
                <span className="text-xs text-muted-foreground">
                  {(editing.designProjectCode ?? "") +
                    " — " +
                    (editing.permitTypeLabel ?? editing.permitTypeCode)}
                </span>
              ) : null}
              <span className="mt-1 block">{t("permits.form.hint")}</span>
            </DialogDescription>
          </DialogHeader>
          {form ? (
            <div className="grid min-h-0 min-w-0 gap-3 overflow-y-auto overscroll-contain md:grid-cols-2 [&>*]:min-w-0">
              {dialogMode === "create" ? (
                <>
                  <FieldScope>
                    <Label>{t("permits.field.project")}</Label>
                    <SearchableSelect
                      className="mt-1"
                      value={form.projectId != null ? String(form.projectId) : ""}
                      onChange={(value) =>
                        setForm((current) =>
                          current
                            ? { ...current, projectId: value ? Number(value) : null }
                            : current,
                        )
                      }
                      options={projectOptions}
                      placeholder={t("permits.form.selectProject")}
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("permits.field.permitType")}</Label>
                    <Select
                      value={form.permitTypeCode}
                      onValueChange={(value) =>
                        setForm((current) =>
                          current ? { ...current, permitTypeCode: value } : current,
                        )
                      }
                    >
                      <SelectTrigger className="mt-1 h-9">
                        <SelectValue placeholder={t("permits.form.selectType")} />
                      </SelectTrigger>
                      <SelectContent>
                        {permitTypes.map((type) => (
                          <SelectItem key={type.code} value={type.code}>
                            {type.name}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                  </FieldScope>
                </>
              ) : null}
              <FieldScope>
                <Label>{t("permits.field.status")}</Label>
                <Select
                  value={form.status}
                  onValueChange={(v) =>
                    setForm((f) => (f ? { ...f, status: v as PermitStatus } : f))
                  }
                >
                  <SelectTrigger className="mt-1 h-9">
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    {PERMIT_STATUSES.map((s) => (
                      <SelectItem key={s} value={s}>
                        {t(`permits.status.${s}`)}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
              {returning ? (
                <div className="space-y-3 rounded-md border p-3 md:col-span-2">
                  <p className="text-sm text-muted-foreground">{t("permits.return.hint")}</p>
                  <FieldScope>
                    <Label>{t("permits.return.request")}</Label>
                    <Textarea
                      className="mt-1"
                      rows={3}
                      maxLength={3000}
                      value={form.agencyRequest}
                      onChange={(e) =>
                        setForm((f) => (f ? { ...f, agencyRequest: e.target.value } : f))
                      }
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("permits.return.needsRevision")}</Label>
                    <Select
                      value={form.needsRevision}
                      onValueChange={(v) =>
                        setForm((f) =>
                          f ? { ...f, needsRevision: v as PermitForm["needsRevision"] } : f,
                        )
                      }
                    >
                      <SelectTrigger className="mt-1 h-9">
                        <SelectValue placeholder={t("permits.return.choose")} />
                      </SelectTrigger>
                      <SelectContent>
                        <SelectItem value="yes">{t("permits.return.revisionYes")}</SelectItem>
                        <SelectItem value="no">{t("permits.return.revisionNo")}</SelectItem>
                      </SelectContent>
                    </Select>
                  </FieldScope>
                  {form.needsRevision === "yes" ? (
                    <>
                      <FieldScope>
                        <Label>{t("permits.return.deadline")}</Label>
                        <Input
                          type="date"
                          className="mt-1"
                          value={form.designDeadline}
                          onChange={(e) =>
                            setForm((f) => (f ? { ...f, designDeadline: e.target.value } : f))
                          }
                        />
                      </FieldScope>
                      <FieldScope>
                        <Label>{t("permits.return.designer")}</Label>
                        <SearchableSelect
                          ariaLabel={t("permits.return.designer")}
                          className="mt-1"
                          value={form.designerUserId != null ? String(form.designerUserId) : ""}
                          onChange={(v) =>
                            setForm((f) => (f ? { ...f, designerUserId: v ? Number(v) : null } : f))
                          }
                          options={[
                            { value: "", label: t("permits.return.designerQueue") },
                            ...designTeam.map((person) => ({
                              value: String(person.userId),
                              label: person.name,
                            })),
                          ]}
                          placeholder={t("permits.return.designerQueue")}
                        />
                        {designTeam.length === 0 ? (
                          <p className="mt-1 text-xs text-muted-foreground">
                            {t("permits.return.noDesigner")}
                          </p>
                        ) : null}
                      </FieldScope>
                    </>
                  ) : null}
                </div>
              ) : null}
              <FieldScope>
                <Label>{t("permits.field.agency")}</Label>
                <Input
                  value={form.issuingAgency}
                  onChange={(e) =>
                    setForm((f) => (f ? { ...f, issuingAgency: e.target.value } : f))
                  }
                />
              </FieldScope>
              {canPickUser ? (
                <FieldScope className="md:col-span-2">
                  <Label>{t("permits.field.owner")}</Label>
                  <SearchableSelect
                    ariaLabel={t("permits.field.owner")}
                    className="mt-1"
                    value={form.ownerUserId != null ? String(form.ownerUserId) : ""}
                    onChange={(v) =>
                      setForm((f) => (f ? { ...f, ownerUserId: v ? Number(v) : null } : f))
                    }
                    options={[{ value: "", label: t("permits.form.ownerNone") }, ...userOptions]}
                    placeholder={t("permits.form.ownerNone")}
                    disabled={Boolean(editing?.workTaskId)}
                  />
                </FieldScope>
              ) : null}
              <FieldScope>
                <Label>{t("permits.field.targetDeadline")}</Label>
                <Input
                  type="date"
                  value={form.targetDeadline}
                  disabled={Boolean(editing?.workTaskId)}
                  onChange={(e) =>
                    setForm((f) => (f ? { ...f, targetDeadline: e.target.value } : f))
                  }
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("permits.field.submittedAt")}</Label>
                <Input
                  type="date"
                  value={form.submittedAt}
                  onChange={(e) => setForm((f) => (f ? { ...f, submittedAt: e.target.value } : f))}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("permits.field.issuedAt")}</Label>
                <Input
                  type="date"
                  value={form.issuedAt}
                  onChange={(e) => setForm((f) => (f ? { ...f, issuedAt: e.target.value } : f))}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("permits.field.expiresAt")}</Label>
                <Input
                  type="date"
                  value={form.expiresAt}
                  onChange={(e) => setForm((f) => (f ? { ...f, expiresAt: e.target.value } : f))}
                />
              </FieldScope>
              <FieldScope className="md:col-span-2">
                <Label>{t("permits.field.note")}</Label>
                <Textarea
                  rows={3}
                  value={form.note}
                  onChange={(e) => setForm((f) => (f ? { ...f, note: e.target.value } : f))}
                />
              </FieldScope>
              {dialogMode === "edit" && editing ? (
                <div className="space-y-4 md:col-span-2">
                  <PermitDocumentField
                    permitId={editing.id}
                    label={t("permits.document.submittedPackage")}
                    icon={<FileUp className="h-4 w-4 text-muted-foreground" aria-hidden="true" />}
                    path={editing.submittedFilePath}
                    uploadFile={(file) => uploadPermitFile(editing.id, "SubmittedPackage", file)}
                    onUploaded={() => refreshPermitAfterUpload(editing.id)}
                    disabled={saving}
                    testId="permit-submitted-package-upload"
                  />
                  <PermitDocumentField
                    permitId={editing.id}
                    label={t("permits.document.issuedPermit")}
                    icon={<BadgeCheck className="h-4 w-4 text-success-strong" aria-hidden="true" />}
                    path={editing.issuedFilePath}
                    uploadFile={(file) => uploadPermitFile(editing.id, "IssuedPermit", file)}
                    onUploaded={() => refreshPermitAfterUpload(editing.id)}
                    disabled={saving}
                    testId="permit-issued-file-upload"
                  />
                </div>
              ) : null}
            </div>
          ) : null}
          {formError ? <p className="text-sm text-destructive">{formError}</p> : null}
          <DialogFooter className="shrink-0 gap-2">
            <Button variant="outline" onClick={closeForm} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button onClick={() => void submitForm()} disabled={saving || !canManage}>
              {saving
                ? t("common.loading")
                : t(dialogMode === "create" ? "permits.form.create" : "common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={viewing !== null}
        onOpenChange={(open) => {
          if (!open) setViewing(null);
        }}
      >
        <DialogContent
          className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden"
          data-testid="permit-detail-dialog"
        >
          <DialogHeader className="shrink-0 break-words pr-6">
            <div className="flex items-center gap-3">
              {viewing ? (
                <PermitTypeGlyph code={viewing.permitTypeCode} className="h-10 w-10" />
              ) : null}
              <div className="min-w-0">
                <DialogTitle>{t("permits.viewTitle")}</DialogTitle>
                <DialogDescription>
                  {viewing
                    ? `${viewing.operationalProjectCode ?? ""} — ${viewing.permitTypeLabel ?? viewing.permitTypeCode}`
                    : ""}
                </DialogDescription>
              </div>
            </div>
          </DialogHeader>
          {viewing ? (
            <dl className="grid min-h-0 min-w-0 gap-4 overflow-y-auto overscroll-contain rounded-lg border bg-muted/10 p-4 sm:grid-cols-2 [&>*]:min-w-0">
              {viewingNext?.text ? (
                <div
                  className={cn(
                    "flex items-start gap-2 rounded-md border p-3 text-sm sm:col-span-2",
                    NEXT_BANNER[viewingNext.tone],
                  )}
                >
                  {viewingNext.tone === "success" ? (
                    <FileCheck2 className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  ) : viewingNext.tone === "danger" ? (
                    <ShieldAlert className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  ) : (
                    <Clock className="mt-0.5 h-4 w-4 shrink-0" aria-hidden="true" />
                  )}
                  <p>{viewingNext.text}</p>
                </div>
              ) : null}
              <DetailValue
                label={t("permits.field.project")}
                value={`${viewing.operationalProjectCode ?? ""} — ${viewing.operationalProjectName ?? "—"}`}
              />
              <DetailValue
                label={t("permits.field.permitType")}
                value={viewing.permitTypeLabel ?? viewing.permitTypeCode}
              />
              <div>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t("permits.field.status")}
                </dt>
                <dd className="mt-1 flex flex-wrap items-center gap-1.5">
                  <PermitStatusBadge status={viewing.status} />
                  <RiskPills row={viewing} t={t} />
                </dd>
              </div>
              <DetailValue label={t("permits.field.agency")} value={viewing.issuingAgency} />
              <DetailValue label={t("permits.field.owner")} value={viewing.ownerName} />
              <DetailValue label={t("permits.field.approver")} value={viewing.approverName} />
              <DetailValue
                label={t("permits.field.returnCount")}
                value={String(viewing.returnCount)}
              />
              <DetailValue
                label={t("permits.field.progress")}
                value={`${viewing.progressPercent}% · ${viewing.workTaskStatus ?? "—"}`}
              />
              <DetailValue
                label={t("permits.field.targetDeadline")}
                value={formatDate(viewing.targetDeadline, lang)}
              />
              <DetailValue
                label={t("permits.field.submittedAt")}
                value={formatDate(viewing.submittedAt, lang)}
              />
              <DetailValue
                label={t("permits.field.issuedAt")}
                value={formatDate(viewing.issuedAt, lang)}
              />
              <DetailValue
                label={t("permits.field.expiresAt")}
                value={formatDate(viewing.expiresAt, lang)}
              />
              <DetailValue
                label={t("permits.field.updatedAt")}
                value={formatDate(viewing.updatedAt, lang)}
              />
              <div className="sm:col-span-2">
                <DetailValue label={t("permits.field.note")} value={viewing.note} />
              </div>
              {viewTask ? (
                <section
                  className="space-y-3 rounded-md border bg-background p-3 sm:col-span-2"
                  aria-label={t("workPackages.tasks.title")}
                >
                  <div className="flex flex-wrap items-center justify-between gap-2">
                    <div>
                      <h3 className="flex items-center gap-2 text-sm font-semibold">
                        <ListChecks className="h-4 w-4 text-muted-foreground" aria-hidden="true" />
                        {t("workPackages.tasks.title")}
                      </h3>
                      <p className="text-xs text-muted-foreground">
                        {viewTask.wbsCode} · {viewTask.title}
                      </p>
                    </div>
                    <Badge variant="outline">
                      {taskStatusLabel(t, viewTask.status)} · {viewTask.progressPercent}%
                    </Badge>
                  </div>
                  {viewTask.canUpdateProgress &&
                  ["Planned", "InProgress"].includes(viewTask.status) ? (
                    <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                      <div className="min-w-0 flex-1 space-y-1">
                        <Label htmlFor="permit-task-progress">
                          {t("workPackages.action.progress")}
                        </Label>
                        <Input
                          id="permit-task-progress"
                          type="number"
                          min={1}
                          max={99}
                          value={taskProgress}
                          onChange={(event) =>
                            setTaskProgress(
                              Math.max(1, Math.min(99, Number(event.target.value) || 1)),
                            )
                          }
                        />
                      </div>
                      <Button
                        variant="outline"
                        disabled={taskSaving}
                        onClick={() => void updateViewedTaskProgress(false)}
                      >
                        {t("workPackages.action.progress")}
                      </Button>
                      <Button
                        disabled={taskSaving || !viewingPermitReady}
                        title={!viewingPermitReady ? t("permits.next.completeBlocked") : undefined}
                        onClick={() => void updateViewedTaskProgress(true)}
                      >
                        {t("workPackages.action.completeTask")}
                      </Button>
                    </div>
                  ) : null}
                  {viewTask.canComplete &&
                  viewTask.hasSubtasks &&
                  ["Planned", "InProgress"].includes(viewTask.status) ? (
                    <Button
                      disabled={taskSaving || !viewingPermitReady}
                      title={!viewingPermitReady ? t("permits.next.completeBlocked") : undefined}
                      onClick={() => void updateViewedTaskProgress(true)}
                    >
                      {t("workPackages.action.completeTask")}
                    </Button>
                  ) : null}
                  {viewTask.canVerify && viewTask.status === "Completed" ? (
                    <div className="space-y-2 border-t pt-3">
                      <Label htmlFor="permit-task-reject-reason">
                        {t("workPackages.reject.reason")}
                      </Label>
                      <Textarea
                        id="permit-task-reject-reason"
                        maxLength={2000}
                        value={taskRejectReason}
                        onChange={(event) => setTaskRejectReason(event.target.value)}
                      />
                      <div className="flex flex-wrap justify-end gap-2">
                        <Button
                          variant="destructiveOutline"
                          disabled={taskSaving || !taskRejectReason.trim()}
                          onClick={() => void decideViewedTask(false)}
                        >
                          {t("common.reject")}
                        </Button>
                        <Button disabled={taskSaving} onClick={() => void decideViewedTask(true)}>
                          <CheckCircle2 className="mr-2 h-4 w-4" />
                          {t("workPackages.action.verify")}
                        </Button>
                      </div>
                    </div>
                  ) : null}
                </section>
              ) : null}
              {viewing.workPackageId ? (
                <div className="sm:col-span-2">
                  <Button asChild variant="outline" size="sm">
                    <Link to={`/admin/work-packages/${viewing.workPackageId}`}>
                      {t("permits.openWorkPackage")}
                    </Link>
                  </Button>
                </div>
              ) : null}
              <div className="space-y-2 sm:col-span-2">
                <PermitDocumentField
                  permitId={viewing.id}
                  label={t("permits.document.submittedPackage")}
                  icon={<FileUp className="h-4 w-4 text-muted-foreground" aria-hidden="true" />}
                  path={viewing.submittedFilePath}
                  uploadFile={(file) => uploadPermitFile(viewing.id, "SubmittedPackage", file)}
                  onUploaded={() => refreshPermitAfterUpload(viewing.id)}
                  disabled={!canManage}
                  testId="permit-detail-submitted-package-upload"
                  hideUpload={!canManage}
                />
                <PermitDocumentField
                  permitId={viewing.id}
                  label={t("permits.document.issuedPermit")}
                  icon={<BadgeCheck className="h-4 w-4 text-success-strong" aria-hidden="true" />}
                  path={viewing.issuedFilePath}
                  uploadFile={(file) => uploadPermitFile(viewing.id, "IssuedPermit", file)}
                  onUploaded={() => refreshPermitAfterUpload(viewing.id)}
                  disabled={!canManage}
                  testId="permit-detail-issued-file-upload"
                  hideUpload={!canManage}
                />
              </div>
              <div className="space-y-2 sm:col-span-2">
                <h3 className="flex items-center gap-2 text-sm font-semibold">
                  <History className="h-4 w-4 text-muted-foreground" aria-hidden="true" />
                  {t("permits.history")}
                </h3>
                {permitHistory.length === 0 ? (
                  <p className="text-sm text-muted-foreground">{t("permits.historyEmpty")}</p>
                ) : (
                  permitHistory.map((entry) => (
                    <div key={entry.id} className="rounded-md border p-2 text-xs">
                      <div className="flex flex-wrap justify-between gap-2">
                        <span className="font-medium">
                          {historyActionLabel(t, entry.action)}
                          {entry.fromStatus && entry.fromStatus !== entry.toStatus
                            ? ` · ${permitStatusLabel(t, entry.fromStatus)} → ${permitStatusLabel(t, entry.toStatus)}`
                            : ""}
                        </span>
                        <span className="text-muted-foreground">
                          {formatDate(entry.changedAt, lang)}
                        </span>
                      </div>
                      <p className="mt-1 text-muted-foreground">{entry.changedByName}</p>
                    </div>
                  ))
                )}
              </div>
            </dl>
          ) : null}
          <DialogFooter className="shrink-0 gap-2">
            <Button variant="outline" onClick={() => setViewing(null)}>
              {t("common.close")}
            </Button>
            {canManage && viewing ? (
              <Button
                onClick={() => {
                  const row = viewing;
                  setViewing(null);
                  openEdit(row);
                }}
              >
                <Pencil className="mr-1 h-4 w-4" />
                {t("common.edit")}
              </Button>
            ) : null}
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <AlertDialog
        open={pendingDelete !== null}
        onOpenChange={(open) => {
          if (!open && !deleting) setPendingDelete(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("permits.deleteTitle")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("permits.deleteDescription")
                .replace(
                  "{type}",
                  pendingDelete?.permitTypeLabel ?? pendingDelete?.permitTypeCode ?? "",
                )
                .replace("{project}", pendingDelete?.operationalProjectName ?? "")}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel disabled={deleting}>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              disabled={deleting}
              onClick={(event) => {
                event.preventDefault();
                void deletePermit();
              }}
              className="bg-destructive text-destructive-foreground hover:bg-destructive/90"
            >
              {deleting ? t("permits.deleting") : t("common.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
      {setupProjectId ? (
        <LegalActivationWizard
          operationalProjectId={setupProjectId}
          open
          onOpenChange={(next) => {
            if (!next) setSetupProjectId(null);
          }}
          onActivated={async () => {
            await fetchList();
          }}
        />
      ) : null}
    </AdminLayout>
  );
};

const DetailValue = ({ label, value }: { label: string; value?: string | null }) => (
  <div>
    <dt className="text-xs font-medium text-muted-foreground">{label}</dt>
    <dd className="mt-1 break-words text-sm font-medium">{value || "—"}</dd>
  </div>
);

const PermitDocumentField = ({
  permitId,
  label,
  icon,
  path,
  uploadFile,
  onUploaded,
  disabled,
  testId,
  hideUpload = false,
}: {
  permitId: number;
  label: string;
  icon: ReactNode;
  path?: string | null;
  uploadFile: (file: File) => Promise<string>;
  onUploaded: (paths: string[]) => void | Promise<void>;
  disabled: boolean;
  testId: string;
  hideUpload?: boolean;
}) => {
  const { t } = useI18n();
  const fileName = fileDisplayName(path);
  return (
    <div className="space-y-2 rounded-md border p-3">
      <div className="flex items-center justify-between gap-2">
        <span className="flex items-center gap-2 text-sm font-medium">
          {icon}
          {label}
        </span>
        {path ? (
          <AdminFilePreview
            url={path}
            fileName={fileName}
            fetchFile={
              isManagedDocumentPath(path, "/files/business-documents/permits")
                ? async () => (await adminApi.getPermitDocumentContent(permitId, path)).data
                : undefined
            }
          />
        ) : null}
      </div>
      <p className="break-words text-xs text-muted-foreground">
        {fileName ?? t("permits.document.none")}
      </p>
      {!hideUpload ? (
        <AdminDocumentUpload
          uploadFile={uploadFile}
          onUploaded={onUploaded}
          disabled={disabled}
          testId={testId}
        />
      ) : null}
    </div>
  );
};

const RiskPills = ({
  row,
  t,
}: {
  row: PermitChecklistItemResponse;
  t: (key: string) => string;
}) => {
  if (!row.isOverdue && !row.isDueSoon && !row.isExpiringSoon) return null;
  return (
    <div className="flex flex-wrap items-center gap-1">
      {row.isOverdue ? (
        <Badge
          variant="outline"
          className="gap-1 border-destructive/20 bg-destructive/10 text-destructive whitespace-nowrap"
        >
          <AlertTriangle className="h-3 w-3" aria-hidden="true" />
          {t("permits.risk.overduePill")}
        </Badge>
      ) : null}
      {row.isDueSoon ? (
        <Badge
          variant="outline"
          className="gap-1 border-warning/40 bg-warning-soft text-warning-strong whitespace-nowrap"
        >
          <Clock className="h-3 w-3" aria-hidden="true" />
          {t("permits.risk.dueSoonPill")}
        </Badge>
      ) : null}
      {row.isExpiringSoon ? (
        <Badge
          variant="outline"
          className="gap-1 border-warning/40 bg-warning-soft text-warning-strong whitespace-nowrap"
        >
          <Clock className="h-3 w-3" aria-hidden="true" />
          {t("permits.risk.expiringSoonPill")}
        </Badge>
      ) : null}
    </div>
  );
};

export default AdminPermits;
