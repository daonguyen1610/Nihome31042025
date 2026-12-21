import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
import api from "@/lib/api";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";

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
  const [search, setSearch] = useState("");
  const term = useDebouncedValue(search.trim());
  const [page, setPage] = useState(1);
  const [result, setResult] = useState<RegisterPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    const controller = new AbortController();
    const query = { page, pageSize, search: term || undefined };
    const run = async () => {
      if (register !== "projects") {
        const { data } = await api.get<RegisterPage>(`/construction/registers/${register}`, {
          params: { ...query, projectId: projectId ?? undefined },
          signal: controller.signal,
        });
        return data;
      }
      const { data } = await adminApi.listOperationalProjects(query);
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
  }, [page, projectId, register, reload, t, term, uiError]);

  function workspaceLink(id: number, recordId?: number) {
    const next = new URLSearchParams(params);
    next.set("projectId", String(id));
    next.delete("browse");
    const recordParam = recordParams[register];
    if (recordParam && recordId != null) next.set(recordParam, String(recordId));
    return `?${next.toString()}`;
  }

  return (
    <section className="space-y-4" data-testid={`construction-register-${register}`}>
      <div className="flex flex-wrap items-center gap-2">
        <Input
          type="search"
          value={search}
          onChange={(event) => {
            setPage(1);
            setSearch(event.target.value);
          }}
          aria-label={t("common.search")}
          placeholder={t("common.search")}
          className="w-full sm:max-w-xs"
        />
        {projectId != null && (
          <Button variant="outline" asChild>
            <Link to={workspaceLink(projectId)}>{t("construction.common.openWorkspace")}</Link>
          </Button>
        )}
      </div>
      {loading ? (
        <PageLoading />
      ) : error ? (
        <PageError message={error} onRetry={() => setReload((value) => value + 1)} />
      ) : result?.items.length ? (
        <ul className="divide-y rounded-xl border bg-card">
          {result.items.map((row) => (
            <li
              key={row.id}
              className="grid gap-1 px-4 py-3 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto] sm:items-center sm:gap-4"
            >
              <Link
                to={
                  register === "contracts"
                    ? `/admin/contracts/${row.id}`
                    : workspaceLink(row.projectId, row.id)
                }
                className="min-w-0 break-words font-medium text-primary hover:underline"
              >
                {row.weekStart
                  ? formatDate(row.weekStart, lang, { timeZone: "UTC" })
                  : [row.code, row.title].filter(Boolean).join(" · ") || row.projectName}
              </Link>
              <span className="break-words text-sm text-muted-foreground">
                {row.projectCode}
                {register !== "projects" ? ` · ${row.projectName}` : ""}
              </span>
              <div className="flex flex-wrap gap-2 text-sm text-muted-foreground">
                {row.status && <span>{t(`${statusPrefixes[register]}.${row.status}`)}</span>}
                {row.updatedAt && (
                  <time dateTime={row.updatedAt}>{formatDate(row.updatedAt, lang)}</time>
                )}
              </div>
            </li>
          ))}
        </ul>
      ) : (
        <PageEmpty message={t("common.noResults")} />
      )}
      {result && (
        <ListPagination
          page={result.page}
          pageSize={result.pageSize}
          total={result.total}
          onPageChange={setPage}
          disabled={loading}
        />
      )}
    </section>
  );
}
