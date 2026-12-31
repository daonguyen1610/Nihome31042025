import { useCallback, useEffect, useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Cell, Pie, PieChart } from "recharts";
import { ListTabs } from "@/components/admin/ListLayout";
import { overviewGroups } from "@/components/admin/dashboard/overviewGroups";
import { RegisterTable, type RegisterColumn } from "@/components/admin/RegisterTable";
import { Button } from "@/components/ui/button";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatMoney, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { myWorkApi, type MyWorkItem } from "@/services/admin/myWorkApi";
import {
  workOverviewApi,
  type OverviewDepartment,
  type OverviewMeasure,
  type OverviewRow,
  type OverviewScope,
  type WorkOverview,
} from "@/services/admin/workOverviewApi";

const GREEN = "hsl(var(--chart-3))";
const BLUE = "hsl(var(--chart-1))";
const AMBER = "hsl(var(--chart-2))";
const RED = "hsl(var(--destructive))";
const GREY = "hsl(var(--muted-foreground) / 0.3)";

const COLORS: Record<string, string> = {
  Planning: BLUE,
  Active: GREEN,
  OnHold: AMBER,
  Completed: GREY,
  NotStarted: GREY,
  InProgress: BLUE,
  Overdue: RED,
  Done: GREEN,
  Delayed: RED,
  Remaining: GREY,
  Used: BLUE,
  Over: RED,
};

const MEASURES: OverviewMeasure[] = ["projects", "progress", "quantity", "cost"];
/** Percent rings carry a percent in each part; the others carry counts. */
const isPercent = (measure: OverviewMeasure) => measure !== "projects";
const PROJECT_STATUSES = ["Planning", "Active", "OnHold", "Completed"];
const TASK_PARTS = ["NotStarted", "InProgress", "Overdue", "Done"];

/** A finished task reads "Xong"; finished work in the percent rings reads "Đã làm". */
const partKey = (measure: OverviewMeasure, part: string) =>
  `dash.wo.part.${measure === "projects" && part === "Done" ? "TaskDone" : part}`;

export function WorkOverviewPanel() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const groups = overviewGroups(has);
  const requested = params.get("group") as OverviewScope | null;
  // The department group never opens by itself: two of its four figures have no source.
  const fallback: OverviewScope = groups.includes("company") ? "company" : "mine";
  const scope = requested && groups.includes(requested) ? requested : fallback;
  const department = scope === "department" ? (params.get("department") ?? "") : "";
  const projects = has(ADMIN_PERMS.operationalProjects);
  const [hasOwnTasks, setHasOwnTasks] = useState(false);

  if (!groups.length) return null;

  const change = (next: Record<string, string>) =>
    setParams(
      (current) => {
        const updated = new URLSearchParams(current);
        Object.entries(next).forEach(([key, value]) =>
          value ? updated.set(key, value) : updated.delete(key),
        );
        return updated;
      },
      { replace: true },
    );

  const visible = MEASURES.filter((measure) => {
    if (!projects) return false;
    if (scope === "department") return true;
    if (measure === "quantity") return has(ADMIN_PERMS.constructionQs);
    if (measure === "cost")
      return has(
        scope === "company" ? ADMIN_PERMS.financeProfitViewAll : ADMIN_PERMS.financeProfit,
      );
    return true;
  });

  return (
    <section
      className="space-y-4"
      aria-label={t("dash.wo.title")}
      data-testid="dashboard-work-overview"
    >
      <ListTabs<OverviewScope>
        label={t("dash.wo.groups")}
        tabs={groups.map((group) => ({ value: group, label: t(`dash.wo.group.${group}`) }))}
        value={scope}
        onChange={(group) => change({ group, department: "" })}
      />
      {scope === "department" && (
        <DepartmentPicker value={department} onChange={(value) => change({ department: value })} />
      )}
      {scope === "mine" && has(ADMIN_PERMS.workPackages) && (
        <MyTaskLine explainEmpty={!projects} onHasTasks={setHasOwnTasks} />
      )}
      <div className="grid gap-4 empty:hidden sm:grid-cols-2 xl:grid-cols-4">
        {visible.map((measure) =>
          scope === "department" && (measure === "quantity" || measure === "cost") ? (
            <Card key={measure} title={t(`dash.wo.measure.${measure}`)}>
              <p className="text-sm text-muted-foreground">
                {t(`dash.wo.noDepartment.${measure}`)}
              </p>
            </Card>
          ) : (
            <Ring
              key={`${scope}-${measure}-${department}`}
              measure={measure}
              scope={scope}
              department={department}
              hasOwnTasks={hasOwnTasks}
            />
          ),
        )}
      </div>
    </section>
  );
}

