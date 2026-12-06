import { useUiError } from "@/hooks/useUiError";
import { collectLookupPages } from "@/lib/pagination";
import { ReactNode, useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { cn } from "@/lib/utils";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { Badge } from "@/components/ui/badge";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useI18n } from "@/lib/i18n";
import { operationalProjectStatusClass } from "@/lib/operationalProjectStatus";
import { adminApi, type OperationalProjectListItemResponse } from "@/services/adminApi";
import { selectAccessibleProjectId } from "./constructionProjectSelection";

export interface ConstructionProjectScope {
  projectId: number;
  designProjectId: number | null;
  designProjects: { id: number; projectCode: string; name: string }[];
}

interface ConstructionWorkspaceShellProps {
  title: string;
  description: string;
  children: (scope: ConstructionProjectScope) => ReactNode;
  testId: string;
  touchFriendly?: boolean;
}

export function ConstructionWorkspaceShell({
  title,
  description,
  children,
  testId,
  touchFriendly,
}: ConstructionWorkspaceShellProps) {
  const uiError = useUiError();
  const { t } = useI18n();
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedProjectId = Number(searchParams.get("projectId"));
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reloadKey, setReloadKey] = useState(0);
  const [scope, setScope] = useState<ConstructionProjectScope | null>(null);
  const [scopeError, setScopeError] = useState<string | null>(null);

  const selectedProjectId = selectAccessibleProjectId(requestedProjectId, projects);
  const selectedProject = projects.find((project) => project.id === selectedProjectId);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void collectLookupPages((page) => adminApi.listOperationalProjects({ pageSize: 200, page }))
      .then(({ data }) => {
        if (!active) return;
        const items = [...data.items];
        setProjects(items);
        const next = selectAccessibleProjectId(requestedProjectId, items);
        if (next != null && next !== requestedProjectId) {
          setSearchParams(
            (current) => {
              const params = new URLSearchParams(current);
              params.set("projectId", String(next));
              return params;
            },
            { replace: true },
          );
        }
      })
      .catch((cause) => {
        if (active) setError(uiError(cause, t("construction.common.projectsLoadError")));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reloadKey, requestedProjectId, setSearchParams, t, uiError]);

  useEffect(() => {
    if (selectedProjectId == null) {
      setScope(null);
      return;
    }
    let active = true;
    setScope(null);
    setScopeError(null);
    void adminApi
      .getOperationalProject(selectedProjectId)
      .then(({ data }) => {
        if (!active) return;
        setScope({
          projectId: selectedProjectId,
          designProjectId: data.designProjectId ?? null,
          designProjects: (data.designProjects ?? []).map((project) => ({
            id: project.id,
            projectCode: project.projectCode,
            name: project.name,
          })),
        });
      })
      .catch((cause) => {
        if (active) setScopeError(uiError(cause, t("construction.common.projectsLoadError")));
      });
    return () => {
      active = false;
    };
  }, [reloadKey, selectedProjectId, t, uiError]);

  return (
    <AdminLayout>
      <div className={cn("space-y-5", touchFriendly && "construction-touch")} data-testid={testId}>
        <PageHeader title={title} description={description} />
        <div className="flex flex-col gap-4 rounded-lg border bg-card p-4 lg:flex-row lg:items-end lg:gap-6">
          <div className="w-full min-w-0 space-y-1.5 lg:w-[26rem] lg:shrink-0">
            <Label htmlFor={`${testId}-project`}>
              {t("construction.common.operationalProject")}
            </Label>
            <SearchableSelect
              id={`${testId}-project`}
              data-testid={`${testId}-project`}
              ariaLabel={t("construction.common.operationalProject")}
              value={selectedProjectId == null ? "" : String(selectedProjectId)}
              onChange={(value) =>
                setSearchParams((current) => {
                  const next = new URLSearchParams(current);
                  next.set("projectId", value);
                  next.delete("designProjectId");
                  // These filters point at records under the project being
                  // left behind, so they would hide the new project's rows.
                  next.delete("contractId");
                  return next;
                })
              }
              options={projects.map((project) => ({
                value: String(project.id),
                label: `${project.code} · ${project.name}`,
              }))}
              placeholder={t("construction.common.selectProject")}
              searchPlaceholder={t("common.search")}
              disabled={loading || projects.length === 0}
              className="h-auto min-h-11 whitespace-normal py-2 text-left [&>span>span]:whitespace-normal [&>span>span]:break-words [&>span>span]:overflow-visible"
            />
          </div>
          {selectedProject && (
            <>
              <div className="flex items-center lg:min-h-11">
                <Badge
                  variant="outline"
                  className={operationalProjectStatusClass[selectedProject.status]}
                >
                  {t(`operationalProjects.status.${selectedProject.status}`)}
                </Badge>
              </div>
              <dl className="grid min-w-0 grid-cols-1 gap-x-6 gap-y-3 sm:grid-cols-2 lg:flex-1">
                <div className="min-w-0">
                  <dt className="text-xs text-muted-foreground">
                    {t("operationalProjects.field.customer")}
                  </dt>
                  <dd className="break-words text-sm">{selectedProject.customerName}</dd>
                </div>
                {selectedProject.projectManagerName && (
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">
                      {t("operationalProjects.field.manager")}
                    </dt>
                    <dd className="break-words text-sm">{selectedProject.projectManagerName}</dd>
                  </div>
                )}
              </dl>
            </>
          )}
        </div>

        {loading ? (
          <PageLoading />
        ) : error ? (
          <PageError message={error} onRetry={() => setReloadKey((value) => value + 1)} />
        ) : projects.length === 0 ? (
          <PageEmpty message={t("construction.common.noProjects")} />
        ) : selectedProjectId == null || (!scope && !scopeError) ? (
          <PageLoading />
        ) : scopeError ? (
          <PageError message={scopeError} onRetry={() => setReloadKey((value) => value + 1)} />
        ) : scope ? (
          children(scope)
        ) : null}
      </div>
    </AdminLayout>
  );
}
