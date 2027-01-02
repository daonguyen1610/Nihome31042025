import { useState } from "react";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { Link, Navigate, useParams } from "react-router-dom";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { FinanceOverview } from "@/components/admin/finance/FinanceOverview";
import { PersonChip } from "@/components/admin/PersonChip";
import { RegisterTable } from "@/components/admin/RegisterTable";
import { WorkBlock, WorkBlockCard } from "@/components/admin/dashboard/WorkBlock";
import AdminLayout from "@/components/layout/AdminLayout";
import { useVisibleNav } from "@/components/layout/visibleNav";
import { ListSkeleton, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { SupplyPlanLink } from "./procurement/ProcurementProjectOverview";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { operationalProjectStatusClass } from "@/lib/operationalProjectStatus";
import { adminApi } from "@/services/adminApi";
import { useAppSelector } from "@/store";
import {
  isDepartmentArea,
  overviewBlocks,
  overviewPath,
  projectHref,
  type DepartmentAreaId,
} from "./departmentAreas";

const PAGE_SIZE = 10;

function ProjectList({ area }: { area: DepartmentAreaId }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [page, setPage] = useState(1);
  const query = useQuery({
    // The language is part of the key: records come back with names in it.
    queryKey: ["department-overview", "projects", userId, page, lang],
    queryFn: async () =>
      (await adminApi.listOperationalProjects({ page, pageSize: PAGE_SIZE })).data,
    retry: false,
    // The rows stay while the next page loads, so the height and the focus do too.
    placeholderData: keepPreviousData,
  });
  const title = t("departmentOverview.projectList");

  return (
    <WorkBlockCard title={title} count={query.data?.total}>
      {query.isLoading ? (
        <ListSkeleton rows={5} />
      ) : query.isError ? (
        <div className="p-3">
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        </div>
      ) : !query.data?.total ? (
        <div className="p-3">
          <PageEmpty
            message={`${t("departmentOverview.noProject")} ${t("departmentOverview.emptyHint")}`}
          />
        </div>
      ) : (
        <>
          <RegisterTable
            label={title}
            rows={query.data.items}
            emptyMessage={t("departmentOverview.noProject")}
            columns={[
              {
                header: t("operationalProjects.field.name"),
                cell: (project) => (
                  <Link
                    to={projectHref(area, project, has, userId)}
                    className="inline-flex items-center font-medium text-foreground underline-offset-4 hover:underline focus-visible:underline pointer-coarse:min-h-11"
                  >
                    {project.name}
                  </Link>
                ),
              },
              {
                header: t("operationalProjects.field.code"),
                cell: (project) => (
                  <span className="inline-flex items-center whitespace-nowrap rounded border border-info/50 bg-info/8 px-1.5 py-0.5 font-mono text-xs font-semibold text-info-strong">
                    {project.code}
                  </span>
                ),
              },
              {
                header: t("operationalProjects.field.customer"),
                cell: (project) => project.customerName || "—",
              },
              {
                header: t("operationalProjects.field.manager"),
                cell: (project) => <PersonChip name={project.projectManagerName} size="xs" />,
              },
              {
                header: t("operationalProjects.field.status"),
                cell: (project) => (
                  <Badge
                    variant="outline"
                    className={operationalProjectStatusClass[project.status]}
                  >
                    {t(`operationalProjects.status.${project.status}`)}
                  </Badge>
                ),
              },
            ]}
          />
          <div className="border-t p-3">
            <ListPagination
              page={page}
              pageSize={PAGE_SIZE}
              total={query.data.total}
              onPageChange={setPage}
              disabled={query.isFetching}
            />
          </div>
        </>
      )}
    </WorkBlockCard>
  );
}

function OverviewBody({ area }: { area: DepartmentAreaId }) {
  const { t } = useI18n();
  const { has, isLoading, isError } = usePermissions();
  const visiblePaths = useVisibleNav();

  if (isLoading) return <PageLoading />;
  // Same rule as the menu: without the entry there, the address shows nothing and loads nothing.
  if (isError || !visiblePaths.has(overviewPath(area)))
    return <PageEmpty message={`${t("forbidden.title")} ${t("forbidden.recovery")}`} />;

  const blocks = overviewBlocks(area, has);
  return (
    <div className="space-y-4">
      <PageHeader
        title={t(`departmentOverview.title.${area}`)}
        actions={
          area === "procurement" && has(ADMIN_PERMS.workPackages) ? (
            <>
              <Button asChild variant="outline">
                <Link to="/admin/my-work">{t("nav.myWork")}</Link>
              </Button>
              <SupplyPlanLink />
            </>
          ) : undefined
        }
      />
      {blocks.length > 0 && (
        // As on the home page: blocks of counts share a row when there is room.
        <div className="flex flex-wrap items-start gap-4 [&>*]:min-w-0 [&>*]:basis-96 [&>*]:grow">
          {blocks.map((block) => (
            <WorkBlock key={block.id} block={block} />
          ))}
        </div>
      )}
      {area === "finance" && <FinanceOverview />}
      {has(ADMIN_PERMS.operationalProjects) && <ProjectList area={area} />}
    </div>
  );
}

export default function DepartmentOverview() {
  const { area } = useParams();
  if (!isDepartmentArea(area)) return <Navigate to="/admin" replace />;
  return (
    <AdminLayout>
      <OverviewBody key={area} area={area} />
    </AdminLayout>
  );
}