function Card({ title, children }: { title: string; children: ReactNode }) {
  return (
    <article className="flex min-w-0 flex-col gap-3 rounded-lg border bg-card p-4">
      <h2 className="font-semibold">{title}</h2>
      {children}
    </article>
  );
}

/** The department group's first ring counts tasks, not projects and contracts. */
const titleKey = (measure: OverviewMeasure, scope: OverviewScope) =>
  `dash.wo.measure.${measure === "projects" && scope === "department" ? "departmentTasks" : measure}`;

function LoadError({ message, onRetry }: { message: string; onRetry: () => void }) {
  const { t } = useI18n();
  return (
    <div role="alert" className="space-y-2">
      <p className="text-sm text-destructive">{message}</p>
      <Button size="sm" variant="outline" onClick={onRetry}>
        {t("common.retry")}
      </Button>
    </div>
  );
}

function DepartmentPicker({
  value,
  onChange,
}: {
  value: string;
  onChange: (value: string) => void;
}) {
  const { t } = useI18n();
  const [departments, setDepartments] = useState<OverviewDepartment[]>([]);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    workOverviewApi
      .departments()
      .then((res) => current && setDepartments(res.data))
      .catch(() => current && setFailed(true));
    return () => {
      current = false;
    };
  }, [attempt]);

  const name = (item: OverviewDepartment) =>
    item.labelKey ? t(item.labelKey) : t(`projectScheduleProgress.work.source.${item.kind}`);

  return (
    <div className="max-w-sm">
      <SearchableSelect
        value={value || "all"}
        onChange={(next) => onChange(next === "all" ? "" : next)}
        options={[
          { value: "all", label: t("dash.wo.allDepartments") },
          ...departments.map((item) => ({ value: item.key, label: name(item) })),
        ]}
        placeholder={t("dash.wo.department")}
        ariaLabel={t("dash.wo.department")}
      />
      {failed && (
        <LoadError
          message={t("dash.wo.departmentsFailed")}
          onRetry={() => {
            setFailed(false);
            setAttempt((value) => value + 1);
          }}
        />
      )}
    </div>
  );
}

const isOwnOpen = (item: MyWorkItem) => item.isOpen && item.relation === "Assigned";

/** The caller's own open tasks, counted late, on time and early (FR-027). */
function MyTaskLine({
  explainEmpty,
  onHasTasks,
}: {
  explainEmpty: boolean;
  onHasTasks: (has: boolean) => void;
}) {
  const { t, lang } = useI18n();
  const [items, setItems] = useState<MyWorkItem[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let current = true;
    myWorkApi
      .get()
      .then((res) => {
        if (!current) return;
        setItems(res.data.items);
        onHasTasks(res.data.items.some(isOwnOpen));
      })
      .catch(() => current && setFailed(true));
    return () => {
      current = false;
    };
  }, [onHasTasks, attempt]);

  if (failed)
    return (
      <LoadError
        message={t("dash.wo.tasks.loadFailed")}
        onRetry={() => {
          setFailed(false);
          setAttempt((value) => value + 1);
        }}
      />
    );
  if (!items) return <p className="text-sm text-muted-foreground">{t("common.loading")}</p>;

  const own = items.filter(isOwnOpen);
  // Without project access there is no ring to say that nothing is assigned yet.
  if (explainEmpty && !own.length)
    return <p className="text-sm text-muted-foreground">{t("dash.wo.noProjectsMine")}</p>;
  const late = own.filter((item) => item.isOverdue).length;
  const early = own.filter((item) => item.isEarly).length;
  const parts = [
    { view: "overdue", label: t("dash.wo.tasks.late"), count: late },
    // No list shows exactly the on-time ones, so this count is not a link.
    { view: null, label: t("dash.wo.tasks.onTime"), count: own.length - late - early },
    { view: "early", label: t("dash.wo.tasks.early"), count: early },
  ];

  return (
    <p className="flex flex-wrap items-center gap-x-4 gap-y-1 rounded-lg border bg-card px-4 py-3 text-sm">
      <span className="font-semibold">
        {t("dash.wo.tasks.assigned", { count: formatNumber(own.length, lang) })}
      </span>
      {parts.map((part) =>
        !part.view ? (
          <span key={part.label}>
            {part.label}: <span className="tabular-nums">{formatNumber(part.count, lang)}</span>
          </span>
        ) : (
          <Link
            key={part.view}
            className={`underline-offset-4 hover:underline pointer-coarse:py-2 ${
              part.view === "overdue" && part.count > 0 ? "font-semibold text-destructive" : ""
            }`}
            // The list counts the same tasks as this line: the ones assigned to the caller.
            to={`/admin/my-work?tab=overview&show=Assigned&view=${part.view}`}
          >
            {part.label}: <span className="tabular-nums">{formatNumber(part.count, lang)}</span>
          </Link>
        ),
      )}
    </p>
  );
}

