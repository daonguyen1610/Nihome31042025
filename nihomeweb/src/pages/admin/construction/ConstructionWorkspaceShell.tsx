import { type ReactNode, useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageError, PageLoading } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { adminApi, type OperationalProjectListItemResponse } from "@/services/adminApi";
import { myWorkApi } from "@/services/admin/myWorkApi";
import { delegatedProjectFrom } from "./constructionProjectSelection";

export interface ConstructionProjectScope {
  projectId: number | null;
  browse: boolean;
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
}: ConstructionWorkspaceShellProps) {
  const uiError = useUiError();
  const { t } = useI18n();
  const [searchParams, setSearchParams] = useSearchParams();
  const requestedId = Number(searchParams.get("projectId"));
  const projectId = Number.isSafeInteger(requestedId) && requestedId > 0 ? requestedId : null;
  const [search, setSearch] = useState("");
  const term = useDebouncedValue(search);
  const [projects, setProjects] = useState<OperationalProjectListItemResponse[]>([]);
  const [lookupLoading, setLookupLoading] = useState(true);
  const [lookupError, setLookupError] = useState(false);
  const [reload, setReload] = useState(0);
  const [selection, setSelection] = useState<{
    id: number;
    label: string;
    scope: ConstructionProjectScope | null;
    error?: string;
  } | null>(null);

  useEffect(() => {
    let active = true;
    setLookupLoading(true);
    setLookupError(false);
    void adminApi
      .listOperationalProjects({ page: 1, pageSize: 20, search: term.trim() || undefined })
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
  }, [reload, term]);

  useEffect(() => {
    if (projectId == null) return;
    let active = true;
    setSelection(null);
    void adminApi
      .getOperationalProject(projectId)
      .then(({ data }) => {
        if (!active) return;
        setSelection({
          id: projectId,
          label: `${data.code} · ${data.name}`,
          scope: {
            projectId,
            browse: false,
            designProjectId: data.designProjectId ?? null,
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
          label: delegated
            ? `${delegated.code} · ${t("delegation.onBehalfOf", { name: delegated.approverName })}`
            : String(projectId),
          scope: delegated ? { ...allProjects, projectId, browse: false } : null,
          error: delegated ? undefined : uiError(cause, t("construction.common.projectsLoadError")),
        });
      });
    return () => {
      active = false;
    };
  }, [projectId, reload, t, uiError]);

  const allProjectsLabel = t("siteDiary.filter.allProjects");
  const options = [
    { value: "all", label: allProjectsLabel },
    ...projects.map(({ id, code, name }) => ({ value: String(id), label: `${code} · ${name}` })),
  ];
  const selected = selection?.id === projectId ? selection : null;
  if (selected && !options.some(({ value }) => value === String(selected.id))) {
    options.push({ value: String(selected.id), label: selected.label });
  }

  const recordKeys = [
    "id",
    "rfiId",
    "voId",
    "requestId",
    "resourceId",
    "dossierId",
    "batchId",
    "planId",
    "violationId",
  ];
  const backToList = new URLSearchParams(searchParams);
  for (const key of recordKeys) {
    backToList.delete(key);
  }
  backToList.set("browse", "1");

  return (
    <AdminLayout>
      <div className={cn("space-y-5", touchFriendly && "construction-touch")} data-testid={testId}>
        <PageHeader title={title} description={description} />
        <div className="max-w-md space-y-1.5">
          <Label htmlFor={`${testId}-project`}>{t("construction.common.operationalProject")}</Label>
          <SearchableSelect
            id={`${testId}-project`}
            data-testid={`${testId}-project`}
            value={projectId == null ? "all" : String(projectId)}
            options={options}
            placeholder={t("construction.common.selectProject")}
            searchPlaceholder={t("common.search")}
            searchValue={search}
            onSearchValueChange={setSearch}
            shouldFilter={false}
            loading={lookupLoading || search !== term}
            onChange={(value) => {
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
                  "voId",
                  "id",
                  "rfiId",
                  "requestId",
                  "resourceId",
                  "dossierId",
                  "batchId",
                  "planId",
                  "violationId",
                ]) {
                  next.delete(key);
                }
                return next;
              });
            }}
          />
          {lookupError && (
            <PageError
              message={t("construction.common.projectsLoadError")}
              onRetry={() => setReload((value) => value + 1)}
            />
          )}
        </div>

        {selected?.scope && recordKeys.some((key) => searchParams.has(key)) && (
          <Button variant="outline" asChild>
            <Link to={`?${backToList.toString()}`}>{t("common.back")}</Link>
          </Button>
        )}
        {projectId == null ? (
          children(allProjects)
        ) : selected?.scope ? (
          children({ ...selected.scope, browse: searchParams.get("browse") === "1" })
        ) : selected?.error ? (
          <PageError message={selected.error} onRetry={() => setReload((value) => value + 1)} />
        ) : (
          <PageLoading />
        )}
      </div>
    </AdminLayout>
  );
}
