import { SiteDiaryPhotos } from "./SiteDiaryPhotos";
import { SiteDiaryReportPanel } from "./SiteDiaryReportPanel";
import { ConstructionProjectFilter } from "./ConstructionProjectFilter";
import { ConstructionProjectFilterContext } from "./constructionProjectFilterContext";
import { useUiError } from "@/hooks/useUiError";
import { useAppSelector } from "@/store";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { ConstructionDeletionControl } from "./ConstructionDeletionControl";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { useCallback, useContext, useEffect, useMemo, useState } from "react";
import {
  AlertTriangle,
  Archive,
  CheckCircle2,
  ClipboardList,
  CloudSun,
  Eye,
  Pencil,
  RefreshCcw,
  Search,
  Send,
  Users,
} from "lucide-react";
import { type DesignProjectScopeProps } from "./constructionScope";
import { useI18n } from "@/lib/i18n";
import { codedErrorMessage, isConcurrencyConflict } from "@/lib/apiError";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { ListPagination } from "@/components/admin/ListPagination";
import { ListPanel, ListTabs, statusTabs } from "@/components/admin/ListLayout";
import { PageEmpty, PageLoading, PageError } from "@/components/PageState";
import { ConstructionStatusBadge } from "./constructionUi";
import { DIARY_STATUS_TONE } from "./constructionStatus";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import { Input } from "@/components/ui/input";
import { LocalizedDateInput } from "@/components/ui/localized-inputs";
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
  type CreateSiteDiaryRequest,
  type MasterDataOption,
  type SiteDiaryListParams,
  type SiteDiaryBulkArchiveFailure,
  type SiteDiaryResponse,
  type SiteDiaryStatus,
  type UpdateSiteDiaryRequest,
} from "@/services/adminApi";
import {
  formatDate as formatDateInZone,
  formatDateTime as formatDateTimeInZone,
  todayIsoDate,
  toDate,
} from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const DIARY_STATUSES: SiteDiaryStatus[] = ["Draft", "Submitted", "Confirmed"];

type ConfirmKind = "submit" | "confirm" | "reopen" | "restore" | null;

const archiveReasonMaxLength = 500;
const restoreDeadline = (row: SiteDiaryResponse) =>
  (row.restoreUntil && toDate(row.restoreUntil)?.getTime()) || 0;

const todayIso = () => todayIsoDate();

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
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

interface DiaryForm {
  diaryDate: string;
  weatherCode: string;
  weatherNote: string;
  headcountLabor: number;
  headcountEngineers: number;
  headcountSupervisors: number;
  headcountSubcontractors: number;
  machinesSummary: string;
  materialsReceived: string;
  workPerformed: string;
  incidents: string;
  note: string;
}

const emptyForm = (): DiaryForm => ({
  diaryDate: todayIso(),
  weatherCode: "sunny",
  weatherNote: "",
  headcountLabor: 0,
  headcountEngineers: 0,
  headcountSupervisors: 0,
  headcountSubcontractors: 0,
  machinesSummary: "",
  materialsReceived: "",
  workPerformed: "",
  incidents: "",
  note: "",
});

const formFromRow = (row: SiteDiaryResponse): DiaryForm => ({
  diaryDate: row.diaryDate,
  weatherCode: row.weatherCode,
  weatherNote: row.weatherNote ?? "",
  headcountLabor: row.headcountLabor,
  headcountEngineers: row.headcountEngineers,
  headcountSupervisors: row.headcountSupervisors,
  headcountSubcontractors: row.headcountSubcontractors,
  machinesSummary: row.machinesSummary ?? "",
  materialsReceived: row.materialsReceived ?? "",
  workPerformed: row.workPerformed,
  incidents: row.incidents ?? "",
  note: row.note ?? "",
});

