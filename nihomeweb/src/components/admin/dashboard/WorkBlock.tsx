import { useId, useState, type ReactNode } from "react";
import { useQueries } from "@tanstack/react-query";
import {
  Banknote,
  Building2,
  ClipboardCheck,
  FileCheck,
  HardHat,
  PenTool,
  Tags,
  Truck,
} from "lucide-react";
import { StatTile } from "@/components/admin/StatTile";
import { Button } from "@/components/ui/button";
import api from "@/lib/api";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { adminApi } from "@/services/adminApi";
import { taxTasksApi } from "@/services/admin/financeApi";
import type { VisibleWorkBlock, WorkCounts } from "./workTiles";

type CountBlock = Extract<VisibleWorkBlock, { showPanel: boolean }>;
type RequestName = CountBlock["tiles"][number]["request"];

async function registerTotal(
  area: "procurement" | "construction",
  register: string,
  status: string,
  projectId?: number,
) {
  const { data } = await api.get<{ total: number }>(`/${area}/registers/${register}`, {
    params: { status, pageSize: 1, projectId },
  });
  return data;
}

const procurementQueueRequests = {
  resourcesAwaitingContract: ["resources", "AwaitingContract"],
  openAlerts: ["alerts", "Open"],
  pendingIfc: ["ifc", "pending"],
} as const;

const requests: Record<RequestName, () => Promise<WorkCounts>> = {
  activeProjects: async () =>
    (await adminApi.listOperationalProjects({ status: "Active", pageSize: 1 })).data,
  onHoldProjects: async () =>
    (await adminApi.listOperationalProjects({ status: "OnHold", pageSize: 1 })).data,
  activeDesigns: async () =>
    (await adminApi.listDesignProjects({ status: "Active", pageSize: 1 })).data,
  onHoldDesigns: async () =>
    (await adminApi.listDesignProjects({ status: "OnHold", pageSize: 1 })).data,
  collections: async () =>
    (await adminApi.listContracts({ direction: "Upstream", overdueOnly: true, pageSize: 1 })).data,
  payments: async () => {
    const { data } = await adminApi.listPaymentRequests();
    return {
      ready: data.filter((row) => row.status === "ReadyForApproval").length,
      approved: data.filter((row) => row.status === "Approved").length,
    };
  },
  taxTasks: async () => ({
    overdue: (await taxTasksApi.list()).data.filter((task) => task.isOverdue).length,
  }),
  pendingQuotes: async () =>
    (await adminApi.listQuotes({ status: "PendingApproval", pageSize: 1 })).data,
  sentQuotes: async () =>
    (await adminApi.listQuotes({ status: "SentToCustomer", pageSize: 1 })).data,
  permits: async () => (await adminApi.listPermits({ pageSize: 1 })).data.risk,
  tasks: async () => ({
    total: (await adminApi.listConstructionTasks({ overdueOnly: true, pageSize: 1 })).data
      .overdueCount,
  }),
  punch: async () => (await adminApi.listPunchItems({ overdueOnly: true, pageSize: 1 })).data,
  acceptance: async () => ({
    total: (await adminApi.listAcceptanceRecords({ overdueOnly: true, pageSize: 1 })).data
      .overdueCount,
  }),
  pendingRequests: () => registerTotal("procurement", "requests", "Submitted"),
  openAlerts: () => registerTotal("procurement", ...procurementQueueRequests.openAlerts),
  resourcesAwaitingContract: () =>
    registerTotal("procurement", ...procurementQueueRequests.resourcesAwaitingContract),
  pendingIfc: () => registerTotal("procurement", ...procurementQueueRequests.pendingIfc),
  rfqsUnderEvaluation: () => registerTotal("procurement", "rfqs", "UnderEvaluation"),
  hseToFix: () => registerTotal("construction", "hse", "Confirmed"),
  rfisOpen: () => registerTotal("construction", "rfis", "Open"),
  qaqcWithOwner: () => registerTotal("construction", "dossiers", "PendingOwner"),
};

const icons = {
  projects: Building2,
  design: PenTool,
  finance: Banknote,
  sales: Tags,
  permits: FileCheck,
  supply: Truck,
  construction: HardHat,
  acceptance: ClipboardCheck,
};

