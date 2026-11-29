import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { collectLookupPages } from "@/lib/pagination";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { FieldScope } from "@/components/ui/field-scope";
import { personOption, type PersonIdentity } from "@/lib/people";
import { useCallback, useEffect, useMemo, useState } from "react";
import { useNavigate } from "react-router-dom";
import {
  AlertTriangle,
  Cloud,
  CloudOff,
  Loader2,
  Pencil,
  Plus,
  RefreshCcw,
  Search,
  Trash2,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { DeletionImpactDialog } from "@/components/admin/DeletionImpactDialog";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { PeopleChecklist } from "@/components/admin/PeopleChecklist";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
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
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Tooltip, TooltipContent, TooltipProvider, TooltipTrigger } from "@/components/ui/tooltip";
import {
  adminApi,
  SURVEY_DRIVE_STATUSES,
  SURVEY_STATUSES,
  type SurveyStatus,
  type CreateSurveyRequest,
  type DeletionImpactResponse,
  type MasterDataOption,
  type OperationalProjectListItemResponse,
  type OpportunityResponse,
  type SurveyDriveSyncStatus,
  type SurveyListItemResponse,
  type SurveyListParams,
  type SurveyResponse,
} from "@/services/adminApi";
import { contentApi } from "@/services/contentApi";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import { todayIsoDate } from "@/lib/displaySettings";
import { surveyProgress, surveyTimeLabel } from "@/lib/surveyStatus";
import { DriveStatusHelp, SurveyStatusBadge } from "@/components/admin/SurveyStatus";

// ------------------------------- helpers -------------------------------

const DRIVE_STATUS_BADGE: Record<SurveyDriveSyncStatus, string> = {
  NotSynced: "border-border bg-muted/30 text-foreground",
  Syncing: "border-warning/40 bg-warning-soft text-warning-strong",
  Synced: "border-success/30 bg-success-soft text-success-strong",
  Failed: "border-destructive/20 bg-destructive/10 text-destructive",
};

const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

/** Lead surveyor, then the colleagues going along on a quieter line. */
const SurveyPeople = ({ survey }: { survey: SurveyListItemResponse }) => {
  const { t } = useI18n();
  const companions = survey.participants.map((participant) => participant.fullName).join(", ");
  return (
    <>
      <span>{survey.surveyorName ?? "—"}</span>
      {companions ? (
        <span className="block text-muted-foreground">
          {t("surveys.list.goingAlong", { names: companions })}
        </span>
      ) : null}
    </>
  );
};

/** Survey day, with the agreed start time when there is one. */
const SurveyWhen = ({ survey, lang }: { survey: SurveyListItemResponse; lang: string }) => {
  const time = surveyTimeLabel(survey.surveyTime);
  return (
    <span className="tabular-nums">
      {formatDate(survey.surveyDate, lang)}
      {time ? ` · ${time}` : null}
    </span>
  );
};

const toDateInputValue = (iso?: string | null) => (iso ? iso.slice(0, 10) : "");

/** Today as YYYY-MM-DD in the configured display time zone. */
const todayLocalIso = (): string => todayIsoDate();

const emptyForm = (): CreateSurveyRequest => ({
  location: "",
  constructionTypeCode: null,
  surveyDate: `${todayLocalIso()}T00:00:00.000Z`,
  surveyTime: null,
  surveyorUserId: null,
  participantUserIds: [],
  linkedProjectId: null,
  linkedOpportunityId: null,
  operationalProjectId: null,
  note: "",
});

interface UserOption extends PersonIdentity {
  id: number;
  fullName: string;
}

interface ProjectOption {
  id: number;
  name: string;
}

/**
 * Compact badge for one Drive sync state. Renders the label + a hover
 * tooltip carrying the error reason when status is Failed.
 */
const DriveStatusBadge = ({
  status,
  error,
}: {
  status: SurveyDriveSyncStatus;
  error?: string | null;
}) => {
  const { t } = useI18n();
  const Icon =
    status === "Synced"
      ? Cloud
      : status === "Syncing"
        ? Loader2
        : status === "Failed"
          ? AlertTriangle
          : CloudOff;

  const badge = (
    <Badge variant="outline" className={cn("gap-1 whitespace-nowrap", DRIVE_STATUS_BADGE[status])}>
      <Icon className={cn("h-3 w-3", status === "Syncing" && "animate-spin")} />
      {t(`surveys.driveStatus.${status}`)}
    </Badge>
  );

  if (status === "Failed" && error) {
    return (
      <TooltipProvider>
        <Tooltip>
          <TooltipTrigger asChild>
            <span>{badge}</span>
          </TooltipTrigger>
          <TooltipContent className="max-w-xs break-words text-xs">{t(error)}</TooltipContent>
        </Tooltip>
      </TooltipProvider>
    );
  }
  return badge;
};

