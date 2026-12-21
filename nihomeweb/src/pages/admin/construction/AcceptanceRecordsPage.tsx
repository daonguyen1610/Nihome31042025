import { ConstructionProjectFilter } from "./ConstructionProjectFilter";
import { ConstructionProjectFilterContext } from "./constructionProjectFilterContext";
import { useUiError } from "@/hooks/useUiError";
import { useAppSelector } from "@/store";
import { getUiError } from "@/lib/apiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import ConstructionStatTile from "./ConstructionStatTile";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useContext, useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  CheckCircle2,
  ChevronDown,
  ClipboardCheck,
  ClipboardList,
  Eye,
  FileCheck,
  FileText,
  Pencil,
  Plus,
  RefreshCcw,
  Search,
  Trash2,
} from "lucide-react";
import { type DesignProjectScopeProps } from "./constructionScope";
import AdminDocumentUpload from "@/components/admin/AdminDocumentUpload";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { isManagedDocumentPath, resolveSafeLinkUrl } from "@/lib/url";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageLoading, PageError } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import { ConstructionStatusBadge } from "./constructionUi";
import { ACCEPTANCE_STATUS_TONE, OVERDUE_TONE } from "./constructionStatus";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { SearchableSelect } from "@/components/ui/searchable-select";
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
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import {
  adminApi,
  type AcceptanceRecordListParams,
  type AcceptanceRecordResponse,
  type AcceptanceStatus,
  type CreateAcceptanceRecordRequest,
  type ConstructionTaskResponse,
  type UpdateAcceptanceRecordRequest,
  type UserDirectoryItemResponse,
} from "@/services/adminApi";
import { personOption } from "@/lib/people";
import {
  formatDate as formatDateInZone,
  formatDateTime as formatDateTimeInZone,
  todayIsoDate,
} from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const ACCEPTANCE_STATUSES: AcceptanceStatus[] = [
  "Draft",
  "Submitted",
  "Approved",
  "Rejected",
  "Cancelled",
];

const OPEN_STATUSES = new Set<AcceptanceStatus>(["Draft", "Submitted", "Rejected"]);
// The server deletes only records never submitted or approved (CONSTRUCTION_RECORD_LOCKED).
const DELETABLE_STATUSES = new Set<AcceptanceStatus>(["Draft", "Rejected", "Cancelled"]);

const parseDocuments = (value: string | null | undefined): string[] => {
  if (!value) return [];
  try {
    const parsed: unknown = JSON.parse(value);
    return Array.isArray(parsed)
      ? parsed.filter((item): item is string => typeof item === "string")
      : [];
  } catch {
    return [];
  }
};

const documentPaths = (value?: string | null) =>
  (value ?? "")
    .split("\n")
    .map((path) => path.trim())
    .filter(Boolean);

const serializeDocuments = (paths: string[]) => JSON.stringify(paths);

interface StatTile {
  key: string;
  label: string;
  value: number;

  icon: typeof ClipboardCheck;
}

const formatDate = (iso: string | null | undefined) => {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return formatDateInZone(d);
};

const formatDateTime = (iso: string | null | undefined) => {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return formatDateTimeInZone(d);
};

