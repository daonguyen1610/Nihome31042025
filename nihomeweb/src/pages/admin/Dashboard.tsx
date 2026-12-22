import { useMemo } from "react";
import { Link } from "react-router-dom";
import { FileText, Building2, Briefcase, ArrowUpRight, Plus, Users } from "lucide-react";
import { Bar, BarChart, CartesianGrid, Cell, Pie, PieChart, XAxis, YAxis } from "recharts";
import AdminLayout from "@/components/layout/AdminLayout";
import {
  ChartContainer,
  ChartLegend,
  ChartLegendContent,
  ChartTooltip,
  ChartTooltipContent,
} from "@/components/ui/chart";
import { Button } from "@/components/ui/button";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { getCurrentUser } from "@/lib/auth";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { ListSkeleton, PageEmpty } from "@/components/PageState";
import { PageHeader } from "@/components/admin/ListLayout";
import { StatTile } from "@/components/admin/StatTile";
import { AttentionPanel } from "@/components/admin/AttentionPanel";
import { SalesFunnelPanel } from "@/components/admin/SalesFunnelPanel";
import { useActivities, useProjects, useJobPositions } from "@/hooks/useContentApi";

const Dashboard = () => {
  const { t } = useI18n();
  const user = getCurrentUser();
  const { has } = usePermissions();
  const { data: activities } = useActivities();
  const { data: projects } = useProjects();
  const { data: jobPositions } = useJobPositions();

  const totalPosts = (activities ?? []).length;
  const ongoingProjects = (projects ?? []).filter((p) => p.status === "ongoing").length;
  const totalProjects = (projects ?? []).length;
  const openPositions = (jobPositions ?? []).filter((j) => j.isActive).length;
  const totalApplications = (jobPositions ?? []).reduce(
    (sum, j) => sum + (j.applicationCount ?? 0),
    0,
  );

  const recentPosts = (activities ?? []).slice(0, 5);

  const postsOverTime = useMemo(() => {
    const buckets = new Map<string, number>();

    (activities ?? []).forEach((activity) => {
      if (!activity.date) return;
      const parts = activity.date.split(".");
      if (parts.length < 3) return;

      const month = parts[1];
      const year = parts[2];
      if (!month || !year) return;

      const key = `${month}/${year}`;
      buckets.set(key, (buckets.get(key) ?? 0) + 1);
    });

    const entries = Array.from(buckets.entries()).map(([month, count]) => ({ month, count }));
    entries.sort((a, b) => {
      const [aMonth, aYear] = a.month.split("/");
      const [bMonth, bYear] = b.month.split("/");
      const aDate = new Date(Number(aYear), Number(aMonth) - 1, 1).getTime();
      const bDate = new Date(Number(bYear), Number(bMonth) - 1, 1).getTime();
      return aDate - bDate;
    });

    return entries.slice(-12);
  }, [activities]);

  const canActivities = has(ADMIN_PERMS.activities);
  const canProjects = has(ADMIN_PERMS.projects);
  const canRecruitment = has(ADMIN_PERMS.recruitment);

  const projectStatusData = useMemo(() => {
    const counts = new Map<string, number>();

    (projects ?? []).forEach((project) => {
      const status = project.status ?? "other";
      counts.set(status, (counts.get(status) ?? 0) + 1);
    });

    return Array.from(counts.entries()).map(([status, value]) => ({
      status,
      value,
      fill:
        status === "ongoing"
          ? "hsl(var(--chart-1))"
          : status === "completed"
            ? "hsl(var(--chart-3))"
            : "hsl(var(--muted-foreground))",
    }));
  }, [projects]);

  const applicationsPerPosition = useMemo(() => {
    return (jobPositions ?? [])
      .filter((position) => (position.applicationCount ?? 0) > 0)
      .map((position) => ({
        title: position.title,
        applications: position.applicationCount ?? 0,
      }))
      .sort((a, b) => b.applications - a.applications)
      .slice(0, 8);
  }, [jobPositions]);

  const postsOverTimeConfig = useMemo(
    () => ({
      count: {
        label: t("dash.totalPosts"),
        color: "hsl(var(--chart-1))",
      },
    }),
    [t],
  );

  const projectStatusConfig = useMemo(() => {
    const getLabel = (status: string) => {
      if (status === "ongoing") return t("proj.ongoing");
      if (status === "completed") return t("proj.completed");
      return status;
    };

    return projectStatusData.reduce<Record<string, { label: string; color: string }>>(
      (acc, item) => {
        acc[item.status] = { label: getLabel(item.status), color: item.fill };
        return acc;
      },
      {},
    );
  }, [projectStatusData, t]);

  const applicationsConfig = useMemo(
    () => ({
      applications: {
        label: t("dash.totalApplications"),
        color: "hsl(var(--chart-4))",
      },
    }),
    [t],
  );

  const truncateLabel = (value: string) => (value.length > 25 ? `${value.slice(0, 25)}...` : value);

  const stats = [
    ...(canActivities
      ? [
          {
            tone: "indigo" as const,
            label: t("dash.totalPosts"),
            value: activities ? totalPosts : undefined,
            icon: FileText,
            to: "/admin/activities",
          },
        ]
      : []),
    ...(canProjects
      ? [
          {
            tone: "coral" as const,
            label: t("dash.activeProjects"),
            value: projects ? `${ongoingProjects}/${totalProjects}` : undefined,
            progress:
              projects && totalProjects > 0 ? (ongoingProjects / totalProjects) * 100 : undefined,
            icon: Building2,
            to: "/admin/projects",
          },
        ]
      : []),
    ...(canRecruitment
      ? [
          {
            tone: "green" as const,
            label: t("dash.openPositions"),
            value: jobPositions ? openPositions : undefined,
            icon: Briefcase,
            to: "/admin/recruitment",
          },
          {
            tone: "sky" as const,
            label: t("dash.totalApplications"),
            value: jobPositions ? totalApplications : undefined,
            icon: Users,
            to: "/admin/recruitment",
          },
        ]
      : []),
  ];

  const statsGridClass =
    stats.length <= 1
      ? "grid-cols-1"
      : stats.length === 2
        ? "grid-cols-1 sm:grid-cols-2"
        : stats.length === 3
          ? "grid-cols-1 sm:grid-cols-3"
          : "grid-cols-1 sm:grid-cols-2 xl:grid-cols-4";

  const showAttention = has(ADMIN_PERMS.workPackages);
  const showFunnel = has(ADMIN_PERMS.opportunities);
  const canOperationalProjects = has(ADMIN_PERMS.operationalProjects);

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("dash.overview")}
          description={`${t("dash.welcome")}, ${user?.name ?? "Admin"}`}
          actions={
            <>
              {canOperationalProjects && (
                <Button asChild variant="outline" className="bg-card">
                  <Link to="/admin/operational-projects">
                    <Building2 /> {t("nav.operationalProjects")}
                  </Link>
                </Button>
              )}
              {has(ADMIN_PERMS.activitiesManage) && (
                <Button asChild variant="default">
                  <Link to="/admin/activities/new">
                    <Plus /> {t("activities.create")}
                  </Link>
                </Button>
              )}
            </>
          }
        />

        {stats.length > 0 && (
          <section
            aria-label={t("dash.overview")}
            className={`erp-surface grid overflow-hidden rounded-xl border border-border/85 bg-card divide-y divide-border/75 sm:divide-x sm:divide-y-0 ${statsGridClass}`}
          >
            {stats.map((s) => (
              <StatTile key={s.label} {...s} variant="strip" value={s.value ?? "—"} />
            ))}
          </section>
        )}

        {(showAttention || showFunnel) && (
          <div
            className={
              showAttention && showFunnel
                ? "grid grid-cols-1 items-stretch gap-4 xl:grid-cols-12"
                : "grid grid-cols-1 gap-4"
            }
          >
            {showAttention && (
              <div className={showFunnel ? "xl:col-span-7" : undefined}>
                <AttentionPanel />
              </div>
            )}
            {showFunnel && (
              <div className={showAttention ? "xl:col-span-5" : undefined}>
                <SalesFunnelPanel />
              </div>
            )}
          </div>
        )}

        {/* Charts row */}
        {(canActivities || canProjects) && (
          <div
            className={
              canActivities && canProjects
                ? "grid grid-cols-1 gap-4 xl:grid-cols-3"
                : "grid grid-cols-1 gap-4"
            }
          >
            {canActivities && (
              <section
                className={
                  canProjects
                    ? "erp-surface overflow-hidden rounded-xl border border-border/85 bg-card xl:col-span-2"
                    : "erp-surface overflow-hidden rounded-xl border border-border/85 bg-card"
                }
              >
                <div className="flex items-center justify-between border-b border-border/80 bg-workspace/70 px-4 py-3">
                  <h2 className="text-sm font-semibold tracking-tight">
                    {t("dash.postsOverTime")}
                  </h2>
                  {activities && (
                    <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
                      {groupNumber(totalPosts)}
                    </span>
                  )}
                </div>
                <div className="p-4 sm:p-5">
                  {!activities ? (
                    <ListSkeleton rows={4} />
                  ) : postsOverTime.length === 0 ? (
                    <PageEmpty message={t("common.noData")} />
                  ) : (
                    <ChartContainer
                      config={postsOverTimeConfig}
                      className="aspect-auto h-56 w-full"
                    >
                      <BarChart data={postsOverTime} margin={{ left: 4, right: 8, top: 8 }}>
                        <CartesianGrid
                          vertical={false}
                          strokeDasharray="3 3"
                          strokeOpacity={0.45}
                        />
                        <XAxis dataKey="month" tickLine={false} axisLine={false} />
                        <YAxis
                          tickLine={false}
                          axisLine={false}
                          allowDecimals={false}
                          width={40}
                          tickFormatter={groupNumber}
                        />
                        <ChartTooltip content={<ChartTooltipContent />} />
                        <Bar dataKey="count" fill="var(--color-count)" radius={[3, 3, 0, 0]} />
                      </BarChart>
                    </ChartContainer>
                  )}
                </div>
              </section>
            )}

            {canProjects && (
              <section className="erp-surface overflow-hidden rounded-xl border border-border/85 bg-card">
                <div className="flex items-center justify-between border-b border-border/80 bg-workspace/70 px-4 py-3">
                  <h2 className="text-sm font-semibold tracking-tight">
                    {t("dash.projectsByStatus")}
                  </h2>
                  {projects && (
                    <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
                      {groupNumber(totalProjects)}
                    </span>
                  )}
                </div>
                <div className="p-4 sm:p-5">
                  {!projects ? (
                    <ListSkeleton rows={4} />
                  ) : projectStatusData.length === 0 ? (
                    <PageEmpty message={t("common.noData")} />
                  ) : (
                    <div className="relative">
                      <ChartContainer
                        config={projectStatusConfig}
                        className="aspect-auto h-56 w-full"
                      >
                        <PieChart>
                          <ChartTooltip content={<ChartTooltipContent nameKey="status" />} />
                          <Pie
                            data={projectStatusData}
                            dataKey="value"
                            nameKey="status"
                            innerRadius={52}
                            outerRadius={78}
                            paddingAngle={2}
                            cornerRadius={3}
                            strokeWidth={0}
                          >
                            {projectStatusData.map((entry) => (
                              <Cell key={entry.status} fill={entry.fill} />
                            ))}
                          </Pie>
                          <ChartLegend content={<ChartLegendContent nameKey="status" />} />
                        </PieChart>
                      </ChartContainer>
                      <div className="pointer-events-none absolute inset-x-0 top-[42%] flex -translate-y-1/2 flex-col items-center justify-center">
                        <span className="text-2xl font-semibold leading-none tracking-[-0.03em] tabular-nums text-foreground">
                          {groupNumber(totalProjects)}
                        </span>
                      </div>
                    </div>
                  )}
                </div>
              </section>
            )}
          </div>
        )}

        {/* Recent posts + Recruitment applications */}
        {(canActivities || (canRecruitment && applicationsPerPosition.length > 0)) && (
          <div
            className={
              canActivities && canRecruitment && applicationsPerPosition.length > 0
                ? "grid grid-cols-1 gap-4 xl:grid-cols-2"
                : "grid grid-cols-1 gap-4"
            }
          >
            {canActivities && (
              <section className="erp-surface overflow-hidden rounded-xl border border-border/85 bg-card">
                <div className="flex items-center justify-between border-b border-border/80 bg-workspace/70 px-4 py-3">
                  <h2 className="text-sm font-semibold tracking-tight">{t("dash.recentPosts")}</h2>
                  <Link
                    to="/admin/activities"
                    className="inline-flex items-center gap-1 text-xs font-medium text-brand pointer-coarse:py-2 hover:underline"
                  >
                    {t("dash.viewAll")} <ArrowUpRight className="h-3.5 w-3.5" aria-hidden />
                  </Link>
                </div>
                <div className="p-4 sm:p-5">
                  {!activities ? (
                    <ListSkeleton rows={4} />
                  ) : recentPosts.length === 0 ? (
                    <PageEmpty message={t("common.noData")} />
                  ) : (
                    <div className="divide-y divide-border/75">
                      {recentPosts.map((p) => (
                        <Link
                          key={p.id}
                          to={`/admin/activities/${p.slug}`}
                          className="group -mx-2 flex items-center gap-3.5 rounded-lg px-2 py-2.5 transition-colors hover:bg-workspace/90"
                        >
                          <img
                            loading="lazy"
                            decoding="async"
                            src={p.imageUrl}
                            alt=""
                            className="h-11 w-11 shrink-0 rounded-lg border border-border/80 object-cover"
                          />
                          <div className="min-w-0 flex-1">
                            <p className="line-clamp-1 text-[13px] font-medium text-foreground transition-colors group-hover:text-primary">
                              {p.title}
                            </p>
                            <p className="mt-0.5 font-mono text-[11px] text-muted-foreground">
                              {p.date} · {p.category}
                            </p>
                          </div>
                        </Link>
                      ))}
                    </div>
                  )}
                </div>
              </section>
            )}

            {canRecruitment && applicationsPerPosition.length > 0 && (
              <section className="erp-surface overflow-hidden rounded-xl border border-border/85 bg-card">
                <div className="flex items-center justify-between border-b border-border/80 bg-workspace/70 px-4 py-3">
                  <h2 className="text-sm font-semibold tracking-tight">
                    {t("dash.applicationsByPos")}
                  </h2>
                  <span className="font-mono text-xs font-medium tabular-nums text-muted-foreground">
                    {groupNumber(totalApplications)}
                  </span>
                </div>
                <div className="p-4 sm:p-5">
                  <ChartContainer config={applicationsConfig} className="aspect-auto h-72 w-full">
                    <BarChart
                      data={applicationsPerPosition}
                      layout="vertical"
                      margin={{ left: 16, right: 16 }}
                    >
                      <CartesianGrid
                        horizontal={false}
                        strokeDasharray="3 3"
                        strokeOpacity={0.45}
                      />
                      <XAxis
                        type="number"
                        tickLine={false}
                        axisLine={false}
                        allowDecimals={false}
                        tickFormatter={groupNumber}
                      />
                      <YAxis
                        dataKey="title"
                        type="category"
                        tickLine={false}
                        axisLine={false}
                        width={130}
                        tickFormatter={truncateLabel}
                      />
                      <ChartTooltip content={<ChartTooltipContent />} />
                      <Bar
                        dataKey="applications"
                        fill="var(--color-applications)"
                        radius={[0, 3, 3, 0]}
                      />
                    </BarChart>
                  </ChartContainer>
                </div>
              </section>
            )}
          </div>
        )}
      </div>
    </AdminLayout>
  );
};

export default Dashboard;