/** Only the project ring counts every project; the other rings count the running ones. */
function emptyKey(
  state: WorkOverview["state"],
  measure: OverviewMeasure,
  scope: OverviewScope,
  hasOwnTasks: boolean,
) {
  if (state === "NoData") return "dash.wo.noData";
  if (measure !== "projects" || scope === "department") return "dash.wo.noActive";
  return scope === "mine" && !hasOwnTasks ? "dash.wo.noProjectsMine" : "dash.wo.noProjects";
}

function Ring({
  measure,
  scope,
  department,
  hasOwnTasks,
}: {
  measure: OverviewMeasure;
  scope: OverviewScope;
  department: string;
  hasOwnTasks: boolean;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [data, setData] = useState<WorkOverview | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [revision, setRevision] = useState(0);
  const [open, setOpen] = useState(false);

  useEffect(() => {
    let current = true;
    setData(null);
    setError(null);
    workOverviewApi
      .get(measure, scope, department)
      .then((res) => current && setData(res.data))
      .catch((e) => current && setError(uiError(e)));
    return () => {
      current = false;
    };
  }, [measure, scope, department, revision, uiError]);

  const title = t(titleKey(measure, scope));

  let body: ReactNode;
  if (error) {
    body = <LoadError message={error} onRetry={() => setRevision((value) => value + 1)} />;
  } else if (!data) {
    body = <p className="py-6 text-center text-sm text-muted-foreground">{t("common.loading")}</p>;
  } else {
    body = (
      <>
        {data.state === "Ready" ? (
          <Donut measure={measure} scope={scope} data={data} />
        ) : (
          <p className="py-6 text-center text-sm text-muted-foreground">
            {t(emptyKey(data.state, measure, scope, hasOwnTasks))}
          </p>
        )}
        <Notes measure={measure} scope={scope} data={data} />
        {data.rows.length > 0 && (
          <Button
            size="sm"
            variant="outline"
            className="mt-auto self-start"
            aria-label={`${t("dash.wo.showRows")}: ${title}`}
            onClick={() => setOpen(true)}
          >
            {t("dash.wo.showRows")}
          </Button>
        )}
        <Dialog open={open} onOpenChange={setOpen}>
          <DialogContent className="max-h-[85vh] max-w-3xl overflow-y-auto">
            <DialogHeader>
              <DialogTitle>{title}</DialogTitle>
            </DialogHeader>
            <Rows measure={measure} scope={scope} rows={data.rows} />
            {data.actualTotal != null && data.budgetTotal != null && (
              <p className="text-right text-sm font-semibold tabular-nums">
                {t("dash.wo.totals", {
                  actual: formatMoney(data.actualTotal),
                  budget: formatMoney(data.budgetTotal),
                })}
              </p>
            )}
          </DialogContent>
        </Dialog>
      </>
    );
  }

  return (
    <Card title={title}>
      <div className="flex flex-1 flex-col gap-3" data-testid={`work-overview-${measure}`}>
        {body}
      </div>
    </Card>
  );
}

function Donut({
  measure: kind,
  scope: group,
  data: figure,
}: {
  measure: OverviewMeasure;
  scope: OverviewScope;
  data: WorkOverview;
}) {
  const { t, lang } = useI18n();
  const count = (key: string) => figure.segments.find((part) => part.key === key)?.value ?? 0;
  // Over budget the whole ring turns red, not only the excess (FR-029).
  const colour = (key: string) => COLORS[key === "Used" && count("Over") > 0 ? "Over" : key];
  const percentRing = isPercent(kind);
  const unit = percentRing ? "%" : "";
  const centre = percentRing
    ? `${formatNumber(figure.percent, lang)}%`
    : formatNumber(
        group === "department"
          ? count("NotStarted") + count("InProgress") + count("Overdue")
          : count("Active"),
        lang,
      );
  const caption =
    kind === "projects"
      ? t(group === "department" ? "dash.wo.centre.open" : "dash.wo.centre.running")
      : t(kind === "cost" ? "dash.wo.centre.used" : "dash.wo.centre.done");

  return (
    <>
      <div className="relative mx-auto h-40 w-40" aria-hidden="true">
        <PieChart width={160} height={160}>
          <Pie
            data={figure.segments}
            dataKey="value"
            nameKey="key"
            innerRadius={52}
            outerRadius={76}
            strokeWidth={2}
            stroke="hsl(var(--card))"
            isAnimationActive={false}
            startAngle={90}
            endAngle={-270}
          >
            {figure.segments.map((part) => (
              <Cell key={part.key} fill={colour(part.key)} />
            ))}
          </Pie>
        </PieChart>
        <div className="pointer-events-none absolute inset-0 flex flex-col items-center justify-center text-center">
          <strong
            className={`text-2xl tabular-nums ${count("Over") > 0 ? "text-destructive" : ""}`}
          >
            {centre}
          </strong>
          <span className="max-w-20 text-xs text-muted-foreground">{caption}</span>
        </div>
      </div>
      <p className="sr-only">
        {centre} {caption}
      </p>
      {count("Over") > 0 && (
        <p className="text-center text-sm font-semibold text-destructive">
          {t("dash.wo.overBudget", { percent: formatNumber(count("Over"), lang) })}
        </p>
      )}
      <ul className="space-y-1 text-sm">
        {figure.segments.map((part) => (
          <li key={part.key} className="flex items-center gap-2">
            <span
              aria-hidden="true"
              className="h-3 w-3 shrink-0 rounded-sm"
              style={{ backgroundColor: colour(part.key) }}
            />
            <span className="min-w-0 flex-1">{t(partKey(kind, part.key))}</span>
            <span className="tabular-nums">
              {formatNumber(part.value, lang)}
              {unit}
            </span>
          </li>
        ))}
      </ul>
    </>
  );
}

/** What the ring leaves out, under it, so no figure reads as complete when it is not. */
function Notes({
  measure,
  scope,
  data,
}: {
  measure: OverviewMeasure;
  scope: OverviewScope;
  data: WorkOverview;
}) {
  const { t, lang } = useI18n();
  const lines: string[] = [];
  const number = (value: number) => formatNumber(value, lang);
  const reasonCount = (reason: string) => data.rows.filter((row) => row.reason === reason).length;

  if (measure === "projects" && data.contractCount != null)
    lines.push(t("dash.wo.contracts", { count: number(data.contractCount) }));
  if ((measure !== "projects" || scope === "department") && data.totalCount > 0) {
    lines.push(
      t("dash.wo.counted", {
        included: number(data.includedCount),
        total: number(data.totalCount),
      }),
    );
  }
  if (measure === "progress" && data.state === "Ready") {
    lines.push(
      data.delayedCount > 0
        ? t("dash.wo.delayed", { count: number(data.delayedCount) })
        : t("dash.wo.noneDelayed"),
    );
    if (scope !== "department" && data.oldestSnapshot)
      lines.push(t("dash.wo.asOf", { date: formatDate(data.oldestSnapshot, lang) }));
  }
  // Why a project is left out of the figure, one line per reason.
  for (const reason of new Set(data.rows.map((row) => row.reason))) {
    if (reason) lines.push(`${t(`dash.wo.reason.${reason}`)}: ${number(reasonCount(reason))}`);
  }
  const unmatched = data.rows.reduce((sum, row) => sum + (row.unmatchedCodeCount ?? 0), 0);
  if (unmatched) lines.push(t("dash.wo.unmatched", { count: number(unmatched) }));
  if (data.unpricedProjectCount)
    lines.push(t("dash.wo.unpriced", { count: number(data.unpricedProjectCount) }));
  if (measure === "cost" && scope === "mine") lines.push(t("dash.wo.managedOnly"));

  if (!lines.length) return null;
  return (
    <ul className="space-y-0.5 text-xs text-muted-foreground">
      {lines.map((line) => (
        <li key={line}>{line}</li>
      ))}
    </ul>
  );
}

function Rows({
  measure,
  scope,
  rows,
}: {
  measure: OverviewMeasure;
  scope: OverviewScope;
  rows: OverviewRow[];
}) {
  const { t, lang } = useI18n();
  const percent = useCallback(
    (value?: number | null) =>
      value == null ? "—" : `${formatNumber(value, lang, { maximumFractionDigits: 1 })}%`,
    [lang],
  );

  const project: RegisterColumn<OverviewRow & { id: number }> = {
    header: t("dash.wo.column.project"),
    cell: (row) => (
      <Link
        className="font-medium underline-offset-4 hover:underline"
        to={`/admin/operational-projects/${row.projectId}`}
      >
        {row.projectCode} · {row.projectName}
      </Link>
    ),
  };
  const reason: RegisterColumn<OverviewRow & { id: number }> = {
    header: t("dash.wo.column.note"),
    cell: (row) => {
      const notes: string[] = [];
      if (row.reason) {
        const date = row.snapshotDate ? ` (${formatDate(row.snapshotDate, lang)})` : "";
        notes.push(`${t(`dash.wo.reason.${row.reason}`)}${date}`);
      }
      if (row.unmatchedCodeCount)
        notes.push(t("dash.wo.unmatched", { count: formatNumber(row.unmatchedCodeCount, lang) }));
      return notes.join(" · ") || "—";
    },
  };
  const value = (
    header: string,
    cell: (row: OverviewRow) => ReactNode,
  ): RegisterColumn<OverviewRow & { id: number }> => ({
    header: t(header),
    cell,
    className: "text-right",
    cellClassName: "text-right tabular-nums",
  });
  const link = (label: string, to: (row: OverviewRow) => string) =>
    value("dash.wo.column.details", (row) => (
      <Link className="underline underline-offset-4" to={to(row)}>
        {t(label)}
      </Link>
    ));

  let columns: RegisterColumn<OverviewRow & { id: number }>[];
  if (measure === "projects" && scope === "department") {
    columns = [
      project,
      ...TASK_PARTS.map((key) =>
        value(partKey(measure, key), (row) =>
          formatNumber(row.segments?.find((part) => part.key === key)?.value ?? 0, lang),
        ),
      ),
      reason,
    ];
  } else if (measure === "projects") {
    columns = [
      project,
      {
        header: t("dash.wo.column.status"),
        cell: (row) =>
          PROJECT_STATUSES.includes(row.status ?? "") ? t(`dash.wo.part.${row.status}`) : "—",
      },
    ];
  } else if (measure === "progress") {
    columns = [
      project,
      value("dash.wo.column.plan", (row) => percent(row.planPercent)),
      value("dash.wo.part.Done", (row) => percent(row.percent)),
      value("dash.wo.part.Delayed", (row) => (row.isDelayed ? percent(row.delayPercent) : "—")),
      reason,
    ];
  } else if (measure === "quantity") {
    columns = [
      project,
      value("dash.wo.part.Done", (row) => percent(row.percent)),
      reason,
      link(
        "dash.wo.openComparison",
        (row) => `/admin/construction/bch/qs?projectId=${row.projectId}&view=compare`,
      ),
    ];
  } else {
    columns = [
      project,
      value("dash.wo.column.actual", (row) => formatMoney(row.actual)),
      value("dash.wo.column.budget", (row) => formatMoney(row.budget)),
      value("dash.wo.part.Used", (row) => percent(row.percent)),
      reason,
      link(
        "dash.wo.openCost",
        (row) => `/admin/finance/project-profit?project=${row.projectId}&tab=cost`,
      ),
    ];
  }

  return (
    <RegisterTable
      label={t(titleKey(measure, scope))}
      rows={rows.map((row) => ({ ...row, id: row.projectId }))}
      columns={columns}
      emptyMessage={t("dash.wo.noProjects")}
    />
  );
}