export const SiteDiaryPanel = ({
  designProjectId,
  operationalProjectId = null,
  scope,
}: DesignProjectScopeProps) => {
  const uiError = useUiError();
  const projectFilter = useContext(ConstructionProjectFilterContext);
  const { t, lang } = useI18n();
  const mutationError = (err: unknown) =>
    isConcurrencyConflict(err) ? t("common.error.CONCURRENT_UPDATE_RETRY") : uiError(err);
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.constructionDiaryManage);
  const canArchive = has(ADMIN_PERMS.constructionDiaryArchive);
  const canRestore = has(ADMIN_PERMS.constructionDiaryRestore);
  const canPurge = has(ADMIN_PERMS.constructionDiaryPurge);
  const hasConfirmPermission = has(ADMIN_PERMS.constructionDiaryConfirm);
  const isUnlocked = useCallback(
    (row: SiteDiaryResponse) => row.status === "Draft" || hasConfirmPermission,
    [hasConfirmPermission],
  );
  const canConfirm = scope === "review" && hasConfirmPermission;
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  // The author or submitter of a diary does not confirm it; the server refuses that too.
  const isOwnDiary = (row: SiteDiaryResponse) =>
    currentUserId != null &&
    (row.createdByUserId === currentUserId || row.submittedByUserId === currentUserId);

  const [period, setPeriod] = useState<"day" | "week" | "month">("day");

  // list state
  const [rows, setRows] = useState<SiteDiaryResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [statusCounts, setStatusCounts] = useState<Partial<Record<SiteDiaryStatus, number>>>({});
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // filters
  const [archived, setArchived] = useState(false);
  const canSelect = canArchive && !archived;
  const [status, setStatus] = useState<SiteDiaryStatus | "">("");
  const [weatherCode, setWeatherCode] = useState("");
  const [dateFrom, setDateFrom] = useState("");
  const [dateTo, setDateTo] = useState("");
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [page, setPage] = useState(1);
  const pageSize = 50;

  // selection
  const [selected, setSelected] = useState<Set<number>>(new Set());
  const selectableRows = canSelect ? rows.filter(isUnlocked) : [];
  const selectedIds = selectableRows.filter((row) => selected.has(row.id)).map((row) => row.id);
  const [archiveTarget, setArchiveTarget] = useState<SiteDiaryResponse | number[] | null>(null);
  const [archiveReason, setArchiveReason] = useState("");
  const [archiving, setArchiving] = useState(false);
  const [archiveError, setArchiveError] = useState<string | null>(null);
  const [archiveFailures, setArchiveFailures] = useState<SiteDiaryBulkArchiveFailure[]>([]);
  const trimmedReason = archiveReason.trim();
  const validArchiveReason =
    trimmedReason.length >= 3 && trimmedReason.length <= archiveReasonMaxLength;

  // dialogs
  const [creating, setCreating] = useState(false);
  const [createForm, setCreateForm] = useState<DiaryForm>(() => emptyForm());
  const [saving, setSaving] = useState(false);
  const [createError, setCreateError] = useState<string | null>(null);

  const [detail, setDetail] = useState<SiteDiaryResponse | null>(null);
  const [detailMode, setDetailMode] = useState<"view" | "edit">("view");
  const [detailForm, setDetailForm] = useState<DiaryForm | null>(null);
  const [detailSaving, setDetailSaving] = useState(false);
  const [detailError, setDetailError] = useState<string | null>(null);

  const [confirmAction, setConfirmAction] = useState<{
    kind: ConfirmKind;
    row: SiteDiaryResponse | null;
  }>({
    kind: null,
    row: null,
  });
  const [actionBusy, setActionBusy] = useState(false);
  const showDetailArchive = canArchive && !!detail && !detail.archivedAt;
  const showDetailRestore =
    canRestore && !!detail?.archivedAt && restoreDeadline(detail) > Date.now();

  // lookups
  const [weatherOptions, setWeatherOptions] = useState<MasterDataOption[]>([]);

  useEffect(() => {
    let cancelled = false;
    void adminApi
      .getMasterDataOptions("diary_weather", lang)
      .then(({ data }) => {
        if (!cancelled) setWeatherOptions((data ?? []).filter((option) => option.isActive));
      })
      .catch(() => {
        // non-fatal
      });
    return () => {
      cancelled = true;
    };
  }, [lang]);

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const params: SiteDiaryListParams = { page, pageSize, archived };
      // One diary a day per Project, whichever design dossier it came from.
      if (operationalProjectId != null) params.operationalProjectId = operationalProjectId;
      else if (designProjectId != null) params.designProjectId = designProjectId;
      if (status) params.status = status;
      if (weatherCode) params.weatherCode = weatherCode;
      if (dateFrom) params.dateFrom = dateFrom;
      if (dateTo) params.dateTo = dateTo;
      if (settledSearch.trim()) params.search = settledSearch.trim();
      const { data } = await adminApi.listSiteDiaries(params);
      if (!isCurrent()) return;
      const lastPage = Math.max(1, Math.ceil(data.total / pageSize));
      if (page > lastPage) {
        setPage(lastPage);
        return;
      }
      setRows(data.items ?? []);
      setTotal(data.total ?? 0);
      setStatusCounts(data.statusCounts ?? {});
      const visible = new Set((data.items ?? []).filter(isUnlocked).map((r) => r.id));
      setSelected((prev) => {
        const next = new Set<number>();
        prev.forEach((id) => {
          if (visible.has(id)) next.add(id);
        });
        return next;
      });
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
    archived,
    isUnlocked,
    operationalProjectId,
    designProjectId,
    status,
    weatherCode,
    dateFrom,
    dateTo,
    settledSearch,
    uiError,
    toast,
    t,
  ]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const weatherSelectOptions = useMemo(
    () => [
      { value: "__all__", label: t("siteDiary.filter.allWeather") },
      ...weatherOptions.map((o) => ({ value: o.code, label: o.name })),
    ],
    [weatherOptions, t],
  );

  const [filtersOpen, setFiltersOpen] = useState(false);
  const hasActiveFilter =
    projectFilter?.projectId != null ||
    status !== "" ||
    weatherCode !== "" ||
    dateFrom !== "" ||
    dateTo !== "" ||
    search.trim() !== "";

  const resetFilters = () => {
    if (projectFilter?.projectId != null) projectFilter.select("all");
    setStatus("");
    setWeatherCode("");
    setDateFrom("");
    setDateTo("");
    setSearch("");
    setPage(1);
  };

  // ---- create ----
  const openCreate = () => {
    setCreateForm(emptyForm());
    setCreateError(null);
    setCreating(true);
  };
  const submitCreate = async () => {
    setCreateError(null);
    if (operationalProjectId == null && designProjectId == null) {
      setCreateError(t("siteDiary.form.projectRequired"));
      return;
    }
    if (!createForm.weatherCode) {
      setCreateError(t("siteDiary.form.weatherRequired"));
      return;
    }
    if (!createForm.workPerformed.trim()) {
      setCreateError(t("siteDiary.form.workRequired"));
      return;
    }
    setSaving(true);
    try {
      const body: CreateSiteDiaryRequest = {
        operationalProjectId,
        designProjectId: operationalProjectId == null ? designProjectId : null,
        diaryDate: createForm.diaryDate,
        weatherCode: createForm.weatherCode,
        weatherNote: createForm.weatherNote.trim() || undefined,
        headcountLabor: createForm.headcountLabor,
        headcountEngineers: createForm.headcountEngineers,
        headcountSupervisors: createForm.headcountSupervisors,
        headcountSubcontractors: createForm.headcountSubcontractors,
        machinesSummary: createForm.machinesSummary.trim() || undefined,
        materialsReceived: createForm.materialsReceived.trim() || undefined,
        workPerformed: createForm.workPerformed.trim(),
        incidents: createForm.incidents.trim() || undefined,
        note: createForm.note.trim() || undefined,
      };
      await adminApi.createSiteDiary(body);
      toast({ title: t("siteDiary.created") });
      setCreating(false);
      await fetchList();
    } catch (err) {
      setCreateError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  // ---- detail ----
  const openDetail = (row: SiteDiaryResponse, mode: "view" | "edit" = "view") => {
    setDetail(row);
    setDetailMode(mode);
    setDetailForm(formFromRow(row));
    setDetailError(null);
  };
  const closeDetail = () => {
    setDetail(null);
    setDetailForm(null);
    setDetailError(null);
  };
  useEffect(() => {
    if (!detail) return;
    setDetailForm(formFromRow(detail));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [detail?.id]);

  const canEditDetail =
    canManage && detailMode === "edit" && detail?.status === "Draft" && !detail.archivedAt;

  const submitDetail = async () => {
    if (!detail || !detailForm || !canEditDetail) return;
    setDetailError(null);
    if (!detailForm.weatherCode) {
      setDetailError(t("siteDiary.form.weatherRequired"));
      return;
    }
    if (!detailForm.workPerformed.trim()) {
      setDetailError(t("siteDiary.form.workRequired"));
      return;
    }
    setDetailSaving(true);
    try {
      const body: UpdateSiteDiaryRequest = {
        diaryDate: detailForm.diaryDate,
        weatherCode: detailForm.weatherCode,
        weatherNote: detailForm.weatherNote.trim() || undefined,
        headcountLabor: detailForm.headcountLabor,
        headcountEngineers: detailForm.headcountEngineers,
        headcountSupervisors: detailForm.headcountSupervisors,
        headcountSubcontractors: detailForm.headcountSubcontractors,
        machinesSummary: detailForm.machinesSummary.trim() || undefined,
        materialsReceived: detailForm.materialsReceived.trim() || undefined,
        workPerformed: detailForm.workPerformed.trim(),
        incidents: detailForm.incidents.trim() || undefined,
        note: detailForm.note.trim() || undefined,
      };
      const { data: updated } = await adminApi.updateSiteDiary(detail.id, body);
      toast({ title: t("siteDiary.updated") });
      setDetail(updated);
      await fetchList();
    } catch (err) {
      setDetailError(mutationError(err));
    } finally {
      setDetailSaving(false);
    }
  };

  // ---- workflow actions ----
  const runAction = async () => {
    const { kind, row } = confirmAction;
    if (!kind || !row || actionBusy) return;
    setActionBusy(true);
    try {
      let updated: SiteDiaryResponse | null = null;
      if (kind === "submit") {
        const { data } = await adminApi.submitSiteDiary(row.id);
        updated = data;
        toast({ title: t("siteDiary.submitted") });
      } else if (kind === "confirm") {
        const { data } = await adminApi.confirmSiteDiary(row.id);
        updated = data;
        toast({ title: t("siteDiary.confirmed") });
      } else if (kind === "reopen") {
        const { data } = await adminApi.reopenSiteDiary(row.id);
        updated = data;
        toast({ title: t("siteDiary.reopened") });
      } else if (kind === "restore") {
        await adminApi.restoreSiteDiary(row.id);
        toast({ title: t("siteDiary.restored") });
        if (detail?.id === row.id) closeDetail();
      }
      if (updated && detail?.id === updated.id) setDetail(updated);
      setConfirmAction({ kind: null, row: null });
      await fetchList();
    } catch (err) {
      toast({
        title: t("common.error"),
        description: mutationError(err),
        variant: "destructive",
      });
    } finally {
      setActionBusy(false);
    }
  };

  // ---- archive ----
  const toggleSelect = (id: number, checked: boolean) => {
    setSelected((prev) => {
      const next = new Set(prev);
      if (checked) next.add(id);
      else next.delete(id);
      return next;
    });
  };
  const toggleSelectAll = (checked: boolean) => {
    if (checked) setSelected(new Set(selectableRows.map((row) => row.id)));
    else setSelected(new Set());
  };
  const openArchive = (target: SiteDiaryResponse | number[]) => {
    setArchiveTarget(target);
    setArchiveReason("");
    setArchiveError(null);
    setArchiveFailures([]);
  };

  const submitArchive = async () => {
    if (!archiveTarget || !canSelect || !validArchiveReason || archiving) return;
    setArchiveError(null);
    setArchiving(true);
    try {
      if (Array.isArray(archiveTarget)) {
        const { data } = await adminApi.bulkArchiveSiteDiaries({
          ids: archiveTarget,
          reason: trimmedReason,
        });
        toast({
          title: t("siteDiary.bulkArchived", {
            archived: groupNumber(data.archivedIds.length),
            requested: groupNumber(data.requested),
          }),
        });
        setArchiveFailures(data.failures);
      } else {
        await adminApi.archiveSiteDiary(archiveTarget.id, trimmedReason);
        toast({ title: t("siteDiary.archived") });
        if (detail?.id === archiveTarget.id) closeDetail();
      }
      setArchiveTarget(null);
      setSelected(new Set());
      await fetchList();
    } catch (err) {
      setArchiveError(mutationError(err));
    } finally {
      setArchiving(false);
    }
  };

  // ---- render helpers ----
  const renderStatusBadge = (row: SiteDiaryResponse) => (
    <ConstructionStatusBadge
      tone={row.archivedAt ? "muted" : DIARY_STATUS_TONE[row.status]}
      // The muted pill would vanish on the grey archived row.
      className={row.archivedAt ? "!bg-card" : undefined}
    >
      {t(row.archivedAt ? "siteDiary.status.archived" : `siteDiary.status.${row.status}`)}
    </ConstructionStatusBadge>
  );

  const renderArchiveInfo = (row: SiteDiaryResponse) =>
    row.archivedAt && (
      <div className="mt-1 max-w-xs space-y-1 break-words text-xs text-muted-foreground">
        <p>{t("siteDiary.archiveReasonValue", { reason: row.archiveReason ?? "" })}</p>
        <p>{t("siteDiary.restoreUntil", { date: formatDateTime(row.restoreUntil, lang) })}</p>
        {restoreDeadline(row) <= Date.now() && <p>{t("siteDiary.error.restoreExpired")}</p>}
      </div>
    );

  const renderConfirmMessage = () => {
    const { kind, row } = confirmAction;
    if (!kind || !row) return "";
    const date = formatDate(row.diaryDate, lang);
    switch (kind) {
      case "submit":
        return t("siteDiary.confirmSubmit").replace("{date}", date);
      case "confirm":
        return t("siteDiary.confirmConfirm").replace("{date}", date);
      case "reopen":
        return t("siteDiary.confirmReopen").replace("{date}", date);
      case "restore":
        return t("siteDiary.confirmRestore", { date });
      default:
        return "";
    }
  };
  const confirmTitle = () => {
    switch (confirmAction.kind) {
      case "submit":
        return t("siteDiary.action.submit");
      case "confirm":
        return t("siteDiary.action.confirm");
      case "reopen":
        return t("siteDiary.action.reopen");
      case "restore":
        return t("siteDiary.action.restore");
      default:
        return "";
    }
  };

  const emptyList = rows.length === 0 && (
    <PageEmpty
      message={t(archived ? "siteDiary.emptyArchived" : "siteDiary.empty")}
      action={
        !archived &&
        canManage && (
          <Button
            variant="outline"
            size="sm"
            onClick={openCreate}
            disabled={operationalProjectId == null && designProjectId == null}
            title={
              operationalProjectId == null && designProjectId == null
                ? t("construction.common.selectProject")
                : undefined
            }
            data-testid="diary-empty-new"
          >
            <ClipboardList className="mr-2 h-4 w-4" />
            {t("siteDiary.new")}
          </Button>
        )
      }
    />
  );

  return (
    <>
      <div className="space-y-4" data-testid="site-diary-page">
        {scope !== "review" && (
          <div className="space-y-2">
            <div
              className="flex flex-wrap gap-2"
              role="group"
              aria-label={t("siteDiary.diaryAndReports")}
            >
              {(["day", "week", "month"] as const).map((option) => (
                <Button
                  key={option}
                  size="sm"
                  variant={period === option ? "secondary" : "ghost"}
                  aria-pressed={period === option}
                  onClick={() => setPeriod(option)}
                >
                  {t(`siteDiary.period.${option}`)}
                </Button>
              ))}
            </div>
            <section className="flex flex-wrap items-baseline gap-x-2 rounded-md border border-border p-3">
              <h3 className="text-sm font-medium">{t("siteDiary.aiProgress")}</h3>
              <p className="text-sm text-muted-foreground">{t("siteDiary.comingSoon")}</p>
            </section>
          </div>
        )}
        {period !== "day" ? (
          <SiteDiaryReportPanel
            projectId={operationalProjectId ?? projectFilter?.projectId ?? null}
            period={period}
          />
        ) : (
          <ListPanel
            views={
              <ListTabs
                label={t("siteDiary.field.status")}
                tabs={statusTabs(
                  t("siteDiary.filter.allStatuses"),
                  DIARY_STATUSES,
                  statusCounts,
                  status,
                  (item) => t(`siteDiary.status.${item}`),
                )}
                value={status}
                onChange={(next) => {
                  setStatus(next);
                  setPage(1);
                }}
              />
            }
            searchClassName={projectFilter ? "basis-full sm:basis-96 sm:max-w-2xl" : undefined}
            search={
              <div className="flex flex-wrap items-center gap-2">
                <div className="relative min-w-0 flex-1 basis-48">
                  <Search
                    aria-hidden
                    className="pointer-events-none absolute left-2.5 top-1/2 size-4 -translate-y-1/2 text-muted-foreground"
                  />
                  <Input
                    type="search"
                    className="pl-8 max-md:min-h-11"
                    value={search}
                    onChange={(e) => {
                      setSearch(e.target.value);
                      setPage(1);
                    }}
                    placeholder={t("siteDiary.filter.search")}
                    aria-label={t("siteDiary.filter.search")}
                    data-testid="diary-search"
                  />
                </div>
                <ConstructionProjectFilter compact onChange={() => setPage(1)} />
              </div>
            }
            filterCount={[weatherCode, dateFrom, dateTo].filter(Boolean).length}
            filtersOpen={filtersOpen}
            onFiltersOpenChange={setFiltersOpen}
            onClear={hasActiveFilter ? resetFilters : undefined}
            tools={
              <>
                <div className="flex flex-wrap gap-2">
                  {[false, true].map((viewArchived) => (
                    <Button
                      key={String(viewArchived)}
                      variant={archived === viewArchived ? "secondary" : "ghost"}
                      size="sm"
                      aria-pressed={archived === viewArchived}
                      onClick={() => {
                        if (archived === viewArchived) return;
                        setArchived(viewArchived);
                        setPage(1);
                        setSelected(new Set());
                        setArchiveFailures([]);
                      }}
                      data-testid={viewArchived ? "diary-archived-view" : "diary-active-view"}
                    >
                      {t(viewArchived ? "siteDiary.viewArchived" : "siteDiary.viewActive")}
                    </Button>
                  ))}
                </div>
                <Button variant="outline" size="sm" onClick={() => void fetchList()}>
                  <RefreshCcw className="mr-2 h-4 w-4" />
                  {t("common.refresh")}
                </Button>
                {!archived && canManage && (
                  <Button
                    size="sm"
                    onClick={openCreate}
                    disabled={operationalProjectId == null && designProjectId == null}
                    title={
                      operationalProjectId == null && designProjectId == null
                        ? t("construction.common.selectProject")
                        : undefined
                    }
                    data-testid="diary-new"
                  >
                    <ClipboardList className="mr-2 h-4 w-4" />
                    {t("siteDiary.new")}
                  </Button>
                )}
              </>
            }
            filters={
              <>
                <FieldScope>
                  <Label className="text-xs text-muted-foreground">
                    {t("siteDiary.field.weather")}
                  </Label>
                  <Select
                    value={weatherCode || "__all__"}
                    onValueChange={(v) => {
                      setWeatherCode(v === "__all__" ? "" : v);
                      setPage(1);
                    }}
                  >
                    <SelectTrigger>
                      <SelectValue placeholder={t("siteDiary.filter.allWeather")} />
                    </SelectTrigger>
                    <SelectContent>
                      {weatherSelectOptions.map((o) => (
                        <SelectItem key={o.value} value={o.value}>
                          {o.label}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FieldScope>
                <FieldScope>
                  <Label className="text-xs text-muted-foreground">
                    {t("siteDiary.filter.dateFrom")}
                  </Label>
                  <LocalizedDateInput
                    value={dateFrom}
                    onChange={(e) => {
                      setDateFrom(e.target.value);
                      setPage(1);
                    }}
                  />
                </FieldScope>
                <FieldScope>
                  <Label className="text-xs text-muted-foreground">
                    {t("siteDiary.filter.dateTo")}
                  </Label>
                  <LocalizedDateInput
                    value={dateTo}
                    onChange={(e) => {
                      setDateTo(e.target.value);
                      setPage(1);
                    }}
                  />
                </FieldScope>
              </>
            }
            footer={
              emptyList ? null : (
                <ListPagination
                  page={page}
                  pageSize={pageSize}
                  total={total}
                  onPageChange={setPage}
                  disabled={loading}
                />
              )
            }
          >
            <div className="flex flex-wrap items-center gap-2 p-3 empty:hidden">
              {canSelect && !loading && !error && selectedIds.length > 0 && (
                <Button
                  variant="outline"
                  size="sm"
                  onClick={() => openArchive(selectedIds)}
                  className="ml-auto"
                  data-testid="diary-bulk-archive"
                >
                  <Archive className="mr-2 h-4 w-4" />
                  {t("siteDiary.action.bulkArchive")} ({groupNumber(selectedIds.length)})
                </Button>
              )}
            </div>
            {archiveFailures.length > 0 && (
              <ul className="space-y-1 rounded-lg border bg-card p-3 text-sm" role="status">
                {archiveFailures.map((failure) => {
                  const reason = codedErrorMessage(failure, t);
                  return (
                    <li key={failure.id}>
                      {reason
                        ? `#${failure.id} · ${reason}`
                        : t("siteDiary.bulkArchiveUnavailable", { id: failure.id })}
                    </li>
                  );
                })}
              </ul>
            )}
            {loading ? (
              <PageLoading />
            ) : error ? (
              <PageError message={error} onRetry={() => void fetchList()} />
            ) : emptyList ? (
              <div className="p-3" data-testid="diary-empty">
                {emptyList}
              </div>
            ) : (
              <>
                {/* Mobile cards (< md) */}
                <div className="grid gap-3 p-3 md:grid-cols-2 xl:hidden">
                  {rows.map((row) => (
                    <article
                      key={`m-${row.id}`}
                      className={cn(
                        "erp-surface erp-surface-interactive rounded-xl border border-border p-4",
                        row.archivedAt ? "bg-muted" : "bg-card",
                      )}
                    >
                      <div className="flex items-start justify-between gap-3">
                        <div className="min-w-0 flex-1">
                          <span className="inline-flex rounded border border-border bg-workspace px-1.5 py-0.5 font-mono text-[11px] font-semibold text-foreground">
                            {t("register.column.project")} · {row.operationalProjectCode}
                          </span>
                          <div className="mt-1 font-mono text-base font-semibold tabular-nums text-foreground">
                            {formatDate(row.diaryDate, lang)}
                          </div>
                        </div>
                        {canSelect && isUnlocked(row) ? (
                          <div>
                            <Checkbox
                              checked={selected.has(row.id)}
                              onCheckedChange={(v) => toggleSelect(row.id, !!v)}
                              aria-label={`${t("common.selectItem")} · ${row.diaryDate.slice(0, 10)}`}
                              className="mt-1"
                            />
                          </div>
                        ) : null}
                      </div>
                      <div className="mt-2 flex flex-wrap items-center gap-2">
                        {renderStatusBadge(row)}
                        <span className="inline-flex items-center gap-1 text-xs text-foreground">
                          <CloudSun className="h-3 w-3" />
                          {row.weatherLabel ?? row.weatherCode}
                        </span>
                        <span className="inline-flex items-center gap-1 text-xs text-muted-foreground">
                          <Users className="h-3 w-3" />
                          {groupNumber(row.headcountTotal)}
                        </span>
                      </div>
                      {renderArchiveInfo(row)}
                      <div className="mt-2 line-clamp-3 text-sm text-foreground">
                        {row.workPerformed}
                      </div>
                      {row.incidents && (
                        <div className="mt-1 flex items-start gap-1 text-xs text-warning-strong">
                          <AlertTriangle className="mt-0.5 h-3 w-3 shrink-0" />
                          <span className="line-clamp-2">{row.incidents}</span>
                        </div>
                      )}
                      <div className="mt-3 flex flex-wrap justify-end gap-1 border-t pt-2">
                        <Button
                          variant="ghost"
                          size="sm"
                          onClick={() => openDetail(row, "view")}
                          data-testid={`diary-view-${row.id}`}
                        >
                          <Eye className="mr-1 h-4 w-4" />
                          {t("common.view")}
                        </Button>
                        {canManage && !row.archivedAt && (
                          <span
                            title={
                              row.status !== "Draft" ? t("siteDiary.action.draftOnly") : undefined
                            }
                          >
                            <Button
                              variant="ghost"
                              size="sm"
                              disabled={row.status !== "Draft"}
                              onClick={() => openDetail(row, "edit")}
                            >
                              <Pencil className="mr-1 h-4 w-4" />
                              {t("common.edit")}
                            </Button>
                          </span>
                        )}
                        {canArchive && !row.archivedAt && isUnlocked(row) && (
                          <Button variant="ghost" size="sm" onClick={() => openArchive(row)}>
                            <Archive className="mr-1 h-4 w-4" />
                            {t("siteDiary.action.archive")}
                          </Button>
                        )}
                      </div>
                    </article>
                  ))}
                </div>

                {/* Desktop table (md+) */}
                <div className="hidden xl:block">
                  <div className="max-h-[70vh] overflow-auto">
                    <table className="min-w-full divide-y divide-border text-sm">
                      <thead className="sticky top-0 z-10 bg-workspace/90 text-left text-[11px] font-semibold text-muted-foreground">
                        <tr>
                          {canSelect && (
                            <th className="w-8 px-3 py-3">
                              <Checkbox
                                aria-label={t("siteDiary.action.selectAll")}
                                disabled={selectableRows.length === 0}
                                checked={
                                  selectableRows.length > 0 &&
                                  selectedIds.length === selectableRows.length
                                }
                                onCheckedChange={(v) => toggleSelectAll(!!v)}
                                data-testid="diary-select-all"
                              />
                            </th>
                          )}
                          <th className="px-3 py-3">{t("siteDiary.field.date")}</th>
                          {operationalProjectId == null && (
                            <th className="px-3 py-3">{t("register.column.project")}</th>
                          )}
                          <th className="px-3 py-3">{t("siteDiary.field.weather")}</th>
                          <th className="px-3 py-3">{t("siteDiary.field.headcountTotal")}</th>
                          <th className="min-w-56 px-3 py-3">
                            {t("siteDiary.field.workPerformed")}
                          </th>
                          <th className="px-3 py-3">{t("siteDiary.field.status")}</th>
                          <th className="px-3 py-3 text-right">{t("common.actions")}</th>
                        </tr>
                      </thead>
                      <tbody className="divide-y divide-border/70">
                        {rows.map((row) => (
                          <tr
                            key={row.id}
                            className={cn(
                              "group transition-colors",
                              row.archivedAt ? "bg-muted" : "hover:bg-info-soft",
                            )}
                            data-testid={`diary-row-${row.id}`}
                          >
                            {canSelect && (
                              <td className="px-3 py-3">
                                {isUnlocked(row) && (
                                  <Checkbox
                                    checked={selected.has(row.id)}
                                    onCheckedChange={(v) => toggleSelect(row.id, !!v)}
                                    aria-label={`${t("common.selectItem")} · ${row.diaryDate.slice(0, 10)}`}
                                  />
                                )}
                              </td>
                            )}
                            <td className="whitespace-nowrap px-3 py-3 font-mono text-xs font-semibold tabular-nums text-foreground">
                              {formatDate(row.diaryDate, lang)}
                            </td>
                            {operationalProjectId == null && (
                              <td className="px-3 py-3 text-xs text-muted-foreground">
                                <span className="inline-flex rounded border border-border bg-workspace px-1.5 py-0.5 font-mono text-[11px] font-semibold text-foreground">
                                  {row.operationalProjectCode}
                                </span>
                                <div className="mt-1 max-w-[220px] truncate text-muted-foreground">
                                  {row.operationalProjectName}
                                </div>
                              </td>
                            )}
                            <td className="px-3 py-3 text-xs text-foreground">
                              <div className="inline-flex items-center gap-1 font-medium">
                                <CloudSun className="h-3.5 w-3.5 text-info-strong" />
                                {row.weatherLabel ?? row.weatherCode}
                              </div>
                              {row.weatherNote && (
                                <div className="text-xs text-muted-foreground">
                                  {row.weatherNote}
                                </div>
                              )}
                            </td>
                            <td className="px-3 py-3">
                              <span className="inline-flex items-center gap-1 rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-semibold tabular-nums text-foreground">
                                <Users className="h-3 w-3 text-muted-foreground" />
                                {groupNumber(row.headcountTotal)}
                              </span>
                            </td>
                            <td className="px-3 py-3">
                              <div className="line-clamp-2 max-w-[420px] text-sm text-foreground">
                                {row.workPerformed}
                              </div>
                              {row.incidents && (
                                <div className="mt-0.5 flex items-start gap-1 text-xs text-warning-strong">
                                  <AlertTriangle className="mt-0.5 h-3 w-3 shrink-0" />
                                  <span className="line-clamp-1">{row.incidents}</span>
                                </div>
                              )}
                            </td>
                            <td className="px-3 py-3">
                              {renderStatusBadge(row)}
                              {renderArchiveInfo(row)}
                            </td>
                            <td className="px-3 py-3">
                              <div className="row-actions-reveal flex justify-end gap-1">
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  title={t("common.view")}
                                  aria-label={t("common.view")}
                                  onClick={() => openDetail(row, "view")}
                                  data-testid={`diary-view-${row.id}`}
                                >
                                  <Eye className="h-4 w-4" />
                                </Button>
                                {canManage && !row.archivedAt && (
                                  <span
                                    title={
                                      row.status !== "Draft"
                                        ? t("siteDiary.action.draftOnly")
                                        : undefined
                                    }
                                  >
                                    <Button
                                      variant="ghost"
                                      size="icon"
                                      disabled={row.status !== "Draft"}
                                      aria-label={
                                        row.status === "Draft"
                                          ? t("common.edit")
                                          : t("siteDiary.action.draftOnly")
                                      }
                                      onClick={() => openDetail(row, "edit")}
                                    >
                                      <Pencil className="h-4 w-4" />
                                    </Button>
                                  </span>
                                )}
                                {canArchive && !row.archivedAt && isUnlocked(row) && (
                                  <Button
                                    variant="ghost"
                                    size="icon"
                                    title={t("siteDiary.action.archive")}
                                    aria-label={t("siteDiary.action.archive")}
                                    onClick={() => openArchive(row)}
                                  >
                                    <Archive className="h-4 w-4" />
                                  </Button>
                                )}
                              </div>
                            </td>
                          </tr>
                        ))}
                      </tbody>
                    </table>
                  </div>
                </div>
              </>
            )}
          </ListPanel>
        )}

        {/* create dialog */}
        <Dialog open={creating} onOpenChange={setCreating}>
          <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto">
            <DialogHeader>
              <DialogTitle>{t("siteDiary.new")}</DialogTitle>
              <DialogDescription>{t("siteDiary.form.hint")}</DialogDescription>
            </DialogHeader>
            <div className="space-y-3">
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <FieldScope>
                  <Label>{t("siteDiary.field.date")}</Label>
                  <LocalizedDateInput
                    value={createForm.diaryDate}
                    onChange={(e) => setCreateForm((f) => ({ ...f, diaryDate: e.target.value }))}
                  />
                </FieldScope>
              </div>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <FieldScope>
                  <Label>{t("siteDiary.field.weather")}</Label>
                  <Select
                    value={createForm.weatherCode}
                    onValueChange={(v) => setCreateForm((f) => ({ ...f, weatherCode: v }))}
                  >
                    <SelectTrigger>
                      <SelectValue />
                    </SelectTrigger>
                    <SelectContent>
                      {weatherOptions.map((o) => (
                        <SelectItem key={o.code} value={o.code}>
                          {o.name}
                        </SelectItem>
                      ))}
                    </SelectContent>
                  </Select>
                </FieldScope>
                <FieldScope>
                  <Label>{t("siteDiary.field.weatherNote")}</Label>
                  <Input
                    value={createForm.weatherNote}
                    onChange={(e) => setCreateForm((f) => ({ ...f, weatherNote: e.target.value }))}
                  />
                </FieldScope>
              </div>
              <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                <HeadcountField
                  label={t("siteDiary.field.headcountLabor")}
                  value={createForm.headcountLabor}
                  onChange={(n) => setCreateForm((f) => ({ ...f, headcountLabor: n }))}
                />
                <HeadcountField
                  label={t("siteDiary.field.headcountEngineers")}
                  value={createForm.headcountEngineers}
                  onChange={(n) => setCreateForm((f) => ({ ...f, headcountEngineers: n }))}
                />
                <HeadcountField
                  label={t("siteDiary.field.headcountSupervisors")}
                  value={createForm.headcountSupervisors}
                  onChange={(n) => setCreateForm((f) => ({ ...f, headcountSupervisors: n }))}
                />
                <HeadcountField
                  label={t("siteDiary.field.headcountSubcontractors")}
                  value={createForm.headcountSubcontractors}
                  onChange={(n) => setCreateForm((f) => ({ ...f, headcountSubcontractors: n }))}
                />
              </div>
              <FieldScope>
                <Label>{t("siteDiary.field.workPerformed")}</Label>
                <Textarea
                  rows={3}
                  value={createForm.workPerformed}
                  onChange={(e) => setCreateForm((f) => ({ ...f, workPerformed: e.target.value }))}
                  data-testid="diary-new-work"
                />
              </FieldScope>
              <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <FieldScope>
                  <Label>{t("siteDiary.field.machines")}</Label>
                  <Textarea
                    rows={2}
                    value={createForm.machinesSummary}
                    onChange={(e) =>
                      setCreateForm((f) => ({ ...f, machinesSummary: e.target.value }))
                    }
                  />
                </FieldScope>
                <FieldScope>
                  <Label>{t("siteDiary.field.materials")}</Label>
                  <Textarea
                    rows={2}
                    value={createForm.materialsReceived}
                    onChange={(e) =>
                      setCreateForm((f) => ({ ...f, materialsReceived: e.target.value }))
                    }
                  />
                </FieldScope>
              </div>
              <FieldScope>
                <Label>{t("siteDiary.field.incidents")}</Label>
                <Textarea
                  rows={2}
                  value={createForm.incidents}
                  onChange={(e) => setCreateForm((f) => ({ ...f, incidents: e.target.value }))}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("siteDiary.field.note")}</Label>
                <Textarea
                  rows={2}
                  value={createForm.note}
                  onChange={(e) => setCreateForm((f) => ({ ...f, note: e.target.value }))}
                />
              </FieldScope>
              {createError && <div className="text-sm text-destructive">{createError}</div>}
            </div>
            <DialogFooter>
              <Button variant="ghost" onClick={() => setCreating(false)} disabled={saving}>
                {t("common.cancel")}
              </Button>
              <Button onClick={submitCreate} disabled={saving} data-testid="diary-new-save">
                {saving ? t("common.saving") : t("common.save")}
              </Button>
            </DialogFooter>
          </DialogContent>
        </Dialog>

        {/* detail sheet */}
        <Sheet
          open={detail !== null}
          onOpenChange={(open) => {
            if (!open) closeDetail();
          }}
        >
          <SheetContent side="right" className="w-full max-w-2xl overflow-y-auto sm:max-w-2xl">
            {detail && detailForm && (
              <>
                <SheetHeader>
                  <SheetTitle>
                    {t(detailMode === "edit" ? "siteDiary.edit" : "siteDiary.view")} ·{" "}
                    {formatDate(detail.diaryDate, lang)} — {detail.operationalProjectCode}
                  </SheetTitle>
                  <SheetDescription className="text-xs text-muted-foreground">
                    {detail.operationalProjectName}
                  </SheetDescription>
                </SheetHeader>
                <div className="mt-4 space-y-4">
                  <div className="flex flex-wrap items-center gap-2">
                    {renderStatusBadge(detail)}
                  </div>
                  {renderArchiveInfo(detail)}

                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    <FieldScope>
                      <Label>{t("siteDiary.field.date")}</Label>
                      <LocalizedDateInput
                        value={detailForm.diaryDate}
                        onChange={(e) =>
                          setDetailForm((f) => f && { ...f, diaryDate: e.target.value })
                        }
                        disabled={!canEditDetail}
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("siteDiary.field.weather")}</Label>
                      <Select
                        value={detailForm.weatherCode}
                        onValueChange={(v) => setDetailForm((f) => f && { ...f, weatherCode: v })}
                        disabled={!canEditDetail}
                      >
                        <SelectTrigger>
                          <SelectValue />
                        </SelectTrigger>
                        <SelectContent>
                          {weatherOptions.map((o) => (
                            <SelectItem key={o.code} value={o.code}>
                              {o.name}
                            </SelectItem>
                          ))}
                        </SelectContent>
                      </Select>
                    </FieldScope>
                  </div>
                  <FieldScope>
                    <Label>{t("siteDiary.field.weatherNote")}</Label>
                    <Input
                      value={detailForm.weatherNote}
                      onChange={(e) =>
                        setDetailForm((f) => f && { ...f, weatherNote: e.target.value })
                      }
                      disabled={!canEditDetail}
                    />
                  </FieldScope>
                  <div className="grid grid-cols-2 gap-2 sm:grid-cols-4">
                    <HeadcountField
                      label={t("siteDiary.field.headcountLabor")}
                      value={detailForm.headcountLabor}
                      onChange={(n) => setDetailForm((f) => f && { ...f, headcountLabor: n })}
                      disabled={!canEditDetail}
                    />
                    <HeadcountField
                      label={t("siteDiary.field.headcountEngineers")}
                      value={detailForm.headcountEngineers}
                      onChange={(n) => setDetailForm((f) => f && { ...f, headcountEngineers: n })}
                      disabled={!canEditDetail}
                    />
                    <HeadcountField
                      label={t("siteDiary.field.headcountSupervisors")}
                      value={detailForm.headcountSupervisors}
                      onChange={(n) => setDetailForm((f) => f && { ...f, headcountSupervisors: n })}
                      disabled={!canEditDetail}
                    />
                    <HeadcountField
                      label={t("siteDiary.field.headcountSubcontractors")}
                      value={detailForm.headcountSubcontractors}
                      onChange={(n) =>
                        setDetailForm((f) => f && { ...f, headcountSubcontractors: n })
                      }
                      disabled={!canEditDetail}
                    />
                  </div>
                  <FieldScope>
                    <Label>{t("siteDiary.field.workPerformed")}</Label>
                    <Textarea
                      rows={4}
                      value={detailForm.workPerformed}
                      onChange={(e) =>
                        setDetailForm((f) => f && { ...f, workPerformed: e.target.value })
                      }
                      disabled={!canEditDetail}
                    />
                  </FieldScope>
                  <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                    <FieldScope>
                      <Label>{t("siteDiary.field.machines")}</Label>
                      <Textarea
                        rows={2}
                        value={detailForm.machinesSummary}
                        onChange={(e) =>
                          setDetailForm((f) => f && { ...f, machinesSummary: e.target.value })
                        }
                        disabled={!canEditDetail}
                      />
                    </FieldScope>
                    <FieldScope>
                      <Label>{t("siteDiary.field.materials")}</Label>
                      <Textarea
                        rows={2}
                        value={detailForm.materialsReceived}
                        onChange={(e) =>
                          setDetailForm((f) => f && { ...f, materialsReceived: e.target.value })
                        }
                        disabled={!canEditDetail}
                      />
                    </FieldScope>
                  </div>
                  <FieldScope>
                    <Label>{t("siteDiary.field.incidents")}</Label>
                    <Textarea
                      rows={2}
                      value={detailForm.incidents}
                      onChange={(e) =>
                        setDetailForm((f) => f && { ...f, incidents: e.target.value })
                      }
                      disabled={!canEditDetail}
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("siteDiary.field.note")}</Label>
                    <Textarea
                      rows={2}
                      value={detailForm.note}
                      onChange={(e) => setDetailForm((f) => f && { ...f, note: e.target.value })}
                      disabled={!canEditDetail}
                    />
                  </FieldScope>

                  <SiteDiaryPhotos key={detail.id} diary={detail} editable={canEditDetail} />
                  {detail.status !== "Draft" && (
                    <div className="rounded-md border border-border bg-muted/30 p-3 text-xs text-muted-foreground">
                      <p className="mb-2 font-medium text-foreground">
                        {t("siteDiary.action.draftOnly")}
                      </p>
                      {detail.submittedByName && (
                        <div>
                          <span className="font-semibold">{t("siteDiary.field.submittedBy")}:</span>{" "}
                          {detail.submittedByName} · {formatDateTime(detail.submittedAt, lang)}
                        </div>
                      )}
                      {detail.confirmedByName && (
                        <div className="mt-1">
                          <span className="font-semibold">{t("siteDiary.field.confirmedBy")}:</span>{" "}
                          {detail.confirmedByName} · {formatDateTime(detail.confirmedAt, lang)}
                        </div>
                      )}
                    </div>
                  )}

                  {detailError && <div className="text-sm text-destructive">{detailError}</div>}
                  {(showDetailArchive || showDetailRestore) && !isUnlocked(detail) && (
                    <p className="text-sm text-muted-foreground">
                      {t("siteDiary.error.lockedNeedsConfirm")}
                    </p>
                  )}

                  <div className="flex flex-wrap items-center justify-between gap-2 pt-2">
                    <div className="flex flex-wrap gap-2">
                      {showDetailArchive && isUnlocked(detail) && (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => openArchive(detail)}
                          data-testid="diary-detail-archive"
                        >
                          <Archive className="mr-2 h-4 w-4" />
                          {t("siteDiary.action.archive")}
                        </Button>
                      )}
                      {showDetailRestore && isUnlocked(detail) && (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => setConfirmAction({ kind: "restore", row: detail })}
                          data-testid="diary-restore"
                        >
                          {t("siteDiary.action.restore")}
                        </Button>
                      )}
                      {canPurge && detail.archivedAt && (
                        <ConstructionDeletionControl
                          rowVersion=""
                          label={t("deletionImpact.confirm")}
                          getImpact={() => adminApi.getSiteDiaryDeletionImpact(detail.id)}
                          deleteRecord={(request) => adminApi.purgeSiteDiary(detail.id, request)}
                          onDeleted={() => {
                            closeDetail();
                            void fetchList();
                          }}
                        />
                      )}
                      {canManage && !detail.archivedAt && detail.status === "Draft" && (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => setConfirmAction({ kind: "submit", row: detail })}
                          data-testid="diary-submit"
                        >
                          <Send className="mr-2 h-4 w-4" />
                          {t("siteDiary.action.submit")}
                        </Button>
                      )}
                      {canConfirm && !detail.archivedAt && detail.status === "Submitted" && (
                        <>
                          <Button
                            variant="outline"
                            disabled={isOwnDiary(detail)}
                            size="sm"
                            onClick={() => setConfirmAction({ kind: "confirm", row: detail })}
                            data-testid="diary-confirm"
                          >
                            <CheckCircle2 className="mr-2 h-4 w-4" />
                            {t("siteDiary.action.confirm")}
                          </Button>
                          {isOwnDiary(detail) && <BlockedNote reason="ownRecord" />}
                        </>
                      )}
                      {canConfirm && !detail.archivedAt && detail.status !== "Draft" && (
                        <Button
                          variant="outline"
                          size="sm"
                          onClick={() => setConfirmAction({ kind: "reopen", row: detail })}
                          data-testid="diary-reopen"
                        >
                          {t("siteDiary.action.reopen")}
                        </Button>
                      )}
                    </div>
                    <div className="flex gap-2">
                      <Button variant="ghost" onClick={closeDetail} disabled={detailSaving}>
                        {t("common.close")}
                      </Button>
                      {canManage && !detail.archivedAt && detailMode === "view" ? (
                        <span
                          title={
                            detail.status !== "Draft" ? t("siteDiary.action.draftOnly") : undefined
                          }
                        >
                          <Button
                            variant="outline"
                            disabled={detail.status !== "Draft"}
                            onClick={() => setDetailMode("edit")}
                          >
                            <Pencil className="mr-1 h-4 w-4" />
                            {t("common.edit")}
                          </Button>
                        </span>
                      ) : null}
                      {canEditDetail && (
                        <Button
                          onClick={submitDetail}
                          disabled={detailSaving}
                          data-testid="diary-detail-save"
                        >
                          {detailSaving ? t("common.saving") : t("common.save")}
                        </Button>
                      )}
                    </div>
                  </div>
                </div>
              </>
            )}
          </SheetContent>
        </Sheet>

        {/* single-action confirm */}
        <AlertDialog
          open={confirmAction.kind !== null}
          onOpenChange={(v) => !v && !actionBusy && setConfirmAction({ kind: null, row: null })}
        >
          <AlertDialogContent>
            <AlertDialogHeader>
              <AlertDialogTitle>{confirmTitle()}</AlertDialogTitle>
              <AlertDialogDescription>{renderConfirmMessage()}</AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter>
              <AlertDialogCancel disabled={actionBusy}>{t("common.cancel")}</AlertDialogCancel>
              <AlertDialogAction
                onClick={(event) => {
                  event.preventDefault();
                  void runAction();
                }}
                disabled={actionBusy}
                data-testid="diary-action-confirm"
              >
                {actionBusy
                  ? t("common.saving")
                  : confirmAction.kind === "restore"
                    ? confirmTitle()
                    : t("common.confirm")}
              </AlertDialogAction>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>

        {archiveTarget && (
          <Dialog open onOpenChange={(open) => !open && !archiving && setArchiveTarget(null)}>
            <DialogContent>
              <DialogHeader>
                <DialogTitle>
                  {t(
                    Array.isArray(archiveTarget)
                      ? "siteDiary.action.bulkArchive"
                      : "siteDiary.action.archive",
                  )}
                </DialogTitle>
                <DialogDescription>
                  {Array.isArray(archiveTarget)
                    ? t("siteDiary.confirmBulkArchive", {
                        count: groupNumber(archiveTarget.length),
                      })
                    : t("siteDiary.confirmArchive", {
                        date: formatDate(archiveTarget.diaryDate, lang),
                      })}
                </DialogDescription>
              </DialogHeader>
              <form
                className="space-y-4"
                onSubmit={(event) => {
                  event.preventDefault();
                  void submitArchive();
                }}
              >
                <div className="space-y-2">
                  <Label htmlFor="diary-archive-reason">{t("siteDiary.archiveReason")}</Label>
                  <Textarea
                    id="diary-archive-reason"
                    value={archiveReason}
                    onChange={(event) => setArchiveReason(event.target.value)}
                    required
                    disabled={archiving}
                    aria-describedby="diary-archive-reason-hint"
                  />
                  <p id="diary-archive-reason-hint" className="text-sm text-muted-foreground">
                    {t("siteDiary.error.archiveReasonInvalid")}
                  </p>
                  {archiveError && (
                    <p role="alert" className="text-destructive">
                      {archiveError}
                    </p>
                  )}
                </div>
                <DialogFooter>
                  <Button
                    type="button"
                    variant="outline"
                    disabled={archiving}
                    onClick={() => setArchiveTarget(null)}
                  >
                    {t("common.cancel")}
                  </Button>
                  <Button
                    type="submit"
                    disabled={archiving || !validArchiveReason}
                    data-testid="diary-archive-confirm"
                  >
                    {t(archiving ? "common.saving" : "siteDiary.action.archive")}
                  </Button>
                </DialogFooter>
              </form>
            </DialogContent>
          </Dialog>
        )}
      </div>
    </>
  );
};

interface HeadcountFieldProps {
  label: string;
  value: number;
  onChange: (n: number) => void;
  disabled?: boolean;
}

const HeadcountField = ({ label, value, onChange, disabled }: HeadcountFieldProps) => (
  <FieldScope>
    <Label className="text-xs text-muted-foreground">{label}</Label>
    <Input
      type="number"
      min={0}
      value={value}
      onChange={(e) => onChange(Math.max(0, Number(e.target.value) || 0))}
      disabled={disabled}
      className="tabular-nums"
    />
  </FieldScope>
);
