import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";

import { WorkBlock, WorkBlockCard } from "@/components/admin/dashboard/WorkBlock";
import { procurementQueueTiles } from "@/components/admin/dashboard/workTiles";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate, toDateTimeLocalValue } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { collectLookupPages } from "@/lib/pagination";
import { adminApi } from "@/services/adminApi";
import { useAppSelector } from "@/store";

const pageSize = 10;

function useSupplyGroup() {
  const userId = useAppSelector((state) => state.auth.user?.userId);
  return useQuery({
    queryKey: ["supply-plan-group", userId],
    queryFn: async () => {
      const { data } = await adminApi.getWorkPackageDepartments();
      return data.find((group) => group.code === "PROCUREMENT")?.id ?? null;
    },
  });
}

export function SupplyPlanLink({ projectId }: { projectId?: number }) {
  const { t } = useI18n();
  const group = useSupplyGroup();
  const params = new URLSearchParams();
  if (projectId) params.set("projectId", String(projectId));
  if (group.data) params.set("departmentId", String(group.data));
  return (
    <Button asChild variant="outline" aria-disabled={group.isPending}>
      <Link
        to={{ pathname: "/admin/work-packages/projects", search: params.toString() }}
        onClick={(event) => {
          if (group.isPending) event.preventDefault();
        }}
      >
        {t("procurement.plan.title")}
      </Link>
    </Button>
  );
}

function SupplyWork({ projectId, assigned }: { projectId: number; assigned?: boolean }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const group = useSupplyGroup();
  const [page, setPage] = useState(1);
  const query = useQuery({
    queryKey: [
      "procurement-project-work",
      userId,
      projectId,
      group.data,
      assigned,
      assigned ? 1 : page,
    ],
    enabled: !!group.data,
    queryFn: async () => {
      const packages = (page: number, pageSize: number) =>
        adminApi.listWorkPackages({
          kind: "Project",
          operationalProjectId: projectId,
          departmentRoleGroupId: group.data!,
          page,
          pageSize,
        });
      if (!assigned) {
        const { data } = await packages(page, pageSize);
        return {
          total: data.totalCount,
          items: data.items.map((row) => ({
            id: row.id,
            title: row.name,
            code: row.code,
            end: row.plannedEnd,
            overdue: row.isOverdue,
            percent: row.progressPercent,
            href: `/admin/work-packages/${row.id}`,
          })),
        };
      }
      const plan = await collectLookupPages((index) => packages(index, 100));
      const items = plan.data.items.flatMap((workPackage) =>
        workPackage.tasks
          .filter((task) => task.assigneeUserId === userId)
          .map((task) => ({
            id: task.id,
            title: task.title,
            code: task.wbsCode,
            end: task.plannedEnd,
            overdue: task.isOverdue,
            percent: task.progressPercent,
            href: `/admin/work-packages/${workPackage.id}?taskId=${task.id}`,
          })),
      );
      return { total: items.length, items };
    },
  });
  const error = group.error ?? query.error;
  const rows = assigned
    ? query.data?.items.slice((page - 1) * pageSize, page * pageSize)
    : query.data?.items;
  return (
    <WorkBlockCard
      title={t(assigned ? "nav.myWork" : "procurement.plan.title")}
      action={!assigned && <SupplyPlanLink projectId={projectId} />}
    >
      <div className="space-y-3 p-4">
        {error ? (
          <PageError
            message={uiError(error)}
            onRetry={() => void (group.error ? group.refetch() : query.refetch())}
          />
        ) : group.isPending || (group.data && query.isPending) ? (
          <PageLoading />
        ) : !query.data?.total ? (
          <PageEmpty message={t("common.noResults")} />
        ) : (
          <>
            <ul className="divide-y">
              {rows?.map((row) => (
                <li key={row.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                  <Link className="font-medium underline-offset-4 hover:underline" to={row.href}>
                    {row.code} · {row.title}
                  </Link>
                  <span className="text-sm tabular-nums text-muted-foreground">
                    {formatDate(row.end, lang)} · {row.percent}%
                    {row.overdue && (
                      <span className="ml-2 text-destructive">{t("procurement.plan.overdue")}</span>
                    )}
                  </span>
                </li>
              ))}
            </ul>
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={query.data.total}
              onPageChange={setPage}
            />
          </>
        )}
      </div>
    </WorkBlockCard>
  );
}

function MaterialDeliveries({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [page, setPage] = useState(1);
  const [mine, setMine] = useState(false);
  const query = useQuery({
    queryKey: ["procurement-material-deliveries", userId, projectId, mine, page],
    queryFn: async () =>
      (
        await adminApi.listMaterialRequests(projectId, {
          pendingDelivery: true,
          page,
          pageSize,
          sortBy: "requiredAt",
          sortDirection: "asc",
          assignedProcurementUserId: mine ? userId : undefined,
        })
      ).data,
  });

  return (
    <WorkBlockCard title={t("procurement.plan.deliveries")}>
      <div className="space-y-3 p-4">
        <label className="flex min-h-9 cursor-pointer items-center gap-2 text-sm">
          <Checkbox
            checked={mine}
            onCheckedChange={(checked) => {
              setMine(checked === true);
              setPage(1);
            }}
          />
          {t("procurement.plan.assignedToMe")}
        </label>
        {query.isError ? (
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        ) : query.isPending ? (
          <PageLoading />
        ) : !query.data.total ? (
          <PageEmpty message={t("common.noResults")} />
        ) : (
          <>
            <ul className="divide-y">
              {query.data.items.map((row) => (
                <li key={row.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                  <Link
                    className="font-medium underline-offset-4 hover:underline"
                    to={`/admin/procurement-control/projects/${projectId}/material-requests/${row.id}`}
                  >
                    {row.code}
                  </Link>
                  <span className="text-sm tabular-nums text-muted-foreground">
                    {formatDate(row.requiredAt, lang)}
                    {toDateTimeLocalValue(row.requiredAt).slice(0, 10) < todayIsoDate() && (
                      <span className="ml-2 text-destructive">{t("procurement.plan.overdue")}</span>
                    )}
                  </span>
                </li>
              ))}
            </ul>
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={query.data.total}
              onPageChange={setPage}
            />
          </>
        )}
      </div>
    </WorkBlockCard>
  );
}

export function ProcurementProjectOverview({ projectId }: { projectId: number }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const canViewPlan = has(ADMIN_PERMS.workPackages);
  const canViewDeliveries = has(ADMIN_PERMS.procurementMaterialRequests);
  const queues = procurementQueueTiles.filter((tile) => has(tile.permission));
  if (!canViewPlan && !canViewDeliveries && queues.length === 0) {
    return <PageEmpty message={t("common.noResults")} />;
  }
  return (
    <div className="grid min-w-0 gap-4 lg:grid-cols-2">
      {canViewPlan && <SupplyWork projectId={projectId} />}
      {canViewDeliveries && <MaterialDeliveries projectId={projectId} />}
      {canViewPlan && <SupplyWork projectId={projectId} assigned />}
      {queues.length > 0 && (
        <WorkBlock
          block={{ id: "supply", showPanel: false, tiles: queues }}
          projectId={projectId}
        />
      )}
    </div>
  );
}
