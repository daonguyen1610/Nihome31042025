import { useCallback, useEffect, useMemo, useState } from "react";
import { Link, Outlet } from "react-router-dom";
import {
  Plus,
  Briefcase,
  MapPin,
  Eye,
  CheckCircle2,
  X,
  Pencil,
  Trash2,
  Users,
  Search,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { useI18n } from "@/lib/i18n";
import { useConfirm } from "@/components/ui/confirmation";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { adminApi } from "@/services/adminApi";
import type {
  JobPositionResponse,
  JobApplicationResponse,
  EmploymentTypeResponse,
  RecruitmentDropdownOptionResponse,
} from "@/services/adminApi";
import AdminExportButton from "@/components/admin/AdminExportButton";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Dialog,
  DialogContent,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { createCsvFilename, downloadCsv } from "@/lib/exportCsv";
import { matchesSearch } from "@/lib/utils";
import { formatDate, formatDateTime } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

const EMP_TYPE_KEY_MAP: Record<string, string> = {
  "full-time": "rec.empType.fullTime",
  "part-time": "rec.empType.partTime",
  intern: "rec.empType.intern",
};

const EXPERIENCE_KEY_MAP: Record<string, string> = {
  student: "rec.exp.student",
  junior: "rec.exp.junior",
  mid: "rec.exp.mid",
  senior: "rec.exp.senior",
};

function getEmploymentTypeLabel(
  code: string,
  names: Map<string, string>,
  t: (key: string) => string,
) {
  return names.get(code) ?? (EMP_TYPE_KEY_MAP[code] ? t(EMP_TYPE_KEY_MAP[code]) : code);
}

function getExperienceLabel(code: string, names: Map<string, string>, t: (key: string) => string) {
  return names.get(code) ?? (EXPERIENCE_KEY_MAP[code] ? t(EXPERIENCE_KEY_MAP[code]) : code);
}

const APP_STATUS_STYLES: Record<string, string> = {
  new: "border-info/30 bg-info-soft text-info-strong",
  interview: "border-warning/40 bg-warning-soft text-warning-strong",
  hired: "border-success/40 bg-success-soft text-success-strong",
  rejected: "border-destructive/20 bg-destructive/10 text-destructive",
};

const APP_STATUS_DOT: Record<string, string> = {
  new: "bg-info",
  interview: "bg-warning",
  hired: "bg-success",
  rejected: "bg-destructive",
};

function getErrorMessage(error: unknown) {
  if (error && typeof error === "object" && "response" in error) {
    const r = (error as { response?: { data?: { detail?: string; message?: string } } }).response;
    if (r?.data?.detail) return r.data.detail;
    if (r?.data?.message) return r.data.message;
  }
  return undefined;
}

const AdminRecruitment = () => {
  const { t, lang } = useI18n();
  const confirmAction = useConfirm();
  const { toast } = useToast();

  const [positions, setPositions] = useState<JobPositionResponse[]>([]);
  const [applications, setApplications] = useState<JobApplicationResponse[]>([]);
  const [loadingPositions, setLoadingPositions] = useState(true);
  const [loadingApps, setLoadingApps] = useState(true);
  const [deletingId, setDeletingId] = useState<number | null>(null);
  const [employmentTypes, setEmploymentTypes] = useState<EmploymentTypeResponse[]>([]);
  const [experienceLevels, setExperienceLevels] = useState<RecruitmentDropdownOptionResponse[]>([]);
  const [filterPosition, setFilterPosition] = useState<number | "">("");
  const [filterStatus, setFilterStatus] = useState<string>("");
  const [positionQuery, setPositionQuery] = useState("");
  const [appQuery, setAppQuery] = useState("");
  const [coverLetter, setCoverLetter] = useState<{ name: string; text: string } | null>(null);

  const loadPositions = useCallback(async () => {
    setLoadingPositions(true);
    try {
      const res = await adminApi.getJobPositions(true);
      setPositions(res.data);
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setLoadingPositions(false);
    }
  }, [t, toast]);

  const loadApplications = useCallback(async () => {
    setLoadingApps(true);
    try {
      const res = await adminApi.getJobApplications(
        filterPosition !== "" ? filterPosition : undefined,
        filterStatus || undefined,
      );
      setApplications(res.data);
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    } finally {
      setLoadingApps(false);
    }
  }, [t, toast, filterPosition, filterStatus]);

  useEffect(() => {
    loadPositions();
  }, [loadPositions]);
  useEffect(() => {
    loadApplications();
  }, [loadApplications]);
  useEffect(() => {
    adminApi
      .getEmploymentTypes(true, lang)
      .then((res) => setEmploymentTypes(res.data))
      .catch(() => setEmploymentTypes([]));
  }, [lang]);
  useEffect(() => {
    adminApi
      .getRecruitmentDropdownOptions("experience-level", true, lang)
      .then((res) => setExperienceLevels(res.data))
      .catch(() => setExperienceLevels([]));
  }, [lang]);

  const employmentTypeMap = useMemo(() => {
    return new Map(employmentTypes.map((item) => [item.code, item.name]));
  }, [employmentTypes]);
  const experienceLevelMap = useMemo(() => {
    return new Map(experienceLevels.map((item) => [item.code, item.name]));
  }, [experienceLevels]);

  const filteredPositions = useMemo(() => {
    if (!positionQuery.trim()) return positions;
    return positions.filter(
      (p) =>
        matchesSearch(p.title, positionQuery) ||
        matchesSearch(p.department, positionQuery) ||
        matchesSearch(p.location, positionQuery),
    );
  }, [positions, positionQuery]);

  const filteredApplications = useMemo(() => {
    if (!appQuery.trim()) return applications;
    return applications.filter(
      (a) =>
        matchesSearch(a.candidateName, appQuery) ||
        matchesSearch(a.email, appQuery) ||
        matchesSearch(a.phone, appQuery) ||
        matchesSearch(a.positionTitle, appQuery),
    );
  }, [applications, appQuery]);

  const deletePosition = async (id: number, title: string) => {
    if (!(await confirmAction(t("recruit.deletePositionConfirm").replace("{title}", title))))
      return;
    setDeletingId(id);
    try {
      await adminApi.deleteJobPosition(id);
      toast({ title: t("recruit.deleted"), description: title });
      loadPositions();
      loadApplications();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    } finally {
      setDeletingId(null);
    }
  };

  const updateAppStatus = async (id: number, status: string) => {
    try {
      await adminApi.updateApplicationStatus(id, status);
      setApplications((prev) => prev.map((a) => (a.id === id ? { ...a, status } : a)));
      toast({
        title: t("recruit.updated"),
        description: t(`recruit.status.${status}` as Parameters<typeof t>[0]),
      });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: getErrorMessage(error),
        variant: "destructive",
      });
    }
  };

  const deleteApp = async (id: number) => {
    if (!(await confirmAction(t("recruit.deleteAppConfirm")))) return;
    try {
      await adminApi.deleteApplication(id);
      setApplications((prev) => prev.filter((a) => a.id !== id));
      toast({ title: t("recruit.deleted") });
    } catch {
      toast({ title: t("common.error"), variant: "destructive" });
    }
  };

  // Bulk selection for positions
  const positionVisibleIds = useMemo(() => filteredPositions.map((p) => p.id), [filteredPositions]);
  const {
    selectedIds: posSelectedIds,
    bulkDeleting: posBulkDeleting,
    allVisibleSelected: posAllSelected,
    someVisibleSelected: posSomeSelected,
    toggleAllVisible: posToggleAll,
    toggleOne: posToggleOne,
    clearSelection: posClearSelection,
    handleBulkDelete: posBulkDelete,
  } = useBulkSelection<number>({
    visibleIds: positionVisibleIds,
    deleteOne: (id) => adminApi.deleteJobPosition(id),
    onAfter: async () => {
      await loadPositions();
      await loadApplications();
    },
  });
  useEffect(() => {
    posClearSelection();
  }, [positionQuery, posClearSelection]);

  // Bulk selection for applications
  const appVisibleIds = useMemo(
    () => filteredApplications.map((a) => a.id),
    [filteredApplications],
  );
  const {
    selectedIds: appSelectedIds,
    bulkDeleting: appBulkDeleting,
    allVisibleSelected: appAllSelected,
    someVisibleSelected: appSomeSelected,
    toggleAllVisible: appToggleAll,
    toggleOne: appToggleOne,
    clearSelection: appClearSelection,
    handleBulkDelete: appBulkDelete,
  } = useBulkSelection<number>({
    visibleIds: appVisibleIds,
    deleteOne: (id) => adminApi.deleteApplication(id),
    onAfter: async () => {
      await loadApplications();
    },
  });
  useEffect(() => {
    appClearSelection();
  }, [appQuery, filterPosition, filterStatus, appClearSelection]);

  const activeCount = useMemo(() => positions.filter((p) => p.isActive).length, [positions]);

  const handleExportApplications = () => {
    downloadCsv({
      filename: createCsvFilename("admin-recruitment-applications"),
      columns: [
        { header: "ID", value: "id" },
        { header: t("recruit.candidate"), value: "candidateName" },
        { header: "Email", value: "email" },
        { header: "Phone", value: (row) => row.phone ?? "" },
        { header: t("recruit.position"), value: "positionTitle" },
        {
          header: t("common.status"),
          value: (row) => t(`recruit.status.${row.status}` as Parameters<typeof t>[0]),
        },
        {
          header: t("recruit.experience"),
          value: (row) => (row.experienceYears != null ? String(row.experienceYears) : ""),
        },
        {
          header: t("recruit.appliedOn"),
          value: (row) => formatDateTime(row.appliedAt, "vi-VN"),
        },
        { header: "CV URL", value: (row) => row.cvUrl ?? "" },
        { header: "Cover letter", value: (row) => row.coverLetter ?? "" },
      ],
      rows: applications,
    });
  };

  return (
    <AdminLayout>
      <div className="space-y-6">
        <header className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
          <div>
            <h1 className="text-2xl font-semibold">{t("recruit.title")}</h1>
            <p className="text-xs italic text-muted-foreground">
              {groupNumber(activeCount)} {t("recruit.positions")} {t("recruit.positionsOpen")} ·{" "}
              {groupNumber(applications.length)} {t("recruit.applications")}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2">
            <Button asChild variant="outline">
              <Link to="/admin/recruitment/employment-types">{t("nav.employmentTypes")}</Link>
            </Button>
            <Button asChild>
              <Link to="/admin/recruitment/new">
                <Plus className="mr-1.5 h-4 w-4" /> {t("recruit.postPosition")}
              </Link>
            </Button>
          </div>
        </header>

        {/* ---------- Positions section ---------- */}
        <section className="space-y-3">
          <div className="erp-surface flex flex-col gap-3 rounded-xl p-3.5 sm:flex-row sm:items-end sm:justify-between">
            <div>
              <h2 className="text-lg font-semibold">{t("recruit.positions")}</h2>
              <p className="font-mono text-xs tabular-nums text-muted-foreground">
                {groupNumber(filteredPositions.length)} / {groupNumber(positions.length)}
              </p>
            </div>
            <div className="w-full sm:w-72">
              <Label className="text-xs" htmlFor="position-search">
                {t("common.search")}
              </Label>
              <div className="relative mt-1">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  id="position-search"
                  value={positionQuery}
                  onChange={(e) => setPositionQuery(e.target.value)}
                  placeholder={t("recruit.searchPositionPlaceholder")}
                  className="h-9 pl-9"
                />
              </div>
            </div>
          </div>

          {loadingPositions ? (
            <div className="flex justify-center py-10">
              <div className="h-7 w-7 animate-spin rounded-full border-4 border-primary border-t-transparent" />
            </div>
          ) : filteredPositions.length === 0 ? (
            <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid p-10 text-center text-sm text-muted-foreground">
              <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                <Briefcase className="h-5 w-5 text-primary/70" aria-hidden />
              </div>
              <p>{positions.length === 0 ? t("recruit.noPositions") : t("common.noData")}</p>
              <Button asChild size="sm">
                <Link to="/admin/recruitment/new">
                  <Plus className="mr-1.5 h-4 w-4" /> {t("recruit.postPosition")}
                </Link>
              </Button>
            </div>
          ) : (
            <>
              <BulkActionBar
                selectedCount={posSelectedIds.size}
                bulkDeleting={posBulkDeleting}
                onClear={posClearSelection}
                onBulkDelete={() => void posBulkDelete()}
              />
              <div className="flex items-center gap-2 px-1 text-xs text-muted-foreground">
                <Checkbox
                  checked={posAllSelected ? true : posSomeSelected ? "indeterminate" : false}
                  onCheckedChange={(v) => posToggleAll(v === true)}
                  aria-label={t("common.selectAll")}
                />
                <span>{t("common.selectAll")}</span>
              </div>
              <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
                {filteredPositions.map((p) => (
                  <div
                    key={p.id}
                    className="erp-surface erp-surface-interactive relative flex flex-col rounded-xl p-5"
                  >
                    <div
                      className="absolute top-3 right-3 z-10 rounded-md bg-card/90 p-1 shadow-xs"
                      onClick={(e) => e.stopPropagation()}
                    >
                      <Checkbox
                        checked={posSelectedIds.has(p.id)}
                        onCheckedChange={(v) => posToggleOne(p.id, v === true)}
                        aria-label={`${t("common.selectItem")} · ${p.title}`}
                      />
                    </div>
                    <div className="mb-3 flex items-start justify-between gap-2 pr-8">
                      <div className="flex h-11 w-11 items-center justify-center rounded-xl border border-primary/20 bg-primary/10 text-primary">
                        <Briefcase className="h-5 w-5" strokeWidth={1.75} />
                      </div>
                      <Badge
                        variant="outline"
                        className={cn(
                          "gap-1.5 whitespace-nowrap font-medium",
                          p.isActive
                            ? "border-success/40 bg-success-soft text-success-strong"
                            : "border-border bg-muted text-muted-foreground",
                        )}
                      >
                        <span
                          className={cn(
                            "h-1.5 w-1.5 rounded-full",
                            p.isActive ? "bg-success" : "bg-muted-foreground",
                          )}
                        />
                        {p.isActive ? t("recruit.hiring") : t("recruit.closed")}
                      </Badge>
                    </div>
                    <h3 className="text-base font-semibold">{p.title}</h3>
                    <p className="text-xs text-muted-foreground">{p.department}</p>
                    <div className="mt-2 flex flex-wrap gap-1.5">
                      <Badge variant="outline" className="whitespace-nowrap text-xs">
                        {getEmploymentTypeLabel(p.employmentType, employmentTypeMap, t)}
                      </Badge>
                      <Badge variant="outline" className="whitespace-nowrap text-xs">
                        {getExperienceLabel(p.experienceLevel, experienceLevelMap, t)}
                      </Badge>
                    </div>
                    <div className="mt-auto flex items-center justify-between pt-4 border-t">
                      <span className="flex items-center gap-1.5 text-xs text-muted-foreground">
                        <MapPin className="h-3 w-3" /> {p.location}
                      </span>
                      <span className="flex items-center gap-1 text-xs font-medium text-primary">
                        <Users className="h-3 w-3" /> {groupNumber(p.applicationCount)}{" "}
                        {t("recruit.candidateCount")}
                      </span>
                    </div>
                    <div className="mt-3 flex gap-2">
                      <Button asChild variant="outline" size="sm" className="flex-1">
                        <Link to={`/admin/recruitment/${p.id}/edit`}>
                          <Pencil className="mr-1 h-3.5 w-3.5" /> {t("recruit.edit")}
                        </Link>
                      </Button>
                      <Button
                        variant="outline"
                        size="sm"
                        onClick={() => deletePosition(p.id, p.title)}
                        disabled={deletingId === p.id}
                        className="flex-1 text-destructive hover:text-destructive"
                      >
                        <Trash2 className="mr-1 h-3.5 w-3.5" /> {t("recruit.delete")}
                      </Button>
                    </div>
                  </div>
                ))}
              </div>
            </>
          )}
        </section>

        {/* ---------- Applications section ---------- */}
        <section className="space-y-3">
          <div className="erp-surface flex flex-col gap-3 rounded-xl p-3.5 sm:flex-row sm:flex-wrap sm:items-end">
            <div className="flex-1">
              <h2 className="text-lg font-semibold">{t("recruit.applications")}</h2>
              <p className="font-mono text-xs tabular-nums text-muted-foreground">
                {groupNumber(filteredApplications.length)} / {groupNumber(applications.length)}
              </p>
            </div>
            <div className="min-w-[200px] flex-1">
              <Label className="text-xs" htmlFor="application-search">
                {t("common.search")}
              </Label>
              <div className="relative">
                <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" />
                <Input
                  id="application-search"
                  value={appQuery}
                  onChange={(e) => setAppQuery(e.target.value)}
                  placeholder={t("recruit.searchApplicationPlaceholder")}
                  className="h-9 pl-9"
                />
              </div>
            </div>
            <div className="w-full sm:w-[180px]">
              <Label className="text-xs" htmlFor="filter-position">
                {t("recruit.position")}
              </Label>
              <Select
                value={filterPosition === "" ? "__all" : String(filterPosition)}
                onValueChange={(v) => setFilterPosition(v === "__all" ? "" : Number(v))}
              >
                <SelectTrigger id="filter-position" className="h-9">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all">{t("recruit.allPositions")}</SelectItem>
                  {positions.map((p) => (
                    <SelectItem key={p.id} value={String(p.id)}>
                      {p.title}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="w-full sm:w-[160px]">
              <Label className="text-xs" htmlFor="filter-status">
                {t("common.status")}
              </Label>
              <Select
                value={filterStatus || "__all"}
                onValueChange={(v) => setFilterStatus(v === "__all" ? "" : v)}
              >
                <SelectTrigger id="filter-status" className="h-9">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="__all">{t("recruit.allStatuses")}</SelectItem>
                  <SelectItem value="new">{t("recruit.status.new")}</SelectItem>
                  <SelectItem value="interview">{t("recruit.status.interview")}</SelectItem>
                  <SelectItem value="hired">{t("recruit.status.hired")}</SelectItem>
                  <SelectItem value="rejected">{t("recruit.status.rejected")}</SelectItem>
                </SelectContent>
              </Select>
            </div>
            <div>
              <AdminExportButton
                onClick={handleExportApplications}
                disabled={loadingApps || applications.length === 0}
              />
            </div>
          </div>

          <div className="space-y-2">
            <BulkActionBar
              selectedCount={appSelectedIds.size}
              bulkDeleting={appBulkDeleting}
              onClear={appClearSelection}
              onBulkDelete={() => void appBulkDelete()}
            />
            {loadingApps ? (
              <div className="flex justify-center py-10">
                <div className="h-7 w-7 animate-spin rounded-full border-4 border-primary border-t-transparent" />
              </div>
            ) : filteredApplications.length === 0 ? (
              <div className="flex flex-col items-center gap-3 rounded-xl border border-dashed bg-blueprint-grid p-10 text-center text-sm text-muted-foreground">
                <div className="rounded-full bg-card p-3 shadow-xs ring-1 ring-border/70">
                  <Users className="h-5 w-5 text-primary/70" aria-hidden />
                </div>
                <p>
                  {applications.length === 0 ? t("recruit.noApplications") : t("common.noData")}
                </p>
              </div>
            ) : (
              <>
                {/* Mobile / tablet card view (<lg) */}
                <ul className="grid gap-3 xl:hidden">
                  {filteredApplications.map((a) => (
                    <li key={a.id} className="erp-surface rounded-xl p-3.5">
                      <div className="flex items-start gap-2">
                        <span onClick={(e) => e.stopPropagation()} className="pt-0.5">
                          <Checkbox
                            checked={appSelectedIds.has(a.id)}
                            onCheckedChange={(v) => appToggleOne(a.id, v === true)}
                            aria-label={`${t("common.selectItem")} · ${a.candidateName}`}
                          />
                        </span>
                        <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-primary/10 text-sm font-semibold text-primary">
                          {a.candidateName[0]?.toUpperCase()}
                        </div>
                        <div className="min-w-0 flex-1">
                          <p className="break-words text-sm font-semibold leading-tight">
                            {a.candidateName}
                          </p>
                          <p className="mt-0.5 break-all text-xs text-muted-foreground">
                            {a.email}
                          </p>
                          {a.phone && <p className="text-xs text-muted-foreground">{a.phone}</p>}
                        </div>
                      </div>

                      <dl className="mt-3 grid grid-cols-[auto_1fr] gap-x-3 gap-y-1 text-xs">
                        <dt className="text-muted-foreground">{t("recruit.position")}</dt>
                        <dd className="min-w-0 break-words font-medium">{a.positionTitle}</dd>
                        <dt className="text-muted-foreground">{t("recruit.experience")}</dt>
                        <dd>
                          {a.experienceYears != null
                            ? `${a.experienceYears} ${t("recruit.expYears")}`
                            : "—"}
                        </dd>
                        <dt className="text-muted-foreground">{t("recruit.appliedOn")}</dt>
                        <dd>{formatDate(a.appliedAt, "vi-VN")}</dd>
                      </dl>

                      <div className="mt-3 flex flex-wrap items-center justify-between gap-2 border-t pt-2">
                        <Select value={a.status} onValueChange={(v) => updateAppStatus(a.id, v)}>
                          <SelectTrigger
                            aria-label={t("common.status")}
                            className={cn(
                              "h-7 gap-1.5 rounded-full border px-2.5 text-xs font-medium w-auto min-w-[110px]",
                              APP_STATUS_STYLES[a.status] ?? APP_STATUS_STYLES.new,
                            )}
                          >
                            <span
                              className={cn(
                                "h-1.5 w-1.5 rounded-full",
                                APP_STATUS_DOT[a.status] ?? APP_STATUS_DOT.new,
                              )}
                            />
                            <SelectValue />
                          </SelectTrigger>
                          <SelectContent>
                            <SelectItem value="new">{t("recruit.status.new")}</SelectItem>
                            <SelectItem value="interview">
                              {t("recruit.status.interview")}
                            </SelectItem>
                            <SelectItem value="hired">{t("recruit.status.hired")}</SelectItem>
                            <SelectItem value="rejected">{t("recruit.status.rejected")}</SelectItem>
                          </SelectContent>
                        </Select>
                        <div className="inline-flex items-center gap-1">
                          {a.coverLetter && (
                            <Button
                              variant="ghost"
                              size="icon"
                              title={t("common.view")}
                              aria-label={t("common.view")}
                              onClick={() =>
                                setCoverLetter({ name: a.candidateName, text: a.coverLetter ?? "" })
                              }
                            >
                              <Eye className="h-4 w-4" />
                            </Button>
                          )}
                          {a.cvUrl && (
                            <AdminFilePreview
                              url={a.cvUrl}
                              fileName={`${a.candidateName}-CV`}
                              fetchFile={async () =>
                                (await adminApi.getJobApplicationCv(a.id)).data
                              }
                            />
                          )}
                          <Button
                            variant="ghost"
                            size="icon"
                            onClick={() => deleteApp(a.id)}
                            title={t("recruit.delete")}
                            aria-label={t("recruit.delete")}
                            className="text-destructive hover:text-destructive"
                          >
                            <Trash2 className="h-4 w-4" />
                          </Button>
                        </div>
                      </div>
                    </li>
                  ))}
                </ul>

                {/* Desktop table (lg+) */}
                <div
                  role="region"
                  tabIndex={0}
                  aria-label={t("recruit.applications")}
                  className="erp-surface hidden overflow-x-auto rounded-xl xl:block"
                >
                  <table className="min-w-[900px] w-full divide-y text-sm">
                    <thead className="border-b bg-slate-50/90 text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                      <tr>
                        <th scope="col" className="w-10 px-3 py-2.5 text-left">
                          <Checkbox
                            checked={
                              appAllSelected ? true : appSomeSelected ? "indeterminate" : false
                            }
                            onCheckedChange={(v) => appToggleAll(v === true)}
                            aria-label={t("common.selectAll")}
                          />
                        </th>
                        <th scope="col" className="px-3 py-2.5 text-left">
                          {t("recruit.candidate")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("recruit.position")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("recruit.experience")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("recruit.appliedOn")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-left">
                          {t("common.status")}
                        </th>
                        <th scope="col" className="whitespace-nowrap px-3 py-2.5 text-right">
                          {t("common.actions")}
                        </th>
                      </tr>
                    </thead>
                    <tbody className="divide-y">
                      {filteredApplications.map((a) => (
                        <tr key={a.id} className="group transition-colors hover:bg-muted/40">
                          <td className="px-3 py-3" onClick={(e) => e.stopPropagation()}>
                            <Checkbox
                              checked={appSelectedIds.has(a.id)}
                              onCheckedChange={(v) => appToggleOne(a.id, v === true)}
                              aria-label={`${t("common.selectItem")} · ${a.candidateName}`}
                            />
                          </td>
                          <td className="px-3 py-3">
                            <div className="flex items-center gap-3">
                              <div className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full border border-primary/20 bg-primary/10 text-sm font-semibold text-primary">
                                {a.candidateName[0]?.toUpperCase()}
                              </div>
                              <div>
                                <p className="font-medium text-foreground">{a.candidateName}</p>
                                <p className="font-mono text-xs text-muted-foreground">{a.email}</p>
                                {a.phone && (
                                  <p className="font-mono text-xs text-muted-foreground">
                                    {a.phone}
                                  </p>
                                )}
                              </div>
                            </div>
                          </td>
                          <td className="px-3 py-3 font-medium">{a.positionTitle}</td>
                          <td className="whitespace-nowrap px-3 py-3 text-xs tabular-nums text-muted-foreground">
                            {a.experienceYears != null
                              ? `${a.experienceYears} ${t("recruit.expYears")}`
                              : "—"}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                            {formatDate(a.appliedAt, "vi-VN")}
                          </td>
                          <td className="whitespace-nowrap px-3 py-3">
                            <Select
                              value={a.status}
                              onValueChange={(v) => updateAppStatus(a.id, v)}
                            >
                              <SelectTrigger
                                aria-label={t("common.status")}
                                className={cn(
                                  "h-7 gap-1.5 rounded-full border px-2.5 text-xs font-medium w-auto min-w-[110px]",
                                  APP_STATUS_STYLES[a.status] ?? APP_STATUS_STYLES.new,
                                )}
                              >
                                <span
                                  className={cn(
                                    "h-1.5 w-1.5 rounded-full",
                                    APP_STATUS_DOT[a.status] ?? APP_STATUS_DOT.new,
                                  )}
                                />
                                <SelectValue />
                              </SelectTrigger>
                              <SelectContent>
                                <SelectItem value="new">{t("recruit.status.new")}</SelectItem>
                                <SelectItem value="interview">
                                  {t("recruit.status.interview")}
                                </SelectItem>
                                <SelectItem value="hired">{t("recruit.status.hired")}</SelectItem>
                                <SelectItem value="rejected">
                                  {t("recruit.status.rejected")}
                                </SelectItem>
                              </SelectContent>
                            </Select>
                          </td>
                          <td className="whitespace-nowrap px-3 py-3 text-right">
                            <div className="row-actions-reveal inline-flex items-center gap-0.5">
                              {a.coverLetter && (
                                <Button
                                  variant="ghost"
                                  size="icon"
                                  title={t("common.view")}
                                  aria-label={t("common.view")}
                                  onClick={() =>
                                    setCoverLetter({
                                      name: a.candidateName,
                                      text: a.coverLetter ?? "",
                                    })
                                  }
                                >
                                  <Eye className="h-4 w-4" />
                                </Button>
                              )}
                              {a.cvUrl && (
                                <AdminFilePreview
                                  url={a.cvUrl}
                                  fileName={`${a.candidateName}-CV`}
                                  fetchFile={async () =>
                                    (await adminApi.getJobApplicationCv(a.id)).data
                                  }
                                />
                              )}
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => updateAppStatus(a.id, "interview")}
                                title={t("recruit.status.interview")}
                                aria-label={t("recruit.status.interview")}
                              >
                                <CheckCircle2 className="h-4 w-4" />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => updateAppStatus(a.id, "rejected")}
                                title={t("recruit.status.rejected")}
                                aria-label={t("recruit.status.rejected")}
                              >
                                <X className="h-4 w-4" />
                              </Button>
                              <Button
                                variant="ghost"
                                size="icon"
                                onClick={() => deleteApp(a.id)}
                                title={t("recruit.delete")}
                                aria-label={t("recruit.delete")}
                                className="text-destructive hover:text-destructive"
                              >
                                <Trash2 className="h-4 w-4" />
                              </Button>
                            </div>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </>
            )}
          </div>
        </section>
      </div>
      <Dialog open={coverLetter !== null} onOpenChange={(open) => !open && setCoverLetter(null)}>
        <DialogContent
          className="max-h-[90vh] overflow-y-auto sm:max-w-lg"
          aria-describedby={undefined}
        >
          <DialogHeader>
            <DialogTitle>{coverLetter?.name}</DialogTitle>
          </DialogHeader>
          <p className="whitespace-pre-wrap break-words text-sm">{coverLetter?.text}</p>
          <DialogFooter>
            <Button variant="outline" onClick={() => setCoverLetter(null)}>
              {t("common.close")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
      <Outlet context={{ onSaved: loadPositions }} />
    </AdminLayout>
  );
};

export default AdminRecruitment;
