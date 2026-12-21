import { useContext, useEffect, useState } from "react";
import { Link, useLocation, useSearchParams } from "react-router-dom";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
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
  qs: "construction.status",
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
}

interface RegisterPage {
  items: RegisterItem[];
  total: number;
  page: number;
  pageSize: number;
  statusOptions?: string[];
}

const pageSize = 20;

export function ConstructionRegisterList({
  register,
  projectId,
}: {
  register: Register;
  projectId?: number | null;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [params] = useSearchParams();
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
  const [filters, setFilters] = useState(restoredList?.filters ?? emptyConstructionListFilters);
  const search = filters.search.trim();
  const debouncedSearch = useDebouncedValue(search);
  const term = search ? debouncedSearch : "";
  const [page, setPage] = useState(restoredList?.page ?? 1);
  const [previousProjectId, setPreviousProjectId] = useState(projectId);
  if (projectId !== previousProjectId) {
    setPreviousProjectId(projectId);
    setPage(1);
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
      const { data } = await adminApi.listOperationalProjects({
        ...query,
        projectId: projectId ?? undefined,
        status: query.status as OperationalProjectStatus | undefined,
      });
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
  }, [page, projectId, register, reload, t, term, filters.status, filters.resourceType, uiError]);

  function workspaceLink(id: number, recordId?: number) {
    const next = new URLSearchParams(params);
    next.set("projectId", String(id));
    next.delete("browse");
    const recordParam = recordParams[register];
    if (recordParam && recordId != null) next.set(recordParam, String(recordId));
    return `?${next.toString()}`;
  }

  const recordLabel = t("construction.common.record");
  const projectLabel = t("construction.common.operationalProject");

  function recordTitle(row: RegisterItem) {
    if (row.weekStart) return formatDate(row.weekStart, lang, { timeZone: "UTC" });
    return [row.code, row.title].filter(Boolean).join(" · ") || row.projectName;
  }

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
        resourceTypes={register === "resources" ? ["Material", "Equipment", "Labour"] : undefined}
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
        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
        ) : result?.items.length ? (
          <table role="table" aria-label={recordLabel} className="block w-full text-sm md:table">
            <thead className="hidden border-b bg-workspace/65 text-left text-xs text-muted-foreground md:table-header-group">
              <tr>
                <th scope="col" className="px-4 py-2.5">
                  {recordLabel}
                </th>
                <th scope="col" className="px-4 py-2.5">
                  {projectLabel}
                </th>
                <th scope="col" className="px-4 py-2.5">
                  {t("common.status")}
                </th>
                <th scope="col" className="px-4 py-2.5 text-right">
                  {t("operationalProjects.field.updatedAt")}
                </th>
              </tr>
            </thead>
            <tbody role="rowgroup" className="block divide-y divide-border/80 md:table-row-group">
              {result.items.map((row) => (
                <tr
                  role="row"
                  key={row.id}
                  className="grid grid-cols-[minmax(0,1fr)_auto] gap-1 px-4 py-3 hover:bg-workspace/45 md:table-row"
                >
                  <td role="cell" className="col-span-2 min-w-0 break-words md:px-4 md:py-3">
                    <Link
                      to={
                        register === "contracts"
                          ? `/admin/contracts/${row.id}`
                          : workspaceLink(row.projectId, row.id)
                      }
                      state={
                        register === "resources"
                          ? {
                              constructionList: {
                                register,
                                filters,
                                page: result.page,
                                search: location.search,
                              },
                            }
                          : undefined
                      }
                      className="inline-block min-h-6 font-medium text-foreground underline-offset-4 hover:text-primary hover:underline focus-visible:underline"
                    >
                      {recordTitle(row)}
                    </Link>
                  </td>
                  <td
                    role="cell"
                    className="col-span-2 min-w-0 break-words text-xs text-muted-foreground md:px-4 md:py-3 md:text-sm"
                  >
                    {row.projectCode}
                    {register !== "projects" ? ` · ${row.projectName}` : ""}
                  </td>
                  <td role="cell" className="md:px-4 md:py-3">
                    {row.status && (
                      <ConstructionStatusBadge
                        tone={registerTones[register][row.status] ?? "muted"}
                      >
                        {t(`${statusPrefixes[register]}.${row.status}`)}
                      </ConstructionStatusBadge>
                    )}
                  </td>
                  <td
                    role="cell"
                    className="whitespace-nowrap text-right text-xs tabular-nums text-muted-foreground md:px-4 md:py-3"
                  >
                    {row.updatedAt && (
                      <time dateTime={row.updatedAt}>{formatDate(row.updatedAt, lang)}</time>
                    )}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        ) : (
          <PageEmpty
            message={t(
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
