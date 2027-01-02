import { type ReactNode, useEffect, useState } from "react";
import { isAxiosError } from "axios";
import { Link, useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { Button } from "@/components/ui/button";
import { ProjectBar } from "@/components/admin/ProjectBar";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { adminApi } from "@/services/adminApi";
import { sitePaymentApi } from "@/services/admin/financeApi";
import { myWorkApi } from "@/services/admin/myWorkApi";
import { ConstructionProjectFilterContext } from "./constructionProjectFilterContext";
import { delegatedProjectFrom } from "./constructionProjectSelection";

export interface ConstructionProjectScope {
  projectId: number | null;
  label?: string;
  browse: boolean;
  designProjectId: number | null;
  designProjects: { id: number; projectCode: string; name: string }[];
  delegated?: boolean;
  /** A completed or cancelled project only shows its records. */
  closed?: boolean;
}

export interface ConstructionWorkspaceShellProps {
  title: string;
  description: string;
  children: (scope: ConstructionProjectScope) => ReactNode;
  testId: string;
  touchFriendly?: boolean;
  safetyProjects?: boolean;
  paymentProjects?: boolean;
  showProjectPickerInBrowse?: boolean;
  headerActions?: (scope: ConstructionProjectScope) => ReactNode;
  recordView?: (scope: ConstructionProjectScope, projectLabel: string) => ReactNode;
}

export const constructionRecordKeys = [
  "id",
  "rfiId",
  "voId",
  "requestId",
  "resourceId",
  "dossierId",
  "batchId",
  "planId",
  "taskId",
  "violationId",
];

const allProjects: ConstructionProjectScope = {
  projectId: null,
  browse: true,
  designProjectId: null,
  designProjects: [],
};

export function ConstructionWorkspaceShell({
  title,
  description,
  children,
  testId,
  touchFriendly,
  recordView,
  headerActions,
  safetyProjects = false,
  paymentProjects = false,
  showProjectPickerInBrowse = false,
}: ConstructionWorkspaceShellProps) {
  const uiError = useUiError();
  const { t } = useI18n();
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedId = Number(searchParams.get("projectId"));
  const projectId = Number.isSafeInteger(requestedId) && requestedId > 0 ? requestedId : null;
  const [search, setSearch] = useState("");
  const term = useDebouncedValue(search);
  const [projects, setProjects] = useState<Parameters<typeof ProjectBar>[0]["projects"]>([]);
  const [lookupLoading, setLookupLoading] = useState(true);
  const [lookupError, setLookupError] = useState(false);
  const [reload, setReload] = useState(0);
  const [selection, setSelection] = useState<{
    id: number;
    project: Parameters<typeof ProjectBar>[0]["projects"][number];
    scope: ConstructionProjectScope | null;
    error?: string;
    notFound?: boolean;
  } | null>(null);

  const showsRecord = Boolean(recordView && projectId != null);

  useEffect(() => {
    if (showsRecord) return;
    let active = true;
    setLookupLoading(true);
    setLookupError(false);
    const query = { page: 1, pageSize: 20, search: term.trim() || undefined };
    const loadProjects = paymentProjects
      ? sitePaymentApi.projects().then(({ data }) => ({
          data: {
            items: data.filter((project) =>
              `${project.code} ${project.name}`.toLowerCase().includes(term.trim().toLowerCase()),
            ),
          },
        }))
      : safetyProjects
        ? adminApi.listSafetyProjects(query)
        : adminApi.listOperationalProjects(query);
    void loadProjects
      .then(({ data }) => {
        if (active) setProjects(data.items ?? []);
      })
      .catch(() => {
        if (active) {
          setProjects([]);
          setLookupError(true);
        }
      })
      .finally(() => {
        if (active) setLookupLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reload, term, showsRecord, safetyProjects, paymentProjects]);

  useEffect(() => {
    if (projectId == null) return;
    let active = true;
    setSelection(null);
    const loadProject = paymentProjects
      ? sitePaymentApi.projects().then(({ data }) => {
          const project = data.find((item) => item.id === projectId);
          return {
            data: project && {
              ...project,
              designProjectId: null,
              designProjects: [],
              status: undefined,
            },
          };
        })
      : safetyProjects
        ? adminApi.listSafetyProjects({ projectId, page: 1, pageSize: 1 }).then(({ data }) => ({
            data: data.items[0] && { ...data.items[0], designProjectId: null, designProjects: [] },
          }))
        : adminApi.getOperationalProject(projectId);
    void loadProject
      .then(({ data }) => {
        if (!active) return;
        if (!data) {
          setSelection({
            id: projectId,
            project: { id: projectId, code: "", name: String(projectId) },
            scope: null,
            notFound: true,
            error: t("constructionTasks.projectAccessLost"),
          });
          return;
        }
        setSelection({
          id: projectId,
          project: data,
          scope: {
            projectId,
            label: [data.code, data.name].filter(Boolean).join(" · "),
            browse: false,
            designProjectId: data.designProjectId ?? null,
            closed: data.status === "Completed" || data.status === "Cancelled",
            designProjects: (data.designProjects ?? []).map(({ id, projectCode, name }) => ({
              id,
              projectCode,
              name,
            })),
          },
        });
      })
      .catch(async (cause: unknown) => {
        // An approval link also reaches projects a delegate cannot open directly.
        const waiting = await myWorkApi.approvals().catch(() => ({ data: { items: [] } }));
        if (!active) return;
        const delegated = delegatedProjectFrom(waiting.data.items, projectId);
        setSelection({
          id: projectId,
          project: {
            id: projectId,
            code: delegated?.code ?? "",
            name: delegated
              ? t("delegation.onBehalfOf", { name: delegated.approverName })
              : String(projectId),
          },
          scope: delegated ? { ...allProjects, projectId, browse: false, delegated: true } : null,
          notFound: isAxiosError(cause) && cause.response?.status === 404,
          error: delegated ? undefined : uiError(cause, t("construction.common.projectsLoadError")),
        });
      });
    return () => {
      active = false;
    };
  }, [projectId, reload, safetyProjects, paymentProjects, t, uiError]);

  const selected = selection?.id === projectId ? selection : null;
  const projectOptions = selected
    ? [selected.project, ...projects.filter((project) => project.id !== selected.id)]
    : projects;

  const backToList = new URLSearchParams(searchParams);
  for (const key of constructionRecordKeys) {
    backToList.delete(key);
  }
  backToList.set("browse", "1");

  const browse = projectId == null || searchParams.get("browse") === "1";
  const projectPickerId = `${testId}-project`;
  const pickerSearch = {
    value: search,
    onChange: setSearch,
    loading: lookupLoading || search !== term,
  };

  function selectProject(value: string) {
    setSearch("");
    setSearchParams((current) => {
      const next = new URLSearchParams(current);
      if (value === "all") {
        next.delete("projectId");
        next.delete("browse");
      } else {
        next.set("projectId", value);
        next.set("browse", "1");
      }
      for (const key of [
        "designProjectId",
        "contractId",
        "boqContractId",
        "boqMonth",
        ...constructionRecordKeys,
      ])
        next.delete(key);
      return next;
    });
  }

  if (recordView && projectId != null) {
    return (
      <AdminLayout>
        {selected?.scope ? (
          recordView(
            selected.scope,
            [selected.project.code, selected.project.name].filter(Boolean).join(" · "),
          )
        ) : selected?.error ? (
          <PageError message={selected.error} onRetry={() => setReload((value) => value + 1)} />
        ) : (
          <PageLoading />
        )}
      </AdminLayout>
    );
  }

  return (
    <AdminLayout>
      <div className={cn("space-y-5", touchFriendly && "construction-touch")} data-testid={testId}>
        <PageHeader
          title={title}
          description={description}
          actions={selected?.scope && !browse ? headerActions?.(selected.scope) : undefined}
        />
        {(!browse || showProjectPickerInBrowse) && (
          <ProjectBar
            id={projectPickerId}
            testId={projectPickerId}
            label={t("construction.common.operationalProject")}
            placeholder={t("construction.common.selectProject")}
            allProjectsLabel={t("siteDiary.filter.allProjects")}
            projects={projectOptions}
            selectedProjectId={projectId}
            search={pickerSearch}
            onChange={selectProject}
            actions={
              selected?.scope && constructionRecordKeys.some((key) => searchParams.has(key)) ? (
                <Button variant="outline" asChild>
                  <Link to={`?${backToList.toString()}`}>{t("common.back")}</Link>
                </Button>
              ) : undefined
            }
          />
        )}
        {lookupError && (
          <PageError
            message={t("construction.common.projectsLoadError")}
            onRetry={() => setReload((value) => value + 1)}
          />
        )}

        {browse ? (
          <ConstructionProjectFilterContext.Provider
            value={{
              projectId,
              projects: projectOptions,
              search,
              setSearch,
              select: selectProject,
              loading: pickerSearch.loading,
              testId: projectPickerId,
            }}
          >
            {selected?.error && (
              <PageError message={selected.error} onRetry={() => setReload((value) => value + 1)} />
            )}
            {children({ ...(selected?.scope ?? allProjects), projectId, browse })}
          </ConstructionProjectFilterContext.Provider>
        ) : selected?.scope ? (
          children(selected.scope)
        ) : selected?.error ? (
          <PageError
            message={
              selected.notFound && searchParams.has("taskId")
                ? t("constructionTasks.projectAccessLost")
                : selected.error
            }
            onRetry={() => setReload((value) => value + 1)}
          />
        ) : (
          <PageLoading />
        )}
      </div>
    </AdminLayout>
  );
}
