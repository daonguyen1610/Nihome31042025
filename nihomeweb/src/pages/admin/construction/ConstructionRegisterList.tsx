import { useContext, useEffect, useRef, useState } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import { ListPagination } from "@/components/admin/ListPagination";
import { ProjectRegisterTable } from "@/components/admin/ProjectRegisterTable";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import api from "@/lib/api";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import {
  OPERATIONAL_PROJECT_STATUSES,
  type OperationalProjectStatus,
} from "@/services/admin/types/operationalProjects";
import { contractStatusTone } from "@/lib/contractStatus";
import { operationalProjectStatusTone } from "@/lib/operationalProjectStatus";
import { ConstructionListPanel } from "./ConstructionListPanel";
import { ConstructionProjectFilter } from "./ConstructionProjectFilter";
import { ConstructionProjectFilterContext } from "./constructionProjectFilterContext";
import {
  emptyConstructionListFilters,
  type ConstructionListFilters,
} from "./useConstructionProjectPage";
import {
  HSE_STATUS_TONE,
  MATERIAL_SAMPLE_STATUS_TONE,
  QA_QC_STATUS_TONE,
  RFI_STATUS_TONE,
  SCHEDULE_EXTENSION_STATUS_TONE,
  VARIATION_ORDER_STATUS_TONE,
  REVIEW_STATUS_TONE,
  SITE_SUBMITTAL_STATUS_TONE,
  type StatusTone,
} from "./constructionStatus";
import { ConstructionStatusBadge } from "./constructionUi";

const statusPrefixes = {
  resources: "construction.status",
  rollingPlan: "rollingPlans.status",
  dossiers: "construction.qaQc.status",
  qs: "construction.qs.status",
  hse: "hse.status",
  rfis: "rfis.status",
  variationOrders: "variationOrders.status",
  scheduleExtensions: "scheduleExtension.status",
  materialSamples: "materialSamples.status",
  siteSubmittals: "siteSubmittals.status",
  contracts: "contracts.status",
  projects: "operationalProjects.status",
} as const;

const recordParams: Partial<Record<Register, string>> = {
  rfis: "rfiId",
  hse: "violationId",
  materialSamples: "id",
  siteSubmittals: "id",
  scheduleExtensions: "requestId",
  variationOrders: "voId",
  resources: "resourceId",
  dossiers: "dossierId",
  qs: "batchId",
  rollingPlan: "planId",
};

export type Register = keyof typeof statusPrefixes;

const registerTones: Record<Register, Partial<Record<string, StatusTone>>> = {
  resources: REVIEW_STATUS_TONE,
  qs: REVIEW_STATUS_TONE,
  siteSubmittals: SITE_SUBMITTAL_STATUS_TONE,
  rollingPlan: { open: "info", closed: "muted" },
  dossiers: QA_QC_STATUS_TONE,
  hse: HSE_STATUS_TONE,
  rfis: RFI_STATUS_TONE,
  variationOrders: VARIATION_ORDER_STATUS_TONE,
  scheduleExtensions: SCHEDULE_EXTENSION_STATUS_TONE,
  materialSamples: MATERIAL_SAMPLE_STATUS_TONE,
  projects: operationalProjectStatusTone,
  contracts: contractStatusTone,
};

interface RegisterItem {
  id: number;
  projectId: number;
  projectCode: string;
  projectName: string;
  code?: string;
  title?: string;
  status?: string;
  updatedAt?: string;
  weekStart?: string;
  resource?: {
    type: string;
    lineCount: number;
    needByDate: string | null;
    buyer?: string | null;
    overdue: boolean;
  };
}

interface RegisterPage {
  items: RegisterItem[];
  total: number;
  page: number;
  pageSize: number;
  statusOptions?: string[];
  statusCounts?: Record<string, number>;
}

const pageSize = 20;

