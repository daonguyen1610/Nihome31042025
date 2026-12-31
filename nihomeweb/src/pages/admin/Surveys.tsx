import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { collectLookupPages, emptyLookup } from "@/lib/pagination";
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
} from "lucide-react";
import {
  ArchivedBadge,
  RecordArchiveActions,
  RecordArchiveInfo,
  RecordArchiveViews,
} from "@/components/admin/RecordArchive";
import { surveyArchiveApi } from "@/services/admin/recordArchiveApi";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useListExport } from "@/hooks/useListExport";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { SurveyProject } from "@/components/admin/SurveyProject";
import { PeopleChecklist } from "@/components/admin/PeopleChecklist";
import { cn, rowAction } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { PageHeader, ListPanel } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading, PageNoMatches } from "@/components/PageState";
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
import { SURVEY_DRIVE_STATUS_STYLES as DRIVE_STATUS_BADGE } from "@/lib/crmStatusStyles";

// ------------------------------- helpers -------------------------------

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
      {status === "Syncing" && <Icon className="h-3 w-3 animate-spin" />}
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
  const canViewOpportunities = has(ADMIN_PERMS.opportunities);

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
  const [archived, setArchived] = useState(false);
  const [page, setPage] = useState(1);
  const [filtersOpen, setFiltersOpen] = useState(false);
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
          canViewOpportunities
            ? collectLookupPages((page) =>
                adminApi.listOpportunities({ pageSize: 200, page }),
              ).catch(emptyLookup)
            : emptyLookup(),
        ]);
        if (cancelled) return;
        setConstructionTypes((ctResp.data ?? []).filter((o) => o.isActive));
        const projectRows = Array.isArray(projResp.data) ? projResp.data : [];
        setProjects(
          projectRows.map((project) => ({
            id: project.id,
            name: project.name ?? "—",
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
                  fullName: u.fullName ?? u.email ?? "—",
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
  }, [canPickSurveyor, canViewOpportunities, lang]);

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
      const { data } = await adminApi.listSurveys({ ...listFilters, archived, page, pageSize });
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
  }, [startListRequest, archived, page, listFilters, uiError, toast, t]);

  useEffect(() => {
    void fetchList();
  }, [fetchList]);

  const { exporting, exportList } = useListExport();
  const exportSurveys = () =>
    exportList<SurveyListItemResponse>({
      filename: "surveys",
      loadPage: (nextPage) =>
        adminApi.listSurveys({ ...listFilters, archived, page: nextPage, pageSize: 100 }),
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
          header: t("surveys.field.customer"),
          value: (r) => r.customerName ?? "",
        },
        {
          header: t("surveys.field.operationalProject"),
          value: (r) => r.operationalProjectName ?? "",
        },
        {
          header: t("surveys.field.linkedOpportunity"),
          value: (r) => r.linkedOpportunityName ?? "",
        },
        {
          header: t("surveys.field.driveStatus"),
          value: (r) => t(`surveys.driveStatus.${r.driveSyncStatus}`),
        },
      ],
    });

  const hasActiveFilter =
    search.trim().length > 0 ||
    constructionType !== "" ||
    surveyorUserId != null ||
    linkedProjectId != null ||
    driveStatus !== "" ||
    statusFilter !== "" ||
    dateFrom !== "" ||
    dateTo !== "";

  const filterCount = [
    constructionType,
    statusFilter,
    driveStatus,
    surveyorUserId,
    linkedProjectId,
    dateFrom,
    dateTo,
  ].filter(Boolean).length;

  const surveyorOptions = useMemo(() => users.map((u) => personOption(u, t)), [users, t]);
  const projectOptions = useMemo(
    () => projects.map((p) => ({ value: String(p.id), label: p.name })),
    [projects],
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
  const [customerChoice, setCustomerChoice] = useState<string | null>(null);
  const formProject = operationalProjects.find((item) => item.id === form.operationalProjectId);
  const formOpportunity = opportunities.find((item) => item.id === form.linkedOpportunityId);
  // A survey can be editable even when its project is outside the project list.
  const unlistedProject =
    editingDetail &&
    !operationalProjects.some((project) => project.id === editingDetail.operationalProjectId)
      ? editingDetail
      : null;
  const existingCustomer = unlistedProject?.customerName
    ? String(unlistedProject.customerId ?? "current")
    : null;
  const customerValue =
    customerChoice ??
    String(formProject?.customerId ?? existingCustomer ?? formOpportunity?.customerId ?? "");
  const customers = new Map(
    operationalProjects.map((project) => [String(project.customerId), project.customerName]),
  );
  if (existingCustomer && unlistedProject?.customerName) {
    customers.set(existingCustomer, unlistedProject.customerName);
  }
  if (formOpportunity?.customerName && !customers.has(String(formOpportunity.customerId))) {
    customers.set(String(formOpportunity.customerId), formOpportunity.customerName);
  }
  const operationalProjectOptions = operationalProjects
    .filter((project) => String(project.customerId) === customerValue)
    .map((project) => ({ value: String(project.id), label: `${project.code} · ${project.name}` }));
  if (unlistedProject && customerValue === existingCustomer) {
    operationalProjectOptions.unshift({
      value: String(unlistedProject.operationalProjectId),
      label: unlistedProject.operationalProjectName ?? "—",
    });
  }
  const [saving, setSaving] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const isEdit = !!editingDetail;

  const openCreate = () => {
    setEditingDetail(null);
    setCustomerChoice(null);
    setForm(emptyForm());
    setFormError(null);
    setDialogOpen(true);
  };

  const openEdit = async (id: number) => {
    setSaving(true);
    try {
      const { data } = await adminApi.getSurvey(id);
      if (data.archivedAt) {
        openDetail(id);
        return;
      }
      setEditingDetail(data);
      setCustomerChoice(null);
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
    if (!form.operationalProjectId) {
      setFormError(t("surveys.form.operationalProjectRequired"));
      return;
    }
    if (
      formOpportunity?.operationalProjectId != null &&
      formOpportunity.operationalProjectId !== form.operationalProjectId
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

  const renderArchiveActions = (r: SurveyListItemResponse) => (
    <RecordArchiveActions
      record={r}
      name={r.location}
      api={surveyArchiveApi}
      {...r.archiveActions}
      showArchivedInfo={false}
      onChanged={() => void fetchList()}
    />
  );

  // ----------------------------- render -----------------------------

  return (
    <AdminLayout>
      <div className="space-y-4">
        <PageHeader
          title={t("surveys.title")}
          count={total}
          description={t("surveys.subtitle")}
          actions={
            <>
              <Button
                aria-label={t("common.refresh")}
                variant="outline"
                onClick={() => void fetchList()}
                disabled={loading}
              >
                <RefreshCcw className={cn("h-4 w-4", loading && "animate-spin")} />
              </Button>
              <AdminExportButton
                onClick={() => void exportSurveys()}
                disabled={total === 0 || exporting}
                label={exporting ? t("common.exporting") : undefined}
              />
              {canManage && !archived && (
                <Button onClick={openCreate}>
                  <Plus className="mr-2 h-4 w-4" />
                  {t("surveys.new")}
                </Button>
              )}
            </>
          }
        />

        <RecordArchiveViews
          archived={archived}
          onChange={(next) => {
            setPage(1);
            setArchived(next);
          }}
        />
        <ListPanel
          search={
            <div className="relative">
              <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
              <Input
                aria-label={t("surveys.filter.search")}
                className="pl-9"
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setPage(1);
                }}
                placeholder={t("surveys.filter.search")}
              />
            </div>
          }
          filterCount={filterCount}
          filtersOpen={filtersOpen}
          onFiltersOpenChange={setFiltersOpen}
          onClear={hasActiveFilter ? resetFilters : undefined}
          filters={
            <>
              <FieldScope>
                <Label className="text-xs">{t("surveys.field.constructionType")}</Label>
                <Select
                  value={constructionType}
                  onValueChange={(v) => {
                    setConstructionType(v === "__all__" ? "" : v);
                    setPage(1);
                  }}
                >
                  <SelectTrigger className="mt-1">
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
                  <SelectTrigger className="mt-1">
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
                  <SelectTrigger className="mt-1">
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
                  className="mt-1"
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
                  className="mt-1"
                  value={toDateInputValue(dateTo)}
                  onChange={(e) => {
                    setDateTo(e.target.value);
                    setPage(1);
                  }}
                />
              </FieldScope>
            </>
          }
          footer={
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={total}
              onPageChange={setPage}
              disabled={loading}
            />
          }
        >
          {loading ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={() => void fetchList()} />
          ) : rows.length === 0 ? (
            hasActiveFilter ? (
              <PageNoMatches onClear={resetFilters} />
            ) : (
              <PageEmpty
                message={t(archived ? "recordArchive.empty" : "surveys.empty")}
                action={
                  canManage &&
                  !archived && (
                    <Button variant="outline" size="sm" onClick={openCreate}>
                      {t("surveys.new")}
                    </Button>
                  )
                }
              />
            )
          ) : (
            <>
              {/* Mobile / tablet card view */}
              <div className="divide-y xl:hidden">
                {rows.map((r) => {
                  return (
                    <article
                      key={r.id}
                      className="cursor-pointer p-3 hover:bg-muted/60"
                      onClick={() => openDetail(r.id)}
                    >
                      <header className="flex items-start justify-between gap-2">
                        <div className="flex min-w-0 items-start gap-2">
                          <div className="min-w-0">
                            <h3 className="break-words text-sm font-semibold leading-tight">
                              {r.location}
                            </h3>
                            <ArchivedBadge record={r} />
                            <RecordArchiveInfo record={r} />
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
                            {t("surveys.field.customer")} / {t("surveys.field.operationalProject")}
                          </dt>
                          <dd className="break-words font-medium">
                            <SurveyProject survey={r} />
                          </dd>
                        </div>
                      </dl>
                      <div
                        className="mt-2 flex flex-wrap justify-end gap-1.5"
                        onClick={(e) => e.stopPropagation()}
                      >
                        {canManage && !r.archivedAt && (
                          <Button variant="ghost" size="sm" onClick={() => void openEdit(r.id)}>
                            <Pencil className="mr-1 h-3.5 w-3.5" />
                            {t("common.edit")}
                          </Button>
                        )}
                        {renderArchiveActions(r)}
                      </div>
                    </article>
                  );
                })}
              </div>

              {/* Desktop table */}
              <div className="hidden overflow-x-auto xl:block">
                <table className="min-w-full text-sm">
                  <thead className="bg-muted/30 text-left text-xs text-muted-foreground">
                    <tr>
                      <th className="px-3 py-2">{t("surveys.field.code")}</th>
                      <th className="px-3 py-2">{t("surveys.field.location")}</th>
                      <th className="px-3 py-2">{t("surveys.field.surveyDate")}</th>
                      <th className="min-w-[140px] px-3 py-2">{t("surveys.field.surveyor")}</th>
                      <th className="min-w-[180px] px-3 py-2">
                        {t("surveys.field.customer")} / {t("surveys.field.operationalProject")}
                      </th>
                      <th className="px-3 py-2">
                        <span className="inline-flex items-center gap-1">
                          {t("surveys.field.driveStatus")}
                          <DriveStatusHelp />
                        </span>
                      </th>
                      <th className="px-3 py-2 text-right">{t("common.actions")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {rows.map((r) => {
                      return (
                        <tr
                          key={r.id}
                          className="cursor-pointer border-t align-top hover:bg-muted/60"
                          {...rowAction(() => openDetail(r.id))}
                        >
                          <td className="whitespace-nowrap px-3 py-2 font-mono text-xs">
                            {r.code}
                          </td>
                          <td className="min-w-[200px] px-3 py-2 break-words">
                            <span className="font-medium">{r.location}</span>
                            <ArchivedBadge record={r} />
                            <RecordArchiveInfo record={r} />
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
                          <td className="min-w-[180px] px-3 py-2 text-xs">
                            <SurveyProject survey={r} />
                          </td>
                          <td className="whitespace-nowrap px-3 py-2">
                            <DriveStatusBadge status={r.driveSyncStatus} error={r.driveSyncError} />
                          </td>
                          <td
                            className="whitespace-nowrap px-3 py-2 text-right"
                            onClick={(e) => e.stopPropagation()}
                          >
                            {canManage && !r.archivedAt && (
                              <Button
                                aria-label={t("common.edit")}
                                variant="ghost"
                                size="sm"
                                onClick={() => void openEdit(r.id)}
                              >
                                <Pencil className="h-3.5 w-3.5" />
                              </Button>
                            )}
                            {renderArchiveActions(r)}
                          </td>
                        </tr>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </ListPanel>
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
                : t("surveys.form.createHintProjectRequired")}
            </DialogDescription>
          </DialogHeader>

          <div className="space-y-3">
            <div className="grid gap-3 md:grid-cols-2">
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.customer")} *</Label>
                <SearchableSelect
                  value={customerValue}
                  required
                  onChange={(value) => {
                    if (value === customerValue) return;
                    setCustomerChoice(value);
                    setForm((current) => ({
                      ...current,
                      operationalProjectId: null,
                      linkedOpportunityId: null,
                    }));
                    setFormError(null);
                  }}
                  options={Array.from(customers, ([value, label]) => ({ value, label }))}
                  searchPlaceholder={t("common.search")}
                  placeholder={t("operationalProjects.selectCustomer")}
                />
              </FieldScope>
              <FieldScope className="space-y-1">
                <Label>{t("surveys.field.operationalProject")} *</Label>
                <SearchableSelect
                  value={form.operationalProjectId != null ? String(form.operationalProjectId) : ""}
                  required
                  disabled={!customerValue}
                  onChange={(value) => {
                    setForm((current) => ({ ...current, operationalProjectId: Number(value) }));
                    setFormError(null);
                  }}
                  options={operationalProjectOptions}
                  placeholder={t("surveys.form.operationalProjectPlaceholder")}
                />
              </FieldScope>
            </div>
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
                    ...opportunities
                      .filter(
                        (o) =>
                          o.id === form.linkedOpportunityId ||
                          (o.stage !== "Lost" &&
                            (!customerValue || String(o.customerId) === customerValue) &&
                            (form.operationalProjectId == null ||
                              o.operationalProjectId === form.operationalProjectId)),
                      )
                      .map((o) => ({ value: String(o.id), label: o.name })),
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
    </AdminLayout>
  );
};

export default AdminSurveys;