export function AcceptanceRecordsPanel({
  designProjectId,
  designProjects = [],
  operationalProjectId = null,
  scope = "execute",
}: DesignProjectScopeProps) {
  const uiError = useUiError();
  const projectFilter = useContext(ConstructionProjectFilterContext);
  const { t } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.constructionAcceptanceManage);
  const canApprove = scope === "review" && has(ADMIN_PERMS.constructionAcceptanceApprove);
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);

  const [people, setPeople] = useState<UserDirectoryItemResponse[]>([]);
  const [tasks, setTasks] = useState<ConstructionTaskResponse[]>([]);
  const [taskSearch, setTaskSearch] = useState("");
  const taskTerm = useDebouncedValue(taskSearch);
  const [taskLabels, setTaskLabels] = useState<Record<string, string>>({});
  const [formProjectId, setFormProjectId] = useState<number | null>(null);
  const projectId = designProjectId ?? undefined;
  // Q-16: records belong to the Project; a source dossier is optional.
  const canCreate = operationalProjectId != null || projectId != null;
  const [createDossierId, setCreateDossierId] = useState<number | null>(null);
  const [taskFilter, setTaskFilter] = useState<{
    taskId: number;
    projectId?: number | null;
    designProjectId?: number;
  }>();
  const taskId =
    taskFilter?.projectId === operationalProjectId && taskFilter?.designProjectId === projectId
      ? taskFilter?.taskId
      : undefined;
  const [responsibleUserId, setResponsibleUserId] = useState<number | undefined>();
  const [acceptanceFrom, setAcceptanceFrom] = useState("");
  const [acceptanceTo, setAcceptanceTo] = useState("");
  const [status, setStatus] = useState<AcceptanceStatus | "">("");
  const [openOnly, setOpenOnly] = useState(false);
  const [overdueOnly, setOverdueOnly] = useState(false);
  const [search, setSearch] = useState("");
  const [showMoreFilters, setShowMoreFilters] = useState(false);
  const settledSearch = useDebouncedValue(search);
  const [sortBy, setSortBy] = useState<NonNullable<AcceptanceRecordListParams["sortBy"]>>("date");
  const [sortDirection, setSortDirection] = useState<"asc" | "desc">("desc");
  const [page, setPage] = useState(1);
  const [pageSize] = useState(20);
  const [rows, setRows] = useState<AcceptanceRecordResponse[]>([]);
  const deletableRows = rows.filter((r) => DELETABLE_STATUSES.has(r.status));
  const [total, setTotal] = useState(0);
  const [statusCounts, setStatusCounts] = useState<Partial<Record<AcceptanceStatus, number>>>({});
  const [overdueCount, setOverdueCount] = useState(0);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [selected, setSelected] = useState<Set<number>>(new Set());

  const [detail, setDetail] = useState<AcceptanceRecordResponse | null>(null);
  const [detailOpen, setDetailOpen] = useState(false);
  const [detailId, setDetailId] = useState<number | null>(null);
  const [detailLoading, setDetailLoading] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);
  const [formOpen, setFormOpen] = useState(false);
  const [editingId, setEditingId] = useState<number | null>(null);
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);

  const [pendingTransition, setPendingTransition] = useState<{
    id: number;
    title: string;
    next: AcceptanceStatus;
  } | null>(null);
  const [pendingDelete, setPendingDelete] = useState<AcceptanceRecordResponse | null>(null);
  const [pendingBulk, setPendingBulk] = useState(false);
  const [transitionNote, setTransitionNote] = useState("");

  const [form, setForm] = useState<{
    title: string;
    description: string;
    constructionTaskId: string;
    acceptanceDate: string;
    location: string;
    participants: string;
    findings: string;
    documents: string;
  }>({
    title: "",
    description: "",
    constructionTaskId: "",
    acceptanceDate: todayIsoDate(),
    location: "",
    participants: "",
    findings: "",
    documents: "",
  });

  useEffect(() => {
    let cancelled = false;
    void adminApi
      .getPeopleDirectory()
      .then(({ data }) => {
        if (!cancelled) setPeople((data.items ?? []).filter((person) => person.isActive));
      })
      .catch(() => {
        // The responsible filter stays empty; the list still loads.
      });
    return () => {
      cancelled = true;
    };
  }, []);

  const taskProjectId = formOpen ? (formProjectId ?? operationalProjectId) : operationalProjectId;
  useEffect(() => {
    let active = true;
    void adminApi
      .listConstructionTasks({
        operationalProjectId: taskProjectId ?? undefined,
        designProjectId: taskProjectId == null ? projectId : undefined,
        page: 1,
        pageSize: 20,
        search: taskTerm.trim() || undefined,
      })
      .then(({ data }) => {
        if (active) setTasks(data.items ?? []);
      })
      .catch(() => {
        if (active) setTasks([]);
      });
    return () => {
      active = false;
    };
  }, [taskProjectId, projectId, taskTerm]);

  function taskOptions(selected: string) {
    const options = tasks.map((task) => ({
      value: String(task.id),
      label: `${task.taskCode} — ${task.name}`,
    }));
    if (selected && taskLabels[selected] && !options.some(({ value }) => value === selected)) {
      options.unshift({ value: selected, label: taskLabels[selected] });
    }
    return options;
  }

  function rememberTask(value: string) {
    const task = tasks.find((item) => String(item.id) === value);
    if (task)
      setTaskLabels((current) => ({ ...current, [value]: `${task.taskCode} — ${task.name}` }));
  }

  // The server matches the creator, the submitter, the linked task owner and the Project PM.
  const responsibleOptions = useMemo(
    () => people.map((person) => personOption(person, t)),
    [people, t],
  );

  const startListRequest = useRequestGuard();
  const load = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: AcceptanceRecordListParams = {
        ...(operationalProjectId != null
          ? { operationalProjectId }
          : { designProjectId: projectId }),
        constructionTaskId: taskId,
        responsibleUserId,
        acceptanceFrom: acceptanceFrom || undefined,
        acceptanceTo: acceptanceTo || undefined,
        status: status || undefined,
        search: settledSearch.trim() || undefined,
        openOnly: openOnly || undefined,
        overdueOnly: overdueOnly || undefined,
        sortBy,
        sortDirection,
        page,
        pageSize,
      };
      const res = await adminApi.listAcceptanceRecords(params);
      if (!isCurrent()) return;
      setRows(res.data.items ?? []);
      setTotal(res.data.total ?? 0);
      setStatusCounts(res.data.statusCounts ?? {});
      setOverdueCount(res.data.overdueCount ?? 0);
      setSelected(new Set());
    } catch (e) {
      if (!isCurrent()) return;
      setError(uiError(e) || t("acceptance.error"));
    } finally {
      if (isCurrent()) setLoading(false);
    }
  }, [
    startListRequest,
    operationalProjectId,
    projectId,
    taskId,
    responsibleUserId,
    acceptanceFrom,
    acceptanceTo,
    status,
    settledSearch,
    openOnly,
    overdueOnly,
    sortBy,
    sortDirection,
    page,
    pageSize,
    uiError,
    t,
  ]);

  useEffect(() => {
    load();
  }, [load]);

  // Keep the detail sheet in sync when the row it points at is refreshed.
  useEffect(() => {
    if (!detail) return;
    const refreshed = rows.find((r) => r.id === detail.id);
    if (refreshed && refreshed !== detail) setDetail(refreshed);
  }, [rows, detail]);

  const openDetail = useCallback(
    async (id: number) => {
      setDetailOpen(true);
      setDetailId(id);
      setDetail(null);
      setDetailError(null);
      setDetailLoading(true);
      try {
        const response = await adminApi.getAcceptanceRecord(id);
        setDetail(response.data);
      } catch (error) {
        setDetailError(uiError(error) || t("acceptance.detail.error"));
      } finally {
        setDetailLoading(false);
      }
    },
    [t, uiError],
  );

  const openCreate = () => {
    setFormProjectId(null);
    setEditingId(null);
    setForm({
      title: "",
      description: "",
      constructionTaskId: "",
      acceptanceDate: todayIsoDate(),
      location: "",
      participants: "",
      findings: "",
      documents: "",
    });
    // With a Project in scope the source dossier starts empty; the user picks one on purpose.
    setCreateDossierId(operationalProjectId == null ? (projectId ?? null) : null);
    setFormError(null);
    setFormOpen(true);
  };

  const openEdit = (r: AcceptanceRecordResponse) => {
    setFormProjectId(r.operationalProjectId ?? null);
    if (r.constructionTaskId != null && r.constructionTaskName) {
      const id = r.constructionTaskId;
      const label = r.constructionTaskName;
      setTaskLabels((current) => ({ ...current, [id]: label }));
    }
    setEditingId(r.id);
    setForm({
      title: r.title,
      description: r.description ?? "",
      constructionTaskId: r.constructionTaskId != null ? String(r.constructionTaskId) : "",
      acceptanceDate: r.acceptanceDate,
      location: r.location ?? "",
      participants: r.participants ?? "",
      findings: r.findings ?? "",
      documents: parseDocuments(r.documents).join("\n"),
    });
    setFormError(null);
    setFormOpen(true);
  };

  const handleSave = async () => {
    setFormError(null);
    const title = form.title.trim();
    if (!title) {
      setFormError(t("acceptance.form.required.title"));
      return;
    }
    if (!editingId && operationalProjectId == null && createDossierId == null) {
      setFormError(t("acceptance.form.required.project"));
      return;
    }
    if (!form.acceptanceDate) {
      setFormError(t("acceptance.form.required.date"));
      return;
    }
    const documents = documentPaths(form.documents);
    const serializedDocuments = serializeDocuments(documents);
    if (
      documents.length > 20 ||
      documents.some((path) => path.length > 500 || !resolveSafeLinkUrl(path)) ||
      serializedDocuments.length > 4000
    ) {
      setFormError(t("acceptance.form.documentsInvalid"));
      return;
    }

    setSaving(true);
    try {
      const constructionTaskId = form.constructionTaskId ? Number(form.constructionTaskId) : null;
      const payload = {
        title,
        description: form.description.trim() || null,
        constructionTaskId,
        acceptanceDate: form.acceptanceDate,
        location: form.location.trim() || null,
        participants: form.participants.trim() || null,
        findings: form.findings.trim() || null,
        documents: serializedDocuments,
      };
      if (editingId) {
        await adminApi.updateAcceptanceRecord(editingId, payload as UpdateAcceptanceRecordRequest);
      } else {
        await adminApi.createAcceptanceRecord({
          ...payload,
          operationalProjectId,
          designProjectId: createDossierId,
        } as CreateAcceptanceRecordRequest);
      }
      toast({ title: t("acceptance.form.saved") });
      setFormOpen(false);
      await load();
    } catch (e) {
      setFormError(uiError(e) || t("acceptance.error"));
    } finally {
      setSaving(false);
    }
  };

  const runTransition = async (id: number, next: AcceptanceStatus, note: string) => {
    try {
      if (next === "Approved") {
        await adminApi.approveAcceptanceRecord(id, {
          status: "Approved",
          resolutionNote: note || null,
        });
      } else if (next === "Rejected") {
        await adminApi.rejectAcceptanceRecord(id, {
          status: "Rejected",
          resolutionNote: note || null,
        });
      } else {
        await adminApi.transitionAcceptanceStatus(id, {
          status: next,
          resolutionNote: note || null,
        });
      }
      toast({ title: t("acceptance.toast.transition.success") });
      await load();
    } catch (e) {
      toast({
        variant: "destructive",
        title: uiError(e) || t("acceptance.error"),
      });
    }
  };

  const confirmTransition = (r: AcceptanceRecordResponse, next: AcceptanceStatus) => {
    setTransitionNote("");
    setPendingTransition({ id: r.id, title: r.title, next });
  };

  const handleTransitionConfirm = async () => {
    if (!pendingTransition) return;
    const { id, next } = pendingTransition;
    setPendingTransition(null);
    await runTransition(id, next, transitionNote.trim());
  };

  const handleDelete = async () => {
    if (!pendingDelete) return;
    const id = pendingDelete.id;
    setPendingDelete(null);
    try {
      await adminApi.deleteAcceptanceRecord(id);
      toast({ title: t("acceptance.toast.deleted") });
      if (detail?.id === id) setDetail(null);
      if (detail?.id === id) setDetailOpen(false);
      await load();
    } catch (e) {
      toast({
        variant: "destructive",
        title: uiError(e) || t("acceptance.error"),
      });
    }
  };

  const handleBulkDelete = async () => {
    setPendingBulk(false);
    if (selected.size === 0) return;
    try {
      const res = await adminApi.bulkDeleteAcceptanceRecords({ ids: Array.from(selected) });
      const deletedCount = res.data.deletedIds?.length ?? 0;
      const skippedCount = res.data.skippedIds?.length ?? 0;
      toast({
        title: t("acceptance.toast.bulkDeleted").replace("{count}", groupNumber(deletedCount)),
        description:
          skippedCount > 0
            ? t("acceptance.toast.bulkSkipped").replace("{count}", groupNumber(skippedCount))
            : undefined,
      });
      await load();
    } catch (e) {
      toast({
        variant: "destructive",
        title: uiError(e) || t("acceptance.error"),
      });
    }
  };

  // Which workflow actions are available for a row given status + perms.
  const availableTransitions = (
    r: AcceptanceRecordResponse,
  ): Array<{
    next: AcceptanceStatus;
    label: string;
    testId: string;
    requiresPerm: boolean;
    blocked?: boolean;
  }> => {
    const out: Array<{
      next: AcceptanceStatus;
      label: string;
      testId: string;
      requiresPerm: boolean;
      blocked?: boolean;
    }> = [];
    const isOwnRecord =
      currentUserId != null &&
      (r.createdByUserId === currentUserId || r.submittedByUserId === currentUserId);
    switch (r.status) {
      case "Draft":
        if (canManage)
          out.push({
            next: "Submitted",
            label: t("acceptance.action.submit"),
            testId: "acceptance-submit",
            requiresPerm: true,
          });
        if (canManage)
          out.push({
            next: "Cancelled",
            label: t("acceptance.action.cancel"),
            testId: "acceptance-cancel",
            requiresPerm: true,
          });
        break;
      case "Submitted":
        // The author or submitter does not review their own record; the server refuses that too.
        if (canApprove)
          out.push({
            next: "Approved",
            label: t("acceptance.action.approve"),
            testId: "acceptance-approve",
            requiresPerm: true,
            blocked: isOwnRecord,
          });
        if (canApprove)
          out.push({
            next: "Rejected",
            label: t("acceptance.action.reject"),
            testId: "acceptance-reject",
            requiresPerm: true,
            blocked: isOwnRecord,
          });
        if (canManage)
          out.push({
            next: "Cancelled",
            label: t("acceptance.action.cancel"),
            testId: "acceptance-cancel",
            requiresPerm: true,
          });
        break;
      case "Rejected":
        if (canManage)
          out.push({
            next: "Draft",
            label: t("acceptance.action.revise"),
            testId: "acceptance-revise",
            requiresPerm: true,
          });
        if (canManage)
          out.push({
            next: "Cancelled",
            label: t("acceptance.action.cancel"),
            testId: "acceptance-cancel",
            requiresPerm: true,
          });
        break;
      case "Approved":
        if (canManage)
          out.push({
            next: "Cancelled",
            label: t("acceptance.action.cancel"),
            testId: "acceptance-cancel",
            requiresPerm: true,
          });
        break;
      case "Cancelled":
        break;
    }
    return out;
  };

  const stats: StatTile[] = [
    {
      key: "total",
      label: t("acceptance.stats.total"),
      value: total,

      icon: ClipboardList,
    },
    {
      key: "open",
      label: t("acceptance.stats.open"),
      value:
        (statusCounts.Draft ?? 0) + (statusCounts.Submitted ?? 0) + (statusCounts.Rejected ?? 0),

      icon: ClipboardCheck,
    },
    {
      key: "submitted",
      label: t("acceptance.stats.submitted"),
      value: statusCounts.Submitted ?? 0,

      icon: FileCheck,
    },
    {
      key: "overdue",
      label: t("acceptance.stats.overdue"),
      value: overdueCount,

      icon: AlertTriangle,
    },
  ];

  const hasActiveFilters = Boolean(
    projectFilter?.projectId ||
    taskId ||
    responsibleUserId ||
    acceptanceFrom ||
    acceptanceTo ||
    status ||
    search.trim() ||
    openOnly ||
    overdueOnly,
  );

  const clearFilters = () => {
    if (projectFilter?.projectId != null) projectFilter.select("all");
    setTaskFilter(undefined);
    setTaskSearch("");
    setResponsibleUserId(undefined);
    setAcceptanceFrom("");
    setAcceptanceTo("");
    setStatus("");
    setSearch("");
    setOpenOnly(false);
    setOverdueOnly(false);
    setPage(1);
  };

  const rowClickable = useCallback(
    (r: AcceptanceRecordResponse) => ({
      role: "button" as const,
      tabIndex: 0,
      onClick: () => void openDetail(r.id),
      onKeyDown: (e: React.KeyboardEvent) => {
        if (e.key === "Enter" || e.key === " ") {
          e.preventDefault();
          void openDetail(r.id);
        }
      },
    }),
    [openDetail],
  );

  return (
    <>
      <div className="space-y-6" data-testid="acceptance-page">
        <header className="flex justify-end">
          <div className="flex items-center gap-2">
            <Button variant="outline" size="sm" onClick={load} disabled={loading}>
              <RefreshCcw className="mr-2 h-4 w-4" />
              {t("common.refresh")}
            </Button>
            {canManage && (
              <Button
                size="sm"
                onClick={openCreate}
                data-testid="acceptance-new"
                disabled={!canCreate}
              >
                <Plus className="mr-2 h-4 w-4" />
                {t("acceptance.action.new")}
              </Button>
            )}
          </div>
        </header>

        <div className="grid grid-cols-2 gap-3 md:grid-cols-4">
          {stats.map((s) => {
            const Icon = s.icon;
            return (
              <ConstructionStatTile
                key={s.key}
                label={s.label}
                value={s.value}
                icon={<Icon />}
                testId={`acceptance-stat-${s.key}`}
              />
            );
          })}
        </div>

        <div className="erp-surface rounded-xl border bg-card p-3.5 md:p-4">
          <div className="grid grid-cols-1 gap-3 md:grid-cols-4 [&>div]:min-w-0">
            <FieldScope>
              <Label>{t("acceptance.field.task")}</Label>
              <SearchableSelect
                options={[
                  { value: "", label: t("acceptance.filter.task.all") },
                  ...taskOptions(taskId == null ? "" : String(taskId)),
                ]}
                value={taskId != null ? String(taskId) : ""}
                searchValue={taskSearch}
                onSearchValueChange={setTaskSearch}
                shouldFilter={false}
                onChange={(value) => {
                  rememberTask(value);
                  setTaskFilter(
                    value
                      ? {
                          taskId: Number(value),
                          projectId: operationalProjectId,
                          designProjectId: projectId,
                        }
                      : undefined,
                  );
                  setPage(1);
                }}
                placeholder={t("acceptance.filter.task.all")}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("acceptance.filter.responsible")}</Label>
              <SearchableSelect
                options={[
                  { value: "", label: t("acceptance.filter.responsible.all") },
                  ...responsibleOptions,
                ]}
                value={responsibleUserId != null ? String(responsibleUserId) : ""}
                onChange={(value) => {
                  setResponsibleUserId(value ? Number(value) : undefined);
                  setPage(1);
                }}
                placeholder={t("acceptance.filter.responsible.all")}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("acceptance.field.status")}</Label>
              <Select
                value={status || "__all__"}
                onValueChange={(v) => {
                  setStatus(v === "__all__" ? "" : (v as AcceptanceStatus));
                  setPage(1);
                }}
              >
                <SelectTrigger data-testid="acceptance-filter-status">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all__">{t("acceptance.filter.status.all")}</SelectItem>
                  {ACCEPTANCE_STATUSES.map((s) => (
                    <SelectItem key={s} value={s}>
                      {t(`acceptance.status.${s.toLowerCase()}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <ConstructionProjectFilter
              onChange={() => {
                setTaskFilter(undefined);
                setTaskSearch("");
                setPage(1);
              }}
            />
            <FieldScope>
              <Label>{t("acceptance.filter.search")}</Label>
              <div className="relative">
                <Search className="pointer-events-none absolute left-2 top-2.5 h-4 w-4 text-muted-foreground" />
                <Input
                  value={search}
                  onChange={(e) => {
                    setSearch(e.target.value);
                    setPage(1);
                  }}
                  placeholder={t("acceptance.filter.search")}
                  className="pl-8"
                  data-testid="acceptance-search"
                />
              </div>
            </FieldScope>
          </div>
          <div className="mt-3 flex justify-end">
            <Button
              type="button"
              variant="ghost"
              onClick={() => setShowMoreFilters((value) => !value)}
              aria-expanded={showMoreFilters}
            >
              {t(
                showMoreFilters
                  ? "construction.common.fewerFilters"
                  : "construction.common.moreFilters",
              )}
              <ChevronDown
                className={cn("ml-2 h-4 w-4 transition-transform", showMoreFilters && "rotate-180")}
              />
            </Button>
          </div>
          {showMoreFilters && (
            <div className="mt-3 grid grid-cols-1 gap-3 md:grid-cols-4 [&>div]:min-w-0">
              <div className="flex items-end gap-4">
                <label className="flex items-center gap-2 text-sm">
                  <Checkbox
                    checked={openOnly}
                    onCheckedChange={(v) => {
                      setOpenOnly(!!v);
                      setPage(1);
                    }}
                  />
                  {t("acceptance.filter.openOnly")}
                </label>
                <label className="flex items-center gap-2 text-sm">
                  <Checkbox
                    checked={overdueOnly}
                    onCheckedChange={(v) => {
                      setOverdueOnly(!!v);
                      setPage(1);
                    }}
                  />
                  {t("acceptance.filter.overdueOnly")}
                </label>
              </div>
              <FieldScope>
                <Label>{t("acceptance.filter.from")}</Label>
                <Input
                  type="date"
                  value={acceptanceFrom}
                  onChange={(event) => {
                    setAcceptanceFrom(event.target.value);
                    setPage(1);
                  }}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("acceptance.filter.to")}</Label>
                <Input
                  type="date"
                  value={acceptanceTo}
                  onChange={(event) => {
                    setAcceptanceTo(event.target.value);
                    setPage(1);
                  }}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("acceptance.filter.sort")}</Label>
                <Select value={sortBy} onValueChange={(value) => setSortBy(value as typeof sortBy)}>
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="date">{t("acceptance.field.date")}</SelectItem>
                    <SelectItem value="code">{t("acceptance.field.code")}</SelectItem>
                    <SelectItem value="title">{t("acceptance.field.title")}</SelectItem>
                    <SelectItem value="project">{t("acceptance.field.project")}</SelectItem>
                    <SelectItem value="status">{t("acceptance.field.status")}</SelectItem>
                    <SelectItem value="updatedAt">{t("acceptance.field.updatedAt")}</SelectItem>
                  </SelectContent>
                </Select>
              </FieldScope>
              <FieldScope>
                <Label>{t("acceptance.filter.direction")}</Label>
                <Select
                  value={sortDirection}
                  onValueChange={(value) => setSortDirection(value as "asc" | "desc")}
                >
                  <SelectTrigger>
                    <SelectValue />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="asc">{t("acceptance.filter.asc")}</SelectItem>
                    <SelectItem value="desc">{t("acceptance.filter.desc")}</SelectItem>
                  </SelectContent>
                </Select>
              </FieldScope>
            </div>
          )}
        </div>

        {canManage && selected.size > 0 && (
          <div className="flex items-center justify-between rounded-lg border bg-muted/40 px-4 py-2">
            <span className="text-sm">
              {groupNumber(selected.size)} / {groupNumber(deletableRows.length)}
            </span>
            <Button
              variant="destructiveOutline"
              size="sm"
              onClick={() => setPendingBulk(true)}
              data-testid="acceptance-bulk-delete"
            >
              <Trash2 className="mr-2 h-4 w-4" />
              {t("acceptance.action.bulkDelete").replace("{count}", groupNumber(selected.size))}
            </Button>
          </div>
        )}

        {loading ? (
          <PageLoading label={t("acceptance.loading")} />
        ) : error ? (
          <PageError message={error} onRetry={load} />
        ) : rows.length === 0 ? (
          <PageEmpty
            message={t(hasActiveFilters ? "acceptance.noResults" : "acceptance.empty")}
            action={
              hasActiveFilters ? (
                <Button variant="outline" size="sm" onClick={clearFilters}>
                  {t("common.reset")}
                </Button>
              ) : (
                canManage && (
                  <Button
                    size="sm"
                    onClick={openCreate}
                    disabled={!canCreate}
                    data-testid="acceptance-empty-new"
                  >
                    <Plus className="mr-2 h-4 w-4" />
                    {t("acceptance.action.new")}
                  </Button>
                )
              )
            }
          />
        ) : (
          <>
            {/* Desktop table */}
            <div className="erp-surface hidden overflow-hidden rounded-xl border bg-card md:block">
              <table className="w-full text-sm">
                <thead className="bg-workspace/90 text-left text-[11px] font-semibold text-muted-foreground">
                  <tr>
                    {canManage && (
                      <th className="w-10 px-3 py-3">
                        <Checkbox
                          checked={
                            selected.size === deletableRows.length && deletableRows.length > 0
                          }
                          onCheckedChange={(v) => {
                            if (v) setSelected(new Set(deletableRows.map((r) => r.id)));
                            else setSelected(new Set());
                          }}
                          aria-label={t("acceptance.action.selectAll")}
                        />
                      </th>
                    )}
                    <th className="px-3 py-3">{t("acceptance.field.code")}</th>
                    <th className="px-3 py-3">{t("acceptance.field.title")}</th>
                    <th className="px-3 py-3">{t("construction.common.designProject")}</th>
                    <th className="px-3 py-3">{t("acceptance.field.date")}</th>
                    <th className="px-3 py-3">{t("acceptance.field.status")}</th>
                    <th className="px-3 py-3 text-right">{t("common.actions")}</th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border/70">
                  {rows.map((r) => (
                    <tr
                      key={r.id}
                      className="group cursor-pointer transition-colors hover:bg-info-soft"
                      data-testid={`acceptance-row-${r.id}`}
                      {...rowClickable(r)}
                    >
                      {canManage && (
                        <td className="px-3 py-3" onClick={(e) => e.stopPropagation()}>
                          <Checkbox
                            // Selection only feeds bulk delete, so locked rows keep an empty slot.
                            className={DELETABLE_STATUSES.has(r.status) ? undefined : "invisible"}
                            checked={selected.has(r.id)}
                            onCheckedChange={(v) => {
                              const s = new Set(selected);
                              if (v) s.add(r.id);
                              else s.delete(r.id);
                              setSelected(s);
                            }}
                            aria-label={`${t("common.selectItem")} · ${r.acceptanceCode}`}
                          />
                        </td>
                      )}
                      <td className="whitespace-nowrap px-3 py-3">
                        <span className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-[11px] font-semibold text-warning-strong">
                          {r.acceptanceCode}
                        </span>
                      </td>
                      <td className="px-3 py-3">
                        <div className="font-semibold text-foreground">{r.title}</div>
                        {r.location && (
                          <div className="mt-0.5 text-xs text-muted-foreground">{r.location}</div>
                        )}
                      </td>
                      <td className="px-3 py-3 text-xs text-muted-foreground">
                        {r.designProjectName || t("construction.common.noSourceDossier")}
                      </td>
                      <td className="whitespace-nowrap px-3 py-3 font-mono text-xs tabular-nums">
                        {formatDate(r.acceptanceDate)}
                      </td>
                      <td className="px-3 py-3">
                        <div className="flex flex-wrap items-center gap-1">
                          <ConstructionStatusBadge tone={ACCEPTANCE_STATUS_TONE[r.status]}>
                            {t(`acceptance.status.${r.status.toLowerCase()}`)}
                          </ConstructionStatusBadge>
                          {r.isOverdue && (
                            <ConstructionStatusBadge tone={OVERDUE_TONE}>
                              {t("acceptance.stats.overdue")}
                            </ConstructionStatusBadge>
                          )}
                        </div>
                      </td>
                      <td className="px-3 py-3 text-right" onClick={(e) => e.stopPropagation()}>
                        <div className="row-actions-reveal flex justify-end gap-1">
                          <Button
                            variant="ghost"
                            size="icon"
                            title={t("common.view")}
                            aria-label={t("common.view")}
                            onClick={() => void openDetail(r.id)}
                            data-testid={`acceptance-row-view-${r.id}`}
                          >
                            <Eye className="h-4 w-4" />
                          </Button>
                          {canManage && (
                            <>
                              <Button
                                variant="ghost"
                                size="icon"
                                title={t("common.edit")}
                                aria-label={t("common.edit")}
                                disabled={!OPEN_STATUSES.has(r.status)}
                                onClick={() => openEdit(r)}
                                data-testid={`acceptance-row-edit-${r.id}`}
                              >
                                <Pencil className="h-4 w-4" />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                title={t("common.delete")}
                                aria-label={t("common.delete")}
                                // Locked rows keep the slot so the action column stays aligned.
                                className={
                                  DELETABLE_STATUSES.has(r.status) ? undefined : "invisible"
                                }
                                onClick={() => setPendingDelete(r)}
                                data-testid={`acceptance-row-delete-${r.id}`}
                              >
                                <Trash2 className="h-4 w-4 text-destructive" />
                              </Button>
                            </>
                          )}
                        </div>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>

            {/* Mobile cards */}
            <div className="grid grid-cols-1 gap-3 md:hidden">
              {rows.map((r) => (
                <article
                  key={r.id}
                  className="rounded-lg border bg-card p-3"
                  data-testid={`acceptance-card-${r.id}`}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <div className="font-mono text-xs text-muted-foreground">
                        {r.acceptanceCode}
                      </div>
                      <div className="truncate font-medium">{r.title}</div>
                      <div className="mt-1 text-xs text-muted-foreground">
                        {r.designProjectName || t("construction.common.noSourceDossier")}
                      </div>
                    </div>
                    <div className="flex flex-col items-end gap-1">
                      <ConstructionStatusBadge tone={ACCEPTANCE_STATUS_TONE[r.status]}>
                        {t(`acceptance.status.${r.status.toLowerCase()}`)}
                      </ConstructionStatusBadge>
                      {r.isOverdue && (
                        <ConstructionStatusBadge tone={OVERDUE_TONE}>
                          {t("acceptance.stats.overdue")}
                        </ConstructionStatusBadge>
                      )}
                    </div>
                  </div>
                  <div className="mt-2 text-xs text-muted-foreground">
                    {formatDate(r.acceptanceDate)}
                  </div>
                  <div className="mt-3 flex flex-wrap justify-end gap-1 border-t pt-2">
                    <Button
                      variant="ghost"
                      size="sm"
                      onClick={() => void openDetail(r.id)}
                      data-testid={`acceptance-card-view-${r.id}`}
                    >
                      <Eye className="mr-1 h-4 w-4" />
                      {t("common.view")}
                    </Button>
                    {canManage && (
                      <>
                        <Button
                          variant="ghost"
                          size="sm"
                          disabled={!OPEN_STATUSES.has(r.status)}
                          onClick={() => openEdit(r)}
                          data-testid={`acceptance-card-edit-${r.id}`}
                        >
                          <Pencil className="mr-1 h-4 w-4" />
                          {t("common.edit")}
                        </Button>
                        {DELETABLE_STATUSES.has(r.status) && (
                          <Button
                            variant="ghost"
                            size="sm"
                            className="text-destructive hover:text-destructive"
                            onClick={() => setPendingDelete(r)}
                            data-testid={`acceptance-card-delete-${r.id}`}
                          >
                            <Trash2 className="mr-1 h-4 w-4" />
                            {t("common.delete")}
                          </Button>
                        )}
                      </>
                    )}
                  </div>
                </article>
              ))}
            </div>

            <ListPagination
              page={page}
              pageSize={pageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          </>
        )}
      </div>

      {/* Detail sheet */}
      <Sheet
        open={detailOpen}
        onOpenChange={(open) => {
          setDetailOpen(open);
          if (!open) {
            setDetail(null);
            setDetailError(null);
          }
        }}
      >
        <SheetContent className="w-full overflow-y-auto sm:max-w-lg">
          {detailLoading && <PageLoading label={t("acceptance.detail.loading")} />}
          {!detailLoading && detailError && (
            <PageError
              message={detailError}
              onRetry={() => detailId && void openDetail(detailId)}
            />
          )}
          {detail && (
            <>
              <SheetHeader>
                <SheetTitle className="text-lg">
                  <span className="mr-2 font-mono text-xs text-muted-foreground">
                    {detail.acceptanceCode}
                  </span>
                  {detail.title}
                </SheetTitle>
                <SheetDescription>
                  {detail.operationalProjectName ?? detail.designProjectName}
                </SheetDescription>
              </SheetHeader>
              <div className="mt-4 space-y-4 text-sm">
                <div className="flex flex-wrap gap-2">
                  <ConstructionStatusBadge tone={ACCEPTANCE_STATUS_TONE[detail.status]}>
                    {t(`acceptance.status.${detail.status.toLowerCase()}`)}
                  </ConstructionStatusBadge>
                  {detail.isOverdue && (
                    <ConstructionStatusBadge tone={OVERDUE_TONE}>
                      {t("acceptance.stats.overdue")}
                    </ConstructionStatusBadge>
                  )}
                  {detail.revisionCount > 0 && (
                    <Badge variant="outline">
                      {t("acceptance.field.revisionCount")}: {groupNumber(detail.revisionCount)}
                    </Badge>
                  )}
                </div>

                <dl className="grid grid-cols-2 gap-2 text-xs">
                  <dt className="text-muted-foreground">{t("acceptance.field.date")}</dt>
                  <dd>{formatDate(detail.acceptanceDate)}</dd>
                  <dt className="text-muted-foreground">{t("acceptance.field.task")}</dt>
                  <dd>{detail.constructionTaskName ?? "—"}</dd>
                  <dt className="text-muted-foreground">{t("acceptance.field.location")}</dt>
                  <dd>{detail.location ?? "—"}</dd>
                  <dt className="text-muted-foreground">{t("acceptance.field.participants")}</dt>
                  <dd className="whitespace-pre-wrap">{detail.participants ?? "—"}</dd>
                  <dt className="text-muted-foreground">{t("acceptance.field.findings")}</dt>
                  <dd className="whitespace-pre-wrap">{detail.findings ?? "—"}</dd>
                  {detail.description && (
                    <>
                      <dt className="text-muted-foreground">{t("acceptance.field.description")}</dt>
                      <dd className="whitespace-pre-wrap">{detail.description}</dd>
                    </>
                  )}
                  {detail.resolutionNote && (
                    <>
                      <dt className="text-muted-foreground">
                        {t("acceptance.field.resolutionNote")}
                      </dt>
                      <dd className="whitespace-pre-wrap">{detail.resolutionNote}</dd>
                    </>
                  )}
                  {detail.submittedAt && (
                    <>
                      <dt className="text-muted-foreground">{t("acceptance.field.submittedBy")}</dt>
                      <dd>
                        {detail.submittedByName ?? "—"} · {formatDateTime(detail.submittedAt)}
                      </dd>
                    </>
                  )}
                  {detail.approvedAt && (
                    <>
                      <dt className="text-muted-foreground">{t("acceptance.field.approvedBy")}</dt>
                      <dd>
                        {detail.approvedByName ?? "—"} · {formatDateTime(detail.approvedAt)}
                      </dd>
                    </>
                  )}
                  {detail.rejectedAt && (
                    <>
                      <dt className="text-muted-foreground">{t("acceptance.field.rejectedBy")}</dt>
                      <dd>
                        {detail.rejectedByName ?? "—"} · {formatDateTime(detail.rejectedAt)}
                      </dd>
                    </>
                  )}
                </dl>

                <div className="border-t pt-3">
                  <h3 className="mb-2 flex items-center gap-2 font-medium">
                    <FileText className="h-4 w-4" />
                    {t("acceptance.field.documents")}
                  </h3>
                  {parseDocuments(detail.documents).length === 0 ? (
                    <p className="text-xs text-muted-foreground">
                      {t("acceptance.documents.empty")}
                    </p>
                  ) : (
                    <ul className="space-y-2">
                      {parseDocuments(detail.documents).map((path, index) => {
                        const label = path.split("/").pop() || path;
                        return (
                          <li
                            key={path}
                            className="flex flex-wrap items-center gap-2 rounded-md border px-2 py-1.5"
                          >
                            <FileText className="h-3.5 w-3.5 shrink-0 text-muted-foreground" />
                            <span className="min-w-0 flex-1 break-all text-sm">{label}</span>
                            <AdminFilePreview
                              url={path}
                              fileName={label}
                              fetchFile={
                                isManagedDocumentPath(path, "/files/business-documents/acceptance")
                                  ? async () =>
                                      (await adminApi.getAcceptanceDocumentContent(detail.id, path))
                                        .data
                                  : undefined
                              }
                              testId={`acceptance-document-preview-${index}`}
                            />
                            <OwnedFileDriveActions
                              projectId={detail.operationalProjectId}
                              entityType="AcceptanceRecord"
                              recordId={detail.id}
                              path={path}
                              fileName={label}
                            />
                          </li>
                        );
                      })}
                    </ul>
                  )}
                </div>

                {(canManage || canApprove) && detail.status !== "Cancelled" && (
                  <div className="flex flex-wrap gap-2 border-t pt-3">
                    {canManage && !OPEN_STATUSES.has(detail.status) ? null : canManage &&
                      detail.status !== "Approved" ? (
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => openEdit(detail)}
                        data-testid="acceptance-edit"
                      >
                        {t("acceptance.action.edit")}
                      </Button>
                    ) : null}
                    {availableTransitions(detail).map((tr) => (
                      <Button
                        key={tr.next}
                        variant={tr.next === "Approved" ? "default" : "outline"}
                        size="sm"
                        disabled={tr.blocked}
                        onClick={() => confirmTransition(detail, tr.next)}
                        data-testid={tr.testId}
                      >
                        {tr.next === "Approved" && <CheckCircle2 className="mr-2 h-4 w-4" />}
                        {tr.label}
                      </Button>
                    ))}
                    {availableTransitions(detail).some((tr) => tr.blocked) && (
                      <BlockedNote reason="ownRecord" />
                    )}
                    {canManage && DELETABLE_STATUSES.has(detail.status) && (
                      <Button
                        variant="ghost"
                        size="sm"
                        className="text-destructive"
                        onClick={() => setPendingDelete(detail)}
                        data-testid="acceptance-delete"
                      >
                        <Trash2 className="mr-2 h-4 w-4" />
                        {t("acceptance.action.delete")}
                      </Button>
                    )}
                    {canManage && !DELETABLE_STATUSES.has(detail.status) && (
                      <p className="basis-full text-xs text-muted-foreground">
                        {t("construction.error.recordLocked")}
                      </p>
                    )}
                  </div>
                )}
              </div>
            </>
          )}
        </SheetContent>
      </Sheet>

      {/* Create / edit dialog */}
      <Dialog open={formOpen} onOpenChange={setFormOpen}>
        <DialogContent className="max-h-[90vh] max-w-lg overflow-y-auto">
          <DialogHeader>
            <DialogTitle>
              {editingId ? t("acceptance.form.editTitle") : t("acceptance.form.newTitle")}
            </DialogTitle>
            <DialogDescription>
              {editingId
                ? rows.find((r) => r.id === editingId)?.operationalProjectName
                : designProjects.find((p) => p.id === createDossierId)?.name}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-3">
            {!editingId && designProjects.length > 0 && (
              <FieldScope>
                <Label>{t("construction.common.sourceDossier")}</Label>
                <SearchableSelect
                  value={createDossierId == null ? "" : String(createDossierId)}
                  onChange={(v) => setCreateDossierId(v ? Number(v) : null)}
                  options={[
                    { value: "", label: t("construction.common.noSourceDossier") },
                    ...designProjects.map((p) => ({
                      value: String(p.id),
                      label: `${p.projectCode} — ${p.name}`,
                    })),
                  ]}
                  placeholder={t("construction.common.noSourceDossier")}
                />
              </FieldScope>
            )}
            <FieldScope>
              <Label>{t("acceptance.field.title")}</Label>
              <Input
                value={form.title}
                onChange={(e) => setForm({ ...form, title: e.target.value })}
                data-testid="acceptance-form-title"
              />
            </FieldScope>
            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
              <FieldScope>
                <Label>{t("acceptance.field.date")}</Label>
                <Input
                  type="date"
                  value={form.acceptanceDate}
                  onChange={(e) => setForm({ ...form, acceptanceDate: e.target.value })}
                  data-testid="acceptance-form-date"
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("acceptance.field.location")}</Label>
                <Input
                  value={form.location}
                  onChange={(e) => setForm({ ...form, location: e.target.value })}
                />
              </FieldScope>
            </div>
            <FieldScope data-testid="acceptance-form-task">
              <Label>{t("acceptance.field.task")}</Label>
              <SearchableSelect
                options={[
                  { value: "", label: t("acceptance.filter.task.none") },
                  ...taskOptions(form.constructionTaskId),
                ]}
                value={form.constructionTaskId}
                searchValue={taskSearch}
                onSearchValueChange={setTaskSearch}
                shouldFilter={false}
                onChange={(value) => {
                  rememberTask(value);
                  setForm({ ...form, constructionTaskId: value });
                }}
                placeholder={t("acceptance.filter.task.none")}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("acceptance.field.participants")}</Label>
              <Input
                value={form.participants}
                onChange={(e) => setForm({ ...form, participants: e.target.value })}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("acceptance.field.findings")}</Label>
              <Textarea
                rows={3}
                value={form.findings}
                onChange={(e) => setForm({ ...form, findings: e.target.value })}
              />
            </FieldScope>
            <FieldScope>
              <Label>{t("acceptance.field.description")}</Label>
              <Textarea
                rows={2}
                value={form.description}
                onChange={(e) => setForm({ ...form, description: e.target.value })}
              />
            </FieldScope>
            <div>
              <Label htmlFor="acceptance-form-documents">{t("acceptance.field.documents")}</Label>
              <AdminDocumentUpload
                multiple
                maxFiles={Math.max(0, 20 - documentPaths(form.documents).length)}
                uploadFile={async (file) =>
                  (await adminApi.uploadAcceptanceDocument(file)).data.path
                }
                onUploaded={(paths) =>
                  setForm((current) => ({
                    ...current,
                    documents: [...documentPaths(current.documents), ...paths].join("\n"),
                  }))
                }
                disabled={saving}
                testId="acceptance-document-upload"
              />
              <Textarea
                id="acceptance-form-documents"
                rows={3}
                value={form.documents}
                placeholder={t("acceptance.form.documentsPlaceholder")}
                onChange={(event) => setForm({ ...form, documents: event.target.value })}
                aria-describedby="acceptance-form-documents-help"
                data-testid="acceptance-form-documents"
              />
              <p id="acceptance-form-documents-help" className="mt-1 text-xs text-muted-foreground">
                {t("acceptance.form.documentsHelp")}
              </p>
              {documentPaths(form.documents).length > 0 && (
                <div className="mt-2 flex flex-wrap gap-2">
                  {documentPaths(form.documents)
                    .filter(
                      (path) =>
                        !isManagedDocumentPath(path, "/files/business-documents/acceptance") ||
                        parseDocuments(
                          rows.find((row) => row.id === editingId)?.documents,
                        ).includes(path),
                    )
                    .map((path) => (
                      <AdminFilePreview
                        key={path}
                        url={path}
                        fileName={path.split("/").pop() || path}
                        showLabel
                        label={path.split("/").pop() || t("common.previewFile")}
                        testId={`acceptance-form-document-preview-${path.split("/").pop()}`}
                        fetchFile={
                          isManagedDocumentPath(path, "/files/business-documents/acceptance")
                            ? async () =>
                                (await adminApi.getAcceptanceDocumentContent(editingId!, path)).data
                            : undefined
                        }
                      />
                    ))}
                </div>
              )}
            </div>
            {formError && (
              <div role="alert" className="text-sm text-destructive">
                {formError}
              </div>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" onClick={() => setFormOpen(false)}>
              {t("acceptance.action.close")}
            </Button>
            <Button onClick={handleSave} disabled={saving} data-testid="acceptance-form-save">
              {saving ? t("acceptance.form.saving") : t("acceptance.form.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      {/* Confirm transition */}
      <AlertDialog
        open={!!pendingTransition}
        onOpenChange={(o) => !o && setPendingTransition(null)}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("acceptance.confirm.transition.title")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("acceptance.confirm.transition.body")
                .replace("{title}", pendingTransition?.title ?? "")
                .replace(
                  "{status}",
                  pendingTransition
                    ? t(`acceptance.status.${pendingTransition.next.toLowerCase()}`)
                    : "",
                )}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <div>
            <Textarea
              aria-label={t("a11yUi.reason")}
              rows={2}
              placeholder={t("acceptance.confirm.reasonPlaceholder")}
              value={transitionNote}
              onChange={(e) => setTransitionNote(e.target.value)}
              data-testid="acceptance-transition-note"
            />
          </div>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("acceptance.action.close")}</AlertDialogCancel>
            <AlertDialogAction
              onClick={handleTransitionConfirm}
              data-testid="acceptance-action-confirm"
            >
              {t("acceptance.form.save")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      {/* Confirm delete */}
      <AlertDialog open={!!pendingDelete} onOpenChange={(o) => !o && setPendingDelete(null)}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("acceptance.confirm.delete.title")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("acceptance.confirm.delete.body").replace("{title}", pendingDelete?.title ?? "")}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("acceptance.action.close")}</AlertDialogCancel>
            <AlertDialogAction onClick={handleDelete} data-testid="acceptance-delete-confirm">
              {t("acceptance.action.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>

      {/* Confirm bulk */}
      <AlertDialog open={pendingBulk} onOpenChange={setPendingBulk}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>
              {t("acceptance.confirm.bulkDelete.title").replace(
                "{count}",
                groupNumber(selected.size),
              )}
            </AlertDialogTitle>
            <AlertDialogDescription>
              {t("acceptance.confirm.bulkDelete.body").replace(
                "{titles}",
                rows
                  .filter((r) => selected.has(r.id))
                  .slice(0, 3)
                  .map((r) => `${r.acceptanceCode} — ${r.title}`)
                  .join(", ") +
                  (selected.size > 3 ? ` … (+${groupNumber(selected.size - 3)})` : ""),
              )}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("acceptance.action.close")}</AlertDialogCancel>
            <AlertDialogAction onClick={handleBulkDelete} data-testid="acceptance-bulk-confirm">
              {t("acceptance.action.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}