export function ConstructionRegisterList({
  register,
  projectId,
  safetyProjects = false,
}: {
  register: Register;
  projectId?: number | null;
  safetyProjects?: boolean;
}) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const canViewSamples = has(ADMIN_PERMS.materialSamples);
  const uiError = useUiError();
  const [params, setSearchParams] = useSearchParams();
  const location = useLocation();
  const projectFilter = useContext(ConstructionProjectFilterContext);
  const restored = (
    location.state as {
      constructionList?: {
        register: Register;
        filters: ConstructionListFilters;
        page: number;
        search: string;
      };
    } | null
  )?.constructionList;
  const restoredList = restored?.register === register ? restored : undefined;
  const urlStatus = params.get("status") ?? "";
  const [filters, setFilters] = useState(
    restoredList?.filters ?? { ...emptyConstructionListFilters, status: urlStatus },
  );
  const previousStatus = useRef(filters.status);
  useEffect(() => {
    if (previousStatus.current === filters.status) return;
    previousStatus.current = filters.status;
    if ((params.get("status") ?? "") === filters.status) return;

    // Clearing the filters can also clear the project picker in the same transition.
    const next = new URLSearchParams(params);
    if (filters.status) next.set("status", filters.status);
    else next.delete("status");
    // The entry keeps the saved list, so browser Back still restores the other filters.
    const saved = restoredList && { ...restoredList, filters, page: 1, search: `?${next}` };
    setSearchParams(next, { replace: true, state: saved && { constructionList: saved } });
  }, [filters, params, restoredList, setSearchParams]);
  const search = filters.search.trim();
  const debouncedSearch = useDebouncedValue(search);
  const term = search ? debouncedSearch : "";
  const [page, setPage] = useState(restoredList?.page ?? 1);
  const [previousProjectId, setPreviousProjectId] = useState(projectId);
  if (projectId !== previousProjectId) {
    setPreviousProjectId(projectId);
    setPage(1);
  }
  // Back and sidebar links change the address without remounting the list.
  const [previousUrlStatus, setPreviousUrlStatus] = useState(urlStatus);
  if (urlStatus !== previousUrlStatus) {
    setPreviousUrlStatus(urlStatus);
    if (urlStatus !== filters.status) {
      setFilters({ ...filters, status: urlStatus });
      setPage(1);
    }
  }
  const [result, setResult] = useState<RegisterPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    const query = {
      page,
      pageSize,
      search: term || undefined,
      status: filters.status || undefined,
    };
    const run = async () => {
      if (register !== "projects") {
        const { data } = await api.get<RegisterPage>(`/construction/registers/${register}`, {
          params: {
            ...query,
            projectId: projectId ?? undefined,
            resourceType: filters.resourceType || undefined,
          },
          signal: controller.signal,
        });
        return data;
      }
      const projectQuery = { ...query, projectId: projectId ?? undefined };
      const { data } = await (safetyProjects
        ? adminApi.listSafetyProjects(projectQuery)
        : adminApi.listOperationalProjects({
            ...projectQuery,
            status: query.status as OperationalProjectStatus | undefined,
          }));
      return {
        ...data,
        items: data.items.map(({ id, code, name, status, updatedAt }) => ({
          id,
          projectId: id,
          projectCode: code,
          projectName: name,
          status,
          updatedAt,
        })),
      };
    };

    setLoading(true);
    setError(null);
    void run()
      .then((data) => {
        if (!controller.signal.aborted) setResult(data);
      })
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) {
          setResult(null);
          setError(uiError(cause, t("construction.common.projectsLoadError")));
        }
      })
      .finally(() => {
        if (!controller.signal.aborted) setLoading(false);
      });
    return () => controller.abort();
  }, [
    page,
    projectId,
    register,
    reload,
    safetyProjects,
    t,
    term,
    filters.status,
    filters.resourceType,
    uiError,
  ]);

  function workspaceLink(id: number, recordId?: number) {
    const next = new URLSearchParams(params);
    next.set("projectId", String(id));
    next.delete("browse");
    const recordParam = recordParams[register];
    if (recordParam && recordId != null) next.set(recordParam, String(recordId));
    return `?${next.toString()}`;
  }

  function recordTitle(row: RegisterItem) {
    if (row.weekStart) return formatDate(row.weekStart, lang, { timeZone: "UTC" });
    return [row.code, row.title].filter(Boolean).join(" · ") || row.projectName;
  }

  const resourceStatusLabel = (status: string) =>
    t(
      status !== "Draft" && status in MATERIAL_SAMPLE_STATUS_TONE
        ? `materialSamples.status.${status}`
        : `construction.status.${status}`,
    );

  return (
    <div data-testid={`construction-register-${register}`}>
      <ConstructionListPanel
        filters={filters}
        onChange={(next) => {
          setPage(1);
          setFilters(next);
        }}
        statuses={
          register === "projects" ? OPERATIONAL_PROJECT_STATUSES : (result?.statusOptions ?? [])
        }
        statusPrefix={statusPrefixes[register]}
        statusLabel={register === "resources" ? resourceStatusLabel : undefined}
        resourceTypes={
          register === "resources"
            ? ["Material", "Equipment", "Labour", ...(canViewSamples ? ["Sample"] : [])]
            : undefined
        }
        projectFilter={<ConstructionProjectFilter compact />}
        clearProject={
          projectId != null && projectFilter ? () => projectFilter.select("all") : undefined
        }
        tools={
          projectId != null && (
            <Button size="sm" variant="outline" asChild>
              <Link to={workspaceLink(projectId)}>{t("construction.common.openWorkspace")}</Link>
            </Button>
          )
        }
        footer={
          result && (
            <ListPagination
              page={result.page}
              pageSize={result.pageSize}
              total={result.total}
              onPageChange={setPage}
              disabled={loading}
            />
          )
        }
      >
        {register === "resources" && result?.statusCounts && (
          <div className="flex flex-wrap gap-2 border-b p-3">
            {Object.entries(result.statusCounts).map(([status, count]) => (
              <Button
                key={status}
                size="sm"
                variant="outline"
                aria-pressed={filters.status === status}
                onClick={() => {
                  setFilters({ ...filters, status: filters.status === status ? "" : status });
                  setPage(1);
                }}
              >
                {resourceStatusLabel(status)} ({count})
              </Button>
            ))}
          </div>
        )}
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
        ) : (
          <ProjectRegisterTable
            register={register}
            rows={result?.items.map((row) => ({ ...row, kind: row.resource?.type })) ?? []}
            record={(row) => (
              <div className="space-y-1">
                <Link
                  to={
                    register === "contracts"
                      ? `/admin/contracts/${row.id}`
                      : row.resource?.type === "Sample"
                        ? `/admin/construction/material-samples?projectId=${row.projectId}&id=${row.id}`
                        : workspaceLink(row.projectId, row.id)
                  }
                  state={
                    register === "resources"
                      ? {
                          constructionList: {
                            register,
                            filters,
                            page: result?.page ?? 1,
                            search: location.search,
                          },
                        }
                      : undefined
                  }
                  className="inline-block min-h-6 font-medium text-foreground underline-offset-4 hover:text-primary hover:underline focus-visible:underline"
                >
                  {recordTitle(row)}
                </Link>
                {row.resource && (
                  <div className="space-y-1 text-xs text-muted-foreground">
                    <p>
                      {t(`construction.resource.type.${row.resource.type}`)} ·{" "}
                      {t("construction.resource.lineCount")}: {row.resource.lineCount}
                    </p>
                    {row.resource.needByDate && (
                      <p>
                        {t(
                          row.resource.type === "Sample"
                            ? "materialSamples.field.sampleNeededOn"
                            : "construction.resource.needBy",
                        )}
                        : {formatDate(row.resource.needByDate, lang, { timeZone: "UTC" })}
                      </p>
                    )}
                    <p>
                      {t("construction.resource.procurementUser")}: {row.resource.buyer ?? "—"}
                    </p>
                    {row.resource.overdue && (
                      <p className="text-warning-strong">
                        {t(
                          row.resource.type === "Sample"
                            ? "materialSamples.sampleOverdue"
                            : "construction.resource.overdue",
                        )}
                      </p>
                    )}
                  </div>
                )}
              </div>
            )}
            status={(row) =>
              row.status && (
                <ConstructionStatusBadge
                  tone={
                    (row.resource?.type === "Sample" &&
                      registerTones.materialSamples[row.status]) ||
                    registerTones[register][row.status] ||
                    "muted"
                  }
                >
                  {row.resource?.type === "Sample"
                    ? t(`materialSamples.status.${row.status}`)
                    : t(`${statusPrefixes[register]}.${row.status}`)}
                </ConstructionStatusBadge>
              )
            }
            emptyMessage={t(
              projectId != null || filters.search || filters.status || filters.resourceType
                ? "construction.common.emptyFiltered"
                : "common.noResults",
            )}
          />
        )}
      </ConstructionListPanel>
    </div>
  );
}