// -------------------------------- page ---------------------------------

const AdminSurveys = () => {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const navigate = useNavigate();
  const canManage = has(ADMIN_PERMS.surveysManage);
  const canPickSurveyor = has(ADMIN_PERMS.peopleDirectory);

  // list state
  const [rows, setRows] = useState<SurveyListItemResponse[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);

  // filters
  const [search, setSearch] = useState("");
  const settledSearch = useDebouncedValue(search);
  const [constructionType, setConstructionType] = useState<string>("");
  const [surveyorUserId, setSurveyorUserId] = useState<number | null>(null);
  const [linkedProjectId, setLinkedProjectId] = useState<number | null>(null);
  const [driveStatus, setDriveStatus] = useState<SurveyDriveSyncStatus | "">("");
  const [statusFilter, setStatusFilter] = useState<SurveyStatus | "">("");
  const [dateFrom, setDateFrom] = useState<string>("");
  const [dateTo, setDateTo] = useState<string>("");
  const [page, setPage] = useState(1);
  const pageSize = 20;

  // lookup options
  const [constructionTypes, setConstructionTypes] = useState<MasterDataOption[]>([]);
  const [users, setUsers] = useState<UserOption[]>([]);
  const [projects, setProjects] = useState<ProjectOption[]>([]);
  const [operationalProjects, setOperationalProjects] = useState<
    OperationalProjectListItemResponse[]
  >([]);
  const [opportunities, setOpportunities] = useState<OpportunityResponse[]>([]);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const [ctResp, projResp, operationalResp, oppResp] = await Promise.all([
          adminApi.getMasterDataOptions("construction_type", lang),
          contentApi.getProjects().catch(() => ({ data: [] })),
          collectLookupPages((page) =>
            adminApi.listOperationalProjects({ pageSize: 100, page }),
          ).catch(() => ({
            data: { total: 0, page: 1, pageSize: 100, items: [] },
          })),
          collectLookupPages((page) => adminApi.listOpportunities({ pageSize: 200, page })).catch(
            () => ({
              data: { total: 0, page: 1, pageSize: 200, items: [] },
            }),
          ),
        ]);
        if (cancelled) return;
        setConstructionTypes((ctResp.data ?? []).filter((o) => o.isActive));
        const projectRows = Array.isArray(projResp.data) ? projResp.data : [];
        setProjects(
          projectRows.map((project) => ({
            id: project.id,
            name: project.name ?? `#${project.id}`,
          })),
        );
        setOperationalProjects(operationalResp.data.items ?? []);
        setOpportunities(oppResp.data.items ?? []);

        if (canPickSurveyor) {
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
            // No permission or fetch failed — filter stays hidden.
          }
        }
      } catch {
        // Non-fatal: filters just fall back to empty lists.
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [canPickSurveyor, lang]);

  // The filters shared by the visible page and the export.
  const listFilters = useMemo(() => {
    const params: SurveyListParams = {};
    if (settledSearch.trim()) params.search = settledSearch.trim();
    if (constructionType) params.constructionTypeCode = constructionType;
    if (surveyorUserId != null) params.surveyorUserId = surveyorUserId;
    if (linkedProjectId != null) params.linkedProjectId = linkedProjectId;
    if (driveStatus) params.driveSyncStatus = driveStatus;
    if (statusFilter) params.status = statusFilter;
    if (dateFrom) params.dateFrom = dateFrom;
    if (dateTo) params.dateTo = dateTo;
    return params;
  }, [
    settledSearch,
    constructionType,
    surveyorUserId,
    linkedProjectId,
    driveStatus,
    statusFilter,
    dateFrom,
    dateTo,
  ]);

  const startListRequest = useRequestGuard();
  const fetchList = useCallback(async () => {
    const isCurrent = startListRequest();
    setLoading(true);
    setError(null);
    try {
      const { data } = await adminApi.listSurveys({ ...listFilters, page, pageSize });
      if (!isCurrent()) return;
      setRows(data.items ?? []);
      setTotal(data.total ?? 0);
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
  }, [startListRequest, page, listFilters, uiError, toast, t]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const { exporting, exportList } = useListExport();
  const exportSurveys = () =>
    exportList<SurveyListItemResponse>({
      filename: "surveys",
      loadPage: (nextPage) =>
        adminApi.listSurveys({ ...listFilters, page: nextPage, pageSize: 100 }),
      columns: [
        { header: t("surveys.field.code"), value: "code" },
        { header: t("surveys.field.location"), value: "location" },
        {
          header: t("surveys.field.constructionType"),
          value: (r) => r.constructionTypeLabel ?? r.constructionTypeCode ?? "",
        },
        { header: t("surveys.field.surveyDate"), value: (r) => formatDate(r.surveyDate, lang) },
        {
          header: t("surveys.field.surveyTime"),
          value: (r) => surveyTimeLabel(r.surveyTime) ?? "",
        },
        {
          header: t("surveys.field.status"),
          value: (r) => t(`surveys.progress.${surveyProgress(r, todayIsoDate())}`),
        },
        { header: t("surveys.field.leadSurveyor"), value: (r) => r.surveyorName ?? "" },
        {
          header: t("surveys.field.participants"),
          value: (r) => r.participants.map((participant) => participant.fullName),
        },
        {
          header: t("surveys.field.projectOrOpportunity"),
          value: (r) => r.linkedProjectName ?? r.linkedOpportunityName ?? "",
        },
        {
          header: t("surveys.field.driveStatus"),
          value: (r) => t(`surveys.driveStatus.${r.driveSyncStatus}`),
        },
      ],
    });

  const totalPages = Math.max(1, Math.ceil(total / pageSize));

  const hasActiveFilter =
    search.trim().length > 0 ||
    constructionType !== "" ||
    surveyorUserId != null ||
    linkedProjectId != null ||
    driveStatus !== "" ||
    statusFilter !== "" ||
    dateFrom !== "" ||
    dateTo !== "";

  const surveyorOptions = useMemo(() => users.map((u) => personOption(u, t)), [users, t]);
  const projectOptions = useMemo(
    () => projects.map((p) => ({ value: String(p.id), label: p.name })),
    [projects],
  );
  const operationalProjectOptions = useMemo(
    () =>
      operationalProjects.map((project) => ({
        value: String(project.id),
        label: `${project.code} · ${project.name}`,
      })),
    [operationalProjects],
  );

  const openDetail = (id: number) => navigate(`/admin/surveys/${id}`);

  const resetFilters = () => {
    setSearch("");
    setConstructionType("");
    setSurveyorUserId(null);
    setLinkedProjectId(null);
    setDriveStatus("");
    setStatusFilter("");
    setDateFrom("");
    setDateTo("");
    setPage(1);
  };

  // -------- create / edit dialog --------
  // Row-click still opens the read-only detail placeholder (NIH-99); the
  // pencil-button on each row is what launches this write dialog.
  const [dialogOpen, setDialogOpen] = useState(false);
  const [editingDetail, setEditingDetail] = useState<SurveyResponse | null>(null);
  const [form, setForm] = useState<CreateSurveyRequest>(emptyForm());
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const isEdit = !!editingDetail;

  const openCreate = () => {
    setEditingDetail(null);
    setForm(emptyForm());
    setFormError(null);
    setDialogOpen(true);
  };

  const openEdit = async (id: number) => {
    setSaving(true);
    try {
      const { data } = await adminApi.getSurvey(id);
      setEditingDetail(data);
      setForm({
        location: data.location,
        constructionTypeCode: data.constructionTypeCode ?? null,
        surveyDate: data.surveyDate,
        surveyTime: data.surveyTime ?? null,
        surveyorUserId: data.surveyorUserId ?? null,
        participantUserIds: data.participants.map((participant) => participant.userId),
        linkedProjectId: data.linkedProjectId ?? null,
        linkedOpportunityId: data.linkedOpportunityId ?? null,
        operationalProjectId: data.operationalProjectId,
        note: data.note ?? "",
      });
      setFormError(null);
      setDialogOpen(true);
    } catch (err) {
      toast({
        title: t("common.error"),
        description: uiError(err),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  const submitForm = async () => {
    setFormError(null);
    if (!form.location.trim()) {
      setFormError(t("surveys.form.locationRequired"));
      return;
    }
    if (!form.surveyDate) {
      setFormError(t("surveys.form.surveyDateRequired"));
      return;
    }
    const selectedOpportunity = opportunities.find((item) => item.id === form.linkedOpportunityId);
    if (!form.operationalProjectId) {
      setFormError(t("surveys.form.operationalProjectRequired"));
      return;
    }
    if (
      selectedOpportunity?.operationalProjectId != null &&
      selectedOpportunity.operationalProjectId !== form.operationalProjectId
    ) {
      setFormError(t("surveys.form.projectOpportunityMismatch"));
      return;
    }
    setSaving(true);
    try {
      const payload: CreateSurveyRequest = {
        location: form.location.trim(),
        constructionTypeCode: form.constructionTypeCode || null,
        surveyDate: form.surveyDate,
        surveyTime: form.surveyTime ?? null,
        surveyorUserId: form.surveyorUserId ?? null,
        // Without the people directory the companions cannot be shown, so keep them.
        participantUserIds: canPickSurveyor ? form.participantUserIds : undefined,
        linkedProjectId: form.linkedProjectId ?? null,
        linkedOpportunityId: form.linkedOpportunityId ?? null,
        operationalProjectId: form.operationalProjectId,
        note: form.note?.trim() || null,
      };
      if (isEdit) {
        await adminApi.updateSurvey(editingDetail!.id, payload);
        toast({ title: t("surveys.updated") });
      } else {
        await adminApi.createSurvey(payload);
        toast({ title: t("surveys.created") });
      }
      setDialogOpen(false);
      setEditingDetail(null);
      await fetchList();
    } catch (err) {
      setFormError(uiError(err));
    } finally {
      setSaving(false);
    }
  };

  // -------- delete confirmation --------
  const [deleting, setDeleting] = useState<SurveyListItemResponse | null>(null);
  const [busyDelete, setBusyDelete] = useState(false);
  const [deleteImpact, setDeleteImpact] = useState<DeletionImpactResponse | null>(null);
  const [deleteImpactLoading, setDeleteImpactLoading] = useState(false);
  const [deleteError, setDeleteError] = useState<string | null>(null);
  const openDelete = async (row: SurveyListItemResponse) => {
    setDeleting(row);
    setDeleteImpact(null);
    setDeleteError(null);
    setDeleteImpactLoading(true);
    try {
      const response = await adminApi.getSurveyDeletionImpact(row.id);
      setDeleteImpact(response.data);
    } catch (err) {
      setDeleteError(uiError(err));
    } finally {
      setDeleteImpactLoading(false);
    }
  };
  const confirmDelete = async (confirmation: string) => {
    if (!deleting || !deleteImpact) return null;
    setBusyDelete(true);
    setDeleteError(null);
    try {
      const response = await adminApi.deleteSurvey(deleting.id, {
        planToken: deleteImpact.planToken,
        confirmation,
      });
      return response.status === 204 ? null : response.data;
    } catch (err) {
      setDeleteError(uiError(err));
      throw err;
    } finally {
      setBusyDelete(false);
    }
  };
  const completeDelete = async () => {
    setDeleting(null);
    setDeleteImpact(null);
    toast({ title: t("surveys.deleted") });
    await fetchList();
  };

  // ----------------------------- render -----------------------------

  return (
    <AdminLayout>
      <div className="space-y-4">
        <header className="flex flex-wrap items-start justify-between gap-3">
          <div className="flex flex-col gap-1">
            <h1 className="text-foreground text-2xl font-semibold">{t("surveys.title")}</h1>
            <p className="text-sm text-muted-foreground">{t("surveys.subtitle")}</p>
          </div>
          {canManage ? (
            <Button size="sm" onClick={openCreate}>
              <Plus className="mr-1 h-4 w-4" />
              {t("surveys.new")}
            </Button>
          ) : null}
        </header>

        <section className="rounded-lg border border-border bg-card p-3 shadow-sm">
          <div className="grid gap-3 md:grid-cols-2 lg:grid-cols-4">
            <FieldScope className="lg:col-span-2">
              <Label className="text-xs">{t("surveys.filter.search")}</Label>
              <div className="relative mt-1">
                <Search className="pointer-events-none absolute left-2.5 top-2.5 h-4 w-4 text-muted-foreground" />
                <Input
                  className="pl-8"
                  value={search}
                  onChange={(e) => {
                    setSearch(e.target.value);
                    setPage(1);
                  }}
                  placeholder={t("surveys.filter.search")}
                />
              </div>
            </FieldScope>
            <FieldScope>
              <Label className="text-xs">{t("surveys.field.constructionType")}</Label>
              <Select
                value={constructionType}
                onValueChange={(v) => {
                  setConstructionType(v === "__all__" ? "" : v);
                  setPage(1);
                }}
              >
                <SelectTrigger className="mt-1 h-9">
                  <SelectValue placeholder={t("surveys.filter.allConstructionTypes")} />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all__">
                    {t("surveys.filter.allConstructionTypes")}
                  </SelectItem>
                  {constructionTypes.map((c) => (
                    <SelectItem key={c.code} value={c.code}>
                      {c.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope>
              <Label className="text-xs">{t("surveys.field.status")}</Label>
              <Select
                value={statusFilter || "__all__"}
                onValueChange={(v) => {
                  setStatusFilter(v === "__all__" ? "" : (v as SurveyStatus));
                  setPage(1);
                }}
              >
                <SelectTrigger className="mt-1 h-9">
                  <SelectValue placeholder={t("surveys.filter.allStatuses")} />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all__">{t("surveys.filter.allStatuses")}</SelectItem>
                  {SURVEY_STATUSES.map((s) => (
                    <SelectItem key={s} value={s}>
                      {t(`surveys.status.${s}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope>
              <div className="flex items-center gap-1">
                <Label className="text-xs">{t("surveys.field.driveStatus")}</Label>
                <DriveStatusHelp />
              </div>
              <Select
                value={driveStatus}
                onValueChange={(v) => {
                  setDriveStatus(v === "__all__" ? "" : (v as SurveyDriveSyncStatus));
                  setPage(1);
                }}
              >
                <SelectTrigger className="mt-1 h-9">
                  <SelectValue placeholder={t("surveys.filter.allDriveStatuses")} />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all__">{t("surveys.filter.allDriveStatuses")}</SelectItem>
                  {SURVEY_DRIVE_STATUSES.map((s) => (
                    <SelectItem key={s} value={s}>
                      {t(`surveys.driveStatus.${s}`)}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </FieldScope>
            {canPickSurveyor && surveyorOptions.length > 0 ? (
              <FieldScope>
                <Label className="text-xs">{t("surveys.field.surveyor")}</Label>
                <SearchableSelect
                  className="mt-1"
                  value={surveyorUserId != null ? String(surveyorUserId) : ""}
                  onChange={(v) => {
                    setSurveyorUserId(v ? Number(v) : null);
                    setPage(1);
                  }}
                  options={[
                    { value: "", label: t("surveys.filter.allSurveyors") },
                    ...surveyorOptions,
                  ]}
                  placeholder={t("surveys.filter.allSurveyors")}
                />
              </FieldScope>
            ) : null}
            {projectOptions.length > 0 ? (
              <FieldScope>
                <Label className="text-xs">{t("surveys.field.linkedProject")}</Label>
                <SearchableSelect
                  className="mt-1"
                  value={linkedProjectId != null ? String(linkedProjectId) : ""}
                  onChange={(v) => {
                    setLinkedProjectId(v ? Number(v) : null);
                    setPage(1);
                  }}
                  options={[
                    { value: "", label: t("surveys.filter.allProjects") },
                    ...projectOptions,
                  ]}
                  placeholder={t("surveys.filter.allProjects")}
                />
              </FieldScope>
            ) : null}
            <FieldScope>
              <Label className="text-xs">{t("surveys.filter.dateFrom")}</Label>
              <Input
                type="date"
                className="mt-1 h-9"
                value={toDateInputValue(dateFrom)}
                onChange={(e) => {
                  setDateFrom(e.target.value);
                  setPage(1);
                }}
              />
            </FieldScope>
            <FieldScope>
              <Label className="text-xs">{t("surveys.filter.dateTo")}</Label>
              <Input
                type="date"
                className="mt-1 h-9"
                value={toDateInputValue(dateTo)}
                onChange={(e) => {
                  setDateTo(e.target.value);
                  setPage(1);
                }}
              />
            </FieldScope>
          </div>
          <div className="mt-3 flex flex-wrap items-center gap-2">
            <Button variant="outline" size="sm" onClick={() => void fetchList()} disabled={loading}>
              <RefreshCcw className={cn("mr-1 h-4 w-4", loading && "animate-spin")} />
              {t("common.refresh")}
            </Button>
            <Button variant="ghost" size="sm" onClick={resetFilters} disabled={loading}>
              {t("common.reset")}
            </Button>
            <AdminExportButton
              onClick={() => void exportSurveys()}
              disabled={total === 0 || exporting}
              label={exporting ? t("common.exporting") : undefined}
              className="h-9"
            />
            <span className="ml-auto text-xs text-muted-foreground">
              {t("surveys.total").replace("{count}", String(total))}
            </span>
          </div>
        </section>

        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => void fetchList()} />
        ) : rows.length === 0 ? (
          <div className="rounded-md border border-dashed p-10 text-center text-sm text-muted-foreground">
            <p>{hasActiveFilter ? t("surveys.emptyFiltered") : t("surveys.empty")}</p>
            {hasActiveFilter ? (
              <Button variant="outline" size="sm" className="mt-3" onClick={resetFilters}>
                {t("common.reset")}
              </Button>
            ) : null}
          </div>
        ) : (
          <>
            {/* Mobile / tablet card view */}
            <div className="grid gap-3 xl:hidden">
              {rows.map((r) => {
                const canDelete = canManage;
                return (
                  <article
                    key={r.id}
                    className="cursor-pointer rounded-lg border bg-card p-3 shadow-sm hover:bg-muted/70"
                    onClick={() => openDetail(r.id)}
                  >
                    <header className="flex items-start justify-between gap-2">
                      <div className="flex min-w-0 items-start gap-2">
                        <div className="min-w-0">
                          <h3 className="break-words text-sm font-semibold leading-tight">
                            {r.location}
                          </h3>
                          <p className="mt-0.5 text-xs text-muted-foreground">
                            {r.code}
                            {r.constructionTypeLabel ? ` · ${r.constructionTypeLabel}` : ""}
                          </p>
                        </div>
                      </div>
                      <DriveStatusBadge status={r.driveSyncStatus} error={r.driveSyncError} />
                    </header>
                    <dl className="mt-2 grid grid-cols-2 gap-2 text-xs">
                      <div>
                        <dt className="text-muted-foreground">{t("surveys.field.surveyDate")}</dt>
                        <dd className="font-medium">
                          <SurveyWhen survey={r} lang={lang} />
                          <SurveyStatusBadge survey={r} className="mt-1" />
                        </dd>
                      </div>
                      <div>
                        <dt className="text-muted-foreground">{t("surveys.field.surveyor")}</dt>
                        <dd className="font-medium">
                          <SurveyPeople survey={r} />
                        </dd>
                      </div>
                      <div className="col-span-2">
                        <dt className="text-muted-foreground">
                          {t("surveys.field.projectOrOpportunity")}
                        </dt>
                        <dd className="break-words font-medium">
                          {r.linkedProjectName ?? r.linkedOpportunityName ?? "—"}
                        </dd>
                      </div>
                    </dl>
                    {canManage ? (
                      <div
                        className="mt-2 flex justify-end gap-1.5"
                        onClick={(e) => e.stopPropagation()}
                      >
                        <Button variant="ghost" size="sm" onClick={() => void openEdit(r.id)}>
                          <Pencil className="mr-1 h-3.5 w-3.5" />
                          {t("common.edit")}
                        </Button>
                        {canDelete ? (
                          <Button
                            variant="ghost"
                            size="sm"
                            className="text-destructive hover:bg-destructive/10 hover:text-danger-strong"
                            onClick={() => void openDelete(r)}
                          >
                            <Trash2 className="mr-1 h-3.5 w-3.5" />
                            {t("common.delete")}
                          </Button>
                        ) : null}
                      </div>
                    ) : null}
                  </article>
                );
              })}
            </div>

            {/* Desktop table */}
            <div className="hidden overflow-x-auto rounded-lg border border-border bg-card shadow-sm xl:block">
              <table className="min-w-full text-sm">
                <thead className="bg-muted/30 text-left text-xs uppercase tracking-wide text-muted-foreground">
                  <tr>
                    <th className="px-3 py-2">{t("surveys.field.code")}</th>
                    <th className="px-3 py-2">{t("surveys.field.location")}</th>
                    <th className="px-3 py-2">{t("surveys.field.surveyDate")}</th>
                    <th className="min-w-[140px] px-3 py-2">{t("surveys.field.surveyor")}</th>
                    <th className="px-3 py-2">{t("surveys.field.projectOrOpportunity")}</th>
                    <th className="px-3 py-2">
                      <span className="inline-flex items-center gap-1">
                        {t("surveys.field.driveStatus")}
                        <DriveStatusHelp />
                      </span>
                    </th>
                    {canManage ? <th className="px-3 py-2 text-right"></th> : null}
                  </tr>
                </thead>
                <tbody>
                  {rows.map((r) => {
                    const canDelete = canManage;
                    return (
                      <tr
                        key={r.id}
                        className="cursor-pointer border-t align-top hover:bg-muted/60"
                        {...rowAction(() => openDetail(r.id))}
                      >
                        <td className="whitespace-nowrap px-3 py-2 font-mono text-xs">{r.code}</td>
                        <td className="min-w-[200px] px-3 py-2 break-words">
                          <span className="font-medium">{r.location}</span>
                          {r.constructionTypeLabel ? (
                            <span className="block text-xs text-muted-foreground">
                              {r.constructionTypeLabel}
                            </span>
                          ) : null}
                        </td>
                        <td className="whitespace-nowrap px-3 py-2 text-xs">
                          <SurveyWhen survey={r} lang={lang} />
                          <SurveyStatusBadge survey={r} className="mt-1 flex w-fit" />
                        </td>
                        <td className="px-3 py-2 text-xs">
                          <SurveyPeople survey={r} />
                        </td>
                        <td className="min-w-[140px] px-3 py-2 text-xs">
                          {r.linkedProjectName ?? r.linkedOpportunityName ?? "—"}
                        </td>
                        <td className="whitespace-nowrap px-3 py-2">
                          <DriveStatusBadge status={r.driveSyncStatus} error={r.driveSyncError} />
                        </td>
                        {canManage ? (
                          <td
                            className="whitespace-nowrap px-3 py-2 text-right"
                            onClick={(e) => e.stopPropagation()}
                          >
                            <Button
                              aria-label={t("common.edit")}
                              variant="ghost"
                              size="sm"
                              onClick={() => void openEdit(r.id)}
                            >
                              <Pencil className="h-3.5 w-3.5" />
                            </Button>
                            {canDelete ? (
                              <Button
                                aria-label={t("common.delete")}
                                variant="ghost"
                                size="sm"
                                className="text-destructive hover:bg-destructive/10 hover:text-danger-strong"
                                onClick={() => void openDelete(r)}
                              >
                                <Trash2 className="h-3.5 w-3.5" />
                              </Button>
                            ) : null}
                          </td>
                        ) : null}
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>

            {totalPages > 1 ? (
              <div className="flex flex-wrap items-center justify-end gap-2 text-sm">
                <span className="text-xs text-muted-foreground">
                  {t("surveys.paginationLabel")
                    .replace("{page}", String(page))
                    .replace("{totalPages}", String(totalPages))}
                </span>
                <Button
                  size="sm"
                  variant="outline"
                  disabled={page <= 1}
                  onClick={() => setPage(page - 1)}
                >
                  {t("common.prev")}
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  disabled={page >= totalPages}
                  onClick={() => setPage(page + 1)}
                >
                  {t("common.next")}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </div>

      {/* Create / edit dialog (NIH-100). The AC calls for a 3-step wizard; a
          single-form dialog is enough for the current CRUD scope. The wizard +
          media + Drive-sync polling ship in a follow-up alongside NIH-101. */}
      <Dialog
        open={dialogOpen}
        onOpenChange={(v) => (setDialogOpen(v), !v && setEditingDetail(null))}
      >
        <DialogContent className="max-h-[90vh] w-[95vw] max-w-2xl overflow-y-auto sm:w-full">
          <DialogHeader>
            <DialogTitle>{isEdit ? t("surveys.edit") : t("surveys.new")}</DialogTitle>
            <DialogDescription className="text-xs">
              {isEdit && editingDetail
                ? `${editingDetail.code} · ${editingDetail.location}`
                : t("surveys.form.createHint")}
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-3">
            <FieldScope className="space-y-1">
              <Label>{t("surveys.field.location")} *</Label>
              <Input
                value={form.location}
                onChange={(e) => setForm({ ...form, location: e.target.value })}
                placeholder={t("surveys.form.locationPlaceholder")}
              />
            </FieldScope>

            <div className="grid gap-3 md:grid-cols-3">
              <FieldScope className="space-y-1">
                <Label htmlFor="survey-date">{t("surveys.field.surveyDate")} *</Label>
                <Input
                  id="survey-date"
                  type="date"
                  value={toDateInputValue(form.surveyDate)}
                  onChange={(e) =>
                    setForm({
                      ...form,
                      // Persist as UTC midnight so the value round-trips
                      // through .slice(0, 10) without a timezone off-by-one.
                      surveyDate: e.target.value ? `${e.target.value}T00:00:00.000Z` : "",
                    })
                  }
                />
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label htmlFor="survey-time">{t("surveys.field.surveyTime")}</Label>
                <Input
                  id="survey-time"
                  type="time"
                  aria-describedby="survey-time-hint"
                  value={surveyTimeLabel(form.surveyTime) ?? ""}
                  onChange={(e) =>
                    setForm({ ...form, surveyTime: e.target.value ? `${e.target.value}:00` : null })
                  }
                />
                <p id="survey-time-hint" className="text-xs text-muted-foreground">
                  {t("surveys.form.surveyTimeHint")}
                </p>
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.constructionType")}</Label>
                <Select
                  value={form.constructionTypeCode ?? ""}
                  onValueChange={(v) =>
                    setForm({ ...form, constructionTypeCode: v === "__none__" ? null : v })
                  }
                >
                  <SelectTrigger className="h-9">
                    <SelectValue placeholder={t("surveys.form.constructionTypePlaceholder")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="__none__">
                      {t("surveys.form.constructionTypeNone")}
                    </SelectItem>
                    {constructionTypes.map((c) => (
                      <SelectItem key={c.code} value={c.code}>
                        {c.name}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </FieldScope>
            </div>

            {canPickSurveyor && surveyorOptions.length > 0 ? (
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.leadSurveyor")}</Label>
                <SearchableSelect
                  value={form.surveyorUserId != null ? String(form.surveyorUserId) : ""}
                  onChange={(v) => {
                    const lead = v ? Number(v) : null;
                    setForm({
                      ...form,
                      surveyorUserId: lead,
                      // The lead is not also a companion.
                      participantUserIds: (form.participantUserIds ?? []).filter(
                        (id) => id !== lead,
                      ),
                    });
                  }}
                  options={[
                    { value: "", label: t("surveys.form.surveyorNone") },
                    ...surveyorOptions,
                  ]}
                  placeholder={t("surveys.form.surveyorNone")}
                />
              </FieldScope>
            ) : null}

            {canPickSurveyor && users.length > 0 ? (
              <fieldset className="space-y-1" data-testid="survey-participants">
                <legend className="text-sm font-medium">{t("surveys.field.participants")}</legend>
                <p className="text-xs text-muted-foreground">
                  {t("surveys.form.participantsHint")}
                </p>
                <PeopleChecklist
                  people={users
                    .filter((user) => user.id !== form.surveyorUserId)
                    .map((user) => ({ ...user, userId: user.id, name: user.fullName }))}
                  selected={form.participantUserIds ?? []}
                  onChange={(ids) => setForm({ ...form, participantUserIds: ids })}
                />
              </fieldset>
            ) : null}

            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.operationalProject")} *</Label>
                <SearchableSelect
                  value={form.operationalProjectId != null ? String(form.operationalProjectId) : ""}
                  onChange={(v) => setForm({ ...form, operationalProjectId: v ? Number(v) : null })}
                  options={[
                    { value: "", label: t("surveys.form.operationalProjectPlaceholder") },
                    ...operationalProjectOptions,
                  ]}
                  placeholder={t("surveys.form.operationalProjectPlaceholder")}
                />
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.linkedOpportunity")}</Label>
                <SearchableSelect
                  value={form.linkedOpportunityId != null ? String(form.linkedOpportunityId) : ""}
                  onChange={(v) => {
                    const opportunityId = v ? Number(v) : null;
                    const opportunity = opportunities.find((item) => item.id === opportunityId);
                    setForm({
                      ...form,
                      linkedOpportunityId: opportunityId,
                      operationalProjectId:
                        opportunity?.operationalProjectId ?? form.operationalProjectId,
                    });
                    setFormError(null);
                  }}
                  options={[
                    { value: "", label: t("surveys.form.linkedOpportunityNone") },
                    ...opportunities.map((o) => ({ value: String(o.id), label: o.name })),
                  ]}
                  placeholder={t("surveys.form.linkedOpportunityNone")}
                />
              </FieldScope>
            </div>

            <FieldScope className="space-y-1">
              <Label>{t("surveys.field.note")}</Label>
              <Textarea
                rows={3}
                value={form.note ?? ""}
                onChange={(e) => setForm({ ...form, note: e.target.value })}
              />
            </FieldScope>

            {formError ? <p className="text-sm text-destructive">{formError}</p> : null}
          </div>

          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button
              variant="ghost"
              onClick={() => setDialogOpen(false)}
              disabled={saving}
              className="w-full sm:w-auto"
            >
              {t("common.cancel")}
            </Button>
            <Button
              onClick={() => void submitForm()}
              disabled={saving || !canManage}
              className="w-full sm:w-auto"
            >
              {saving && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
              {t(isEdit ? "common.save" : "surveys.new")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <DeletionImpactDialog
        open={deleting != null}
        impact={deleteImpact}
        loading={deleteImpactLoading}
        deleting={busyDelete}
        error={deleteError}
        onOpenChange={(open) => {
          if (!open && !busyDelete) {
            setDeleting(null);
            setDeleteImpact(null);
            setDeleteError(null);
          }
        }}
        onConfirm={confirmDelete}
        onCompleted={completeDelete}
      />
    </AdminLayout>
  );
};

export default AdminSurveys;