export function WorkBlockCard({
  title,
  count,
  action,
  compact,
  children,
}: {
  title: string;
  count?: number;
  action?: ReactNode;
  /** Holds only counts, so it may share a row with another such block. */
  compact?: boolean;
  children: ReactNode;
}) {
  const titleId = useId();
  return (
    <section
      aria-labelledby={titleId}
      data-compact={compact || undefined}
      className="erp-surface overflow-hidden rounded-xl border border-border/85 bg-card"
    >
      <div className="flex flex-wrap items-center justify-between gap-2 border-b border-border/80 bg-workspace/70 px-4 py-3">
        <h2 id={titleId} className="text-sm font-semibold tracking-tight">
          {title}
          {!!count && (
            <span className="ml-2 inline-flex items-center rounded-md bg-brand-soft px-1.5 py-0.5 font-mono text-xs font-medium tabular-nums text-brand">
              {groupNumber(count)}
            </span>
          )}
        </h2>
        {action}
      </div>
      {children}
    </section>
  );
}

export function WorkTileGrid({ children }: { children: ReactNode }) {
  return (
    <div className="grid grid-cols-[repeat(auto-fit,minmax(10rem,1fr))] [&>*]:border-b [&>*]:border-border/75 sm:[&>*]:border-r [&_.truncate]:whitespace-normal">
      {children}
    </div>
  );
}

export function WorkTileError({
  label,
  retry,
  busy,
}: {
  label: string;
  retry: () => void;
  busy?: boolean;
}) {
  const { t } = useI18n();
  return (
    <div className="space-y-2 px-4 py-3.5 sm:px-5 sm:py-4" role="alert">
      <p className="text-xs font-medium text-muted-foreground">{label}</p>
      <p className="text-sm text-destructive">{t("dash.work.error")}</p>
      <Button type="button" variant="outline" size="sm" disabled={busy} onClick={retry}>
        {t("common.retry")}
      </Button>
    </div>
  );
}

export function WorkBlock({
  block,
  children,
  projectId,
}: {
  block: CountBlock;
  children?: ReactNode;
  projectId?: number;
}) {
  const { t } = useI18n();
  const names = [...new Set(block.tiles.map((tile) => tile.request))];
  // Each visit has its own cache entry, so neither an old count nor a request still running from
  // the last visit can answer for this one.
  const [visit] = useState(() => Math.random());
  const queries = useQueries({
    queries: names.map((name) => ({
      queryKey: ["dashboard", name, visit, projectId],
      queryFn: () => {
        if (projectId && Object.hasOwn(procurementQueueRequests, name)) {
          const [register, status] =
            procurementQueueRequests[name as keyof typeof procurementQueueRequests];
          return registerTotal("procurement", register, status, projectId);
        }
        return requests[name]();
      },
      // The tile has its own retry button; do not count again on every window focus.
      retry: false,
      refetchOnWindowFocus: false,
      gcTime: 0,
    })),
  });

  return (
    <WorkBlockCard
      title={t(projectId ? "procurement.queue.title" : `dash.work.${block.id}`)}
      compact={!block.showPanel}
    >
      {block.tiles.length > 0 && (
        <WorkTileGrid>
          {block.tiles.map((tile) => {
            const query = queries[names.indexOf(tile.request)];
            const label = t(tile.labelKey);
            // No count while one is on its way: a cached one may be out of date.
            const count = query.isFetching ? undefined : query.data?.[tile.count ?? "total"];
            return query.isError ? (
              <WorkTileError
                key={tile.labelKey}
                label={label}
                busy={query.isFetching}
                retry={() => void query.refetch()}
              />
            ) : (
              <StatTile
                key={tile.labelKey}
                label={label}
                value={count ?? "…"}
                to={projectId ? `${tile.to}&scope=${projectId}` : tile.to}
                tone={tile.alert && Number(count) > 0 ? "coral" : "sky"}
                icon={icons[block.id]}
                variant="strip"
              />
            );
          })}
        </WorkTileGrid>
      )}
      {children && <div className="p-4">{children}</div>}
    </WorkBlockCard>
  );
}
