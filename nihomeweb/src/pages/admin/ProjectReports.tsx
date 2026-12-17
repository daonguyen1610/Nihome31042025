import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { Fragment, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import {
  AlertTriangle,
  ArrowLeft,
  ArrowUpRight,
  Building2,
  CalendarClock,
  ChevronRight,
  Download,
  FileSpreadsheet,
  HardHat,
  Loader2,
} from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { PersonChip } from "@/components/admin/PersonChip";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractApiError } from "@/lib/apiError";
import { useI18n, type Lang } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { formatVnd, formatVndWithSymbol, groupNumber } from "@/lib/numberFormat";
import { operationalProjectStatusClass } from "@/lib/operationalProjectStatus";
import { adminApi } from "@/services/adminApi";
import type {
  ProjectOperationalReportResponse,
  ProjectReportAvailability,
  ProjectReportDrillDownResponse,
  ProjectReportExportParams,
  ProjectReportFilters,
  ProjectReportUnavailableMetricResponse,
} from "@/types/projectReports";
import { formatDate, formatDateTime, formatNumber } from "@/lib/displaySettings";

const ALL_PROJECTS = "all";
// The list heading and every project row share these columns with crisp horizontal rhythm.
const LIST_COLUMNS = "xl:grid-cols-[minmax(0,1fr)_10rem_11.5rem_11.5rem_6.5rem_2.25rem]";
const CELL = "py-1 xl:flex xl:items-center xl:px-3.5 xl:py-3";
const RECORD_LINK =
  "break-words font-medium text-foreground underline decoration-border underline-offset-4 hover:decoration-foreground";
const DATE_PATTERN = /^\d{4}-\d{2}-\d{2}$/;

const metricLabelKey = (metricCode: string) => `projectReports.metric.${metricCode}`;
const reasonLabelKey = (reasonCode: string) => `projectReports.reason.${reasonCode}`;

const formatReportDate = (value: string | null | undefined, lang: Lang) => {
  if (!value) return "—";
  const parsed = new Date(`${value.slice(0, 10)}T00:00:00Z`);
  return Number.isNaN(parsed.getTime())
    ? value
    : formatDate(value, lang, { dateStyle: "medium", timeZone: "UTC" });
};

const statusKey = (
  area: "project" | "construction" | "acceptance" | "permit" | "quote" | "milestone",
  status: string,
) => {
  switch (area) {
    case "project":
      return `operationalProjects.status.${status}`;
    case "construction":
      return `constructionTasks.status.${status}`;
    case "acceptance":
      return `acceptance.status.${status.toLowerCase()}`;
    case "permit":
      return `permits.status.${status}`;
    case "quote":
      return `quotes.status.${status}`;
    case "milestone":
      return `contracts.milestoneStatus.${status}`;
  }
};

const isValidDate = (value: string) => {
  if (!DATE_PATTERN.test(value)) return false;
  const parsed = new Date(`${value}T00:00:00Z`);
  return !Number.isNaN(parsed.getTime()) && parsed.toISOString().slice(0, 10) === value;
};

const safeDrillDown = ({ route, query }: ProjectReportDrillDownResponse) => {
  if (!route.startsWith("/admin/")) return null;
  if (!query) return route;
  return `${route}${query.startsWith("?") ? query : `?${query}`}`;
};

const saveBlob = (blob: Blob, fileName: string) => {
  const url = URL.createObjectURL(blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
};

type ReportTab = "construction" | "acceptance" | "permits" | "finance" | "cm" | "gaps";

/** Overdue records across construction, acceptance and permits; null when none can be read. */
const overdueTotal = (report: ProjectOperationalReportResponse) => {
  const readable = [report.construction, report.acceptance, report.permits].filter(
    (section) => section.availability === "Available",
  );
  return readable.length === 0
    ? null
    : readable.reduce((sum, section) => sum + section.overdueCount, 0);
};

const isPartial = (report: ProjectOperationalReportResponse) =>
  [report.design, report.construction, report.acceptance, report.permits].some(
    (section) => section.availability !== "Available",
  ) || report.unavailableMetrics.length > 0;

const statusPillClass = (status: string) =>
  cn(
    "whitespace-nowrap",
    operationalProjectStatusClass[status as keyof typeof operationalProjectStatusClass],
  );

function AvailabilityNotice({
  availability,
  reasonCode,
}: {
  availability: ProjectReportAvailability;
  reasonCode?: string | null;
}) {
  const { t } = useI18n();
  if (availability === "Available") return null;
  return (
    <p className="max-w-[75ch] text-sm text-muted-foreground" role="status">
      <span className="font-medium text-foreground">{t("projectReports.unavailable")}. </span>
      {reasonCode ? t(reasonLabelKey(reasonCode)) : t("projectReports.noSource")}
    </p>
  );
}

/** One framed group of figures. Panels sit side by side or stacked, never inside each other. */
function Panel({
  title,
  note,
  children,
}: {
  title: string;
  note?: string;
  children: React.ReactNode;
}) {
  return (
    <section className="min-w-0 rounded-xl border border-border/80 bg-card shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
      <div className="border-b border-border/75 px-4 py-3">
        <h3 className="text-[14px] font-semibold tracking-tight text-foreground">{title}</h3>
        {note && <p className="mt-1 max-w-[75ch] text-sm text-muted-foreground">{note}</p>}
      </div>
      <div className="space-y-5 p-4 text-sm">{children}</div>
    </section>
  );
}

/** Figures in ruled cells: the rules are the grid gaps showing the border colour. */
function Figures({ children, className }: { children: React.ReactNode; className?: string }) {
  return (
    <dl
      className={cn(
        "grid grid-cols-2 gap-px overflow-hidden bg-border/80 sm:[grid-template-columns:repeat(auto-fit,minmax(10rem,1fr))] max-sm:[&>*:last-child:nth-child(odd)]:col-span-full",
        className,
      )}
    >
      {children}
    </dl>
  );
}

function Figure({
  label,
  value,
  hint,
  tone = "default",
}: {
  label: string;
  value: string | number;
  hint?: React.ReactNode;
  tone?: "default" | "danger" | "accent";
}) {
  const isDangerActive = tone === "danger" && value !== 0 && value !== "—";
  return (
    <div className={cn("min-w-0 bg-card px-4 py-3.5", isDangerActive && "bg-danger-soft")}>
      <dt className="text-[11.5px] font-medium text-muted-foreground">{label}</dt>
      <dd
        className={cn(
          "mt-1 break-words font-mono text-lg font-semibold tabular-nums sm:text-xl",
          isDangerActive && "text-danger-strong",
          tone === "accent" && "text-indigo",
        )}
      >
        {typeof value === "number" ? groupNumber(value) : value}
      </dd>
      {hint && <dd className="mt-0.5 text-xs text-muted-foreground">{hint}</dd>}
    </div>
  );
}

function Ledger({
  values,
  emptyLabel,
  valueFormatter,
  labelFormatter,
}: {
  values: Record<string, number>;
  emptyLabel: string;
  valueFormatter?: (value: number) => string;
  labelFormatter?: (key: string) => string;
}) {
  const entries = Object.entries(values).filter(([, value]) => value !== 0);
  if (entries.length === 0) return <p className="text-sm text-muted-foreground">{emptyLabel}</p>;
  return (
    <dl className="border-t">
      {entries.map(([key, value]) => (
        <div key={key} className="flex items-baseline justify-between gap-4 border-b py-2">
          <dt className="min-w-0 text-muted-foreground">
            {labelFormatter ? labelFormatter(key) : key}
          </dt>
          <dd className="shrink-0 font-medium tabular-nums">
            {valueFormatter ? valueFormatter(value) : groupNumber(value)}
          </dd>
        </div>
      ))}
    </dl>
  );
}

function DrillDownLink({
  drillDown,
  children,
}: {
  drillDown: ProjectReportDrillDownResponse;
  children: React.ReactNode;
}) {
  const href = safeDrillDown(drillDown);
  if (!href) return <span className="break-words font-medium">{children}</span>;
  return (
    <Link to={href} className={RECORD_LINK}>
      {children}
    </Link>
  );
}

function RecordList({ children }: { children: React.ReactNode }) {
  return <ul className="divide-y border-y">{children}</ul>;
}

function RecordRow({
  record,
  status,
  detail,
}: {
  record: React.ReactNode;
  status: string;
  detail?: React.ReactNode;
}) {
  return (
    <li className="flex items-start justify-between gap-4 py-2">
      <div className="min-w-0">
        {record}
        {detail && (
          <div className="mt-0.5 text-xs tabular-nums text-muted-foreground">{detail}</div>
        )}
      </div>
      <span className="shrink-0 text-right text-muted-foreground">{status}</span>
    </li>
  );
}

function ProjectRow({ report, href }: { report: ProjectOperationalReportResponse; href: string }) {
  const { t, lang } = useI18n();
  const rowDate = (value?: string | null) => (value ? formatDate(value, lang) : "—");
  const overdue = overdueTotal(report);
  const id = report.project.operationalProjectId;
  return (
    <li className="border-b border-border/75 last:border-b-0">
      <Link
        to={href}
        data-testid={`project-report-trigger-${id}`}
        className={cn(
          "group grid px-4 py-2.5 transition-colors hover:bg-info-soft xl:items-center xl:py-0",
          LIST_COLUMNS,
        )}
      >
        <div className="min-w-0 py-1 xl:py-3 xl:pr-4">
          <p className="font-mono text-[11.5px] font-medium text-info-strong">
            {report.project.code}
          </p>
          <h2 className="break-words text-[13.5px] font-semibold text-foreground group-hover:text-info-strong transition-colors">
            {report.project.name}
          </h2>
          <p className="break-words text-xs text-muted-foreground">{report.project.customerName}</p>
        </div>
        <div
          className={cn(
            CELL,
            "flex flex-wrap items-center gap-1.5 xl:flex-col xl:items-start xl:justify-center xl:gap-1",
          )}
        >
          <Badge variant="outline" className={statusPillClass(report.project.status)}>
            {t(statusKey("project", report.project.status))}
          </Badge>
          {isPartial(report) && (
            <span className="text-[11px] text-muted-foreground">
              {t("projectReports.partialData")}
            </span>
          )}
        </div>
        <div className={cn(CELL, "min-w-0 text-xs font-medium text-foreground/90")}>
          <span className="mr-1.5 text-muted-foreground xl:sr-only">
            {t("projectReports.manager")}:{" "}
          </span>
          <PersonChip
            name={report.project.projectManagerName}
            fallback={t("projectReports.notAssigned")}
            size="xs"
          />
        </div>
        <p
          className={cn(
            CELL,
            "font-mono text-xs tabular-nums text-foreground/85",
            !(report.project.startDate || report.project.endDate) && "hidden xl:flex",
          )}
        >
          <span className="text-muted-foreground xl:sr-only">
            {t("operationalProjects.field.period")}:{" "}
          </span>
          {report.project.startDate || report.project.endDate
            ? `${rowDate(report.project.startDate)} – ${rowDate(report.project.endDate)}`
            : "—"}
        </p>
        <div
          className={cn(CELL, "text-xs tabular-nums xl:justify-end", !overdue && "hidden xl:flex")}
        >
          <span className="mr-1.5 font-normal text-muted-foreground xl:sr-only">
            {t("projectReports.overdue")}:{" "}
          </span>
          {overdue > 0 ? (
            <span className="inline-flex items-center rounded-md border border-danger/30 bg-danger-soft px-2 py-0.5 font-mono text-xs font-semibold text-danger-strong">
              {groupNumber(overdue)}
            </span>
          ) : (
            <span className="inline-flex items-center rounded-md bg-success-soft px-2 py-0.5 font-mono text-xs font-medium text-success-strong ring-1 ring-inset ring-success/30">
              0
            </span>
          )}
        </div>
        <span className="hidden items-center justify-end xl:flex">
          <ChevronRight
            className="h-4 w-4 text-muted-foreground transition-transform group-hover:translate-x-0.5 group-hover:text-info-strong"
            aria-hidden
          />
        </span>
      </Link>
    </li>
  );
}

function ListHeading() {
  const { t } = useI18n();
  const cell = "py-2.5 xl:px-3.5";
  return (
    <div
      className={cn(
        "hidden border-y border-border/80 bg-workspace/90 px-4 text-xs font-semibold text-muted-foreground xl:grid",
        LIST_COLUMNS,
      )}
      aria-hidden
    >
      <span className="py-2.5 pr-4">{t("operationalProjects.list.projectColumn")}</span>
      <span className={cell}>{t("operationalProjects.field.status")}</span>
      <span className={cell}>{t("operationalProjects.field.manager")}</span>
      <span className={cell}>{t("operationalProjects.field.period")}</span>
      <span className={cn(cell, "text-right")}>{t("projectReports.overdue")}</span>
      <span />
    </div>
  );
}

function ProjectSummary({ report }: { report: ProjectOperationalReportResponse }) {
  const { t, lang } = useI18n();
  const projectLink = safeDrillDown(report.project.drillDown);
  const { design, construction, acceptance, permits, contractualFinance } = report;
  return (
    <section className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-indigo bg-card shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
      <div className="flex flex-wrap items-start justify-between gap-3 p-5">
        <div className="min-w-0 flex-1 basis-80">
          <div className="flex flex-wrap items-center gap-2.5">
            <h2 className="break-words text-lg font-semibold tracking-tight text-foreground sm:text-xl">
              {report.project.name}
            </h2>
            <Badge variant="outline" className={statusPillClass(report.project.status)}>
              {t(statusKey("project", report.project.status))}
            </Badge>
            {isPartial(report) && (
              <span className="text-xs text-muted-foreground">
                {t("projectReports.partialData")}
              </span>
            )}
          </div>
          <div className="mt-2 flex flex-wrap items-center gap-x-2.5 gap-y-1.5 text-sm text-muted-foreground">
            <span className="rounded-md border border-indigo/30 bg-indigo/10/75 px-2 py-0.5 font-mono text-[12px] font-medium text-indigo">
              {report.project.code}
            </span>
            <span className="font-medium text-foreground/90">{report.project.customerName}</span>
            <span aria-hidden="true" className="text-border">
              ·
            </span>
            <PersonChip
              name={report.project.projectManagerName}
              fallback={t("projectReports.notAssigned")}
              size="xs"
            />
            {(report.project.startDate || report.project.endDate) && (
              <>
                <span aria-hidden="true" className="text-border">
                  ·
                </span>
                <span className="font-mono text-xs">
                  {t("projectReports.projectDates", {
                    start: formatReportDate(report.project.startDate, lang),
                    end: formatReportDate(report.project.endDate, lang),
                  })}
                </span>
              </>
            )}
          </div>
        </div>
        {projectLink && (
          <Button asChild variant="outline" size="sm" className="shrink-0">
            <Link to={projectLink}>
              {t("projectReports.openProject")}
              <ArrowUpRight className="ml-2 h-4 w-4" aria-hidden />
            </Link>
          </Button>
        )}
      </div>
      <Figures className="border-t border-border/80">
        <Figure
          label={t("projectReports.design.title")}
          value={
            design.availability === "Available" && design.weightedProgressPercent != null
              ? `${design.weightedProgressPercent}%`
              : "—"
          }
          hint={
            design.availability === "Available" ? (
              <>
                {t("projectReports.design.weightedProgress")}
                <span className="block">
                  {t("projectReports.design.policy")}: {design.rollupPolicyVersion}
                </span>
              </>
            ) : design.reasonCode ? (
              <>
                {t(reasonLabelKey(design.reasonCode))}
                {design.incompleteDossierCodes?.length > 0 && (
                  <span className="block">
                    {t("projectReports.design.incompleteDossiers")}
                    {/* zh and ja end the label with a full-width colon, which carries its own space. */}
                    {t("projectReports.design.incompleteDossiers").endsWith("：") ? "" : " "}
                    {design.incompleteDossierCodes.map((code, index) => (
                      <Fragment key={code}>
                        {index > 0 && ", "}
                        <span className="whitespace-nowrap">{code}</span>
                      </Fragment>
                    ))}
                  </span>
                )}
              </>
            ) : (
              t("projectReports.noSource")
            )
          }
        />
        <Figure
          label={t("projectReports.construction.title")}
          value={construction.availability === "Available" ? construction.overdueCount : "—"}
          hint={t("projectReports.overdue")}
          tone="danger"
        />
        <Figure
          label={t("projectReports.acceptance.title")}
          value={acceptance.availability === "Available" ? acceptance.overdueCount : "—"}
          hint={t("projectReports.overdue")}
          tone="danger"
        />
        <Figure
          label={t("projectReports.permits.title")}
          value={permits.availability === "Available" ? permits.overdueCount : "—"}
          hint={t("projectReports.overdue")}
          tone="danger"
        />
        {contractualFinance.availability === "Available" && (
          <Figure
            label={t("projectReports.finance.currentContract")}
            value={formatVndWithSymbol(contractualFinance.contractCurrentValue)}
            tone="accent"
          />
        )}
      </Figures>
    </section>
  );
}

function ProjectDetail({
  report,
  tab,
  onTab,
}: {
  report: ProjectOperationalReportResponse;
  tab: string;
  onTab: (next: ReportTab) => void;
}) {
  const { t, lang } = useI18n();
  const projectValue = String(report.project.operationalProjectId);
  const unavailableGroups = Object.entries(
    report.unavailableMetrics.reduce<Record<string, ProjectReportUnavailableMetricResponse[]>>(
      (groups, metric) => {
        (groups[metric.reasonCode] ??= []).push(metric);
        return groups;
      },
      {},
    ),
  );
  const tabs: { value: ReportTab; label: string }[] = [
    { value: "construction", label: t("projectReports.construction.title") },
    { value: "acceptance", label: t("projectReports.acceptance.title") },
    { value: "permits", label: t("projectReports.permits.title") },
    { value: "finance", label: t("projectReports.finance.title") },
    ...(report.cmControl
      ? [{ value: "cm" as const, label: t("construction.portfolio.title") }]
      : []),
    ...(unavailableGroups.length > 0
      ? [
          {
            value: "gaps" as const,
            label: t("projectReports.unavailableMetrics", {
              count: report.unavailableMetrics.length,
            }),
          },
        ]
      : []),
  ];
  const active = (tabs.some((item) => item.value === tab) ? tab : "construction") as ReportTab;
  const { construction, acceptance, permits, contractualFinance } = report;

  return (
    <div className="space-y-4" data-testid={`project-report-content-${projectValue}`}>
      <ProjectSummary report={report} />
      <PageTabs<ReportTab>
        label={t("projectReports.title")}
        value={active}
        onChange={onTab}
        tabs={tabs.map((item) => ({ ...item, testId: `project-report-tab-${item.value}` }))}
      />

      {active === "construction" && (
        <>
          <Panel title={t("projectReports.construction.title")}>
            <AvailabilityNotice
              availability={construction.availability}
              reasonCode={construction.reasonCode}
            />
            {construction.availability === "Available" && (
              <>
                <Figures className="rounded-md border">
                  <Figure label={t("projectReports.totalCount")} value={construction.totalCount} />
                  <Figure
                    label={t("projectReports.overdue")}
                    value={construction.overdueCount}
                    tone="danger"
                  />
                </Figures>
                <Ledger
                  values={construction.countsByStatus}
                  emptyLabel={t("projectReports.noStatusData")}
                  labelFormatter={(status) => t(statusKey("construction", status))}
                />
              </>
            )}
          </Panel>
          {construction.availability === "Available" && construction.overdueItems.length > 0 && (
            <Panel title={t("projectReports.construction.overdueItems")}>
              <RecordList>
                {construction.overdueItems.map((item) => (
                  <RecordRow
                    key={item.id}
                    record={
                      <DrillDownLink drillDown={item.drillDown}>
                        {item.taskCode} · {item.name}
                      </DrillDownLink>
                    }
                    status={t(statusKey("construction", item.status))}
                    detail={formatReportDate(item.plannedEnd, lang)}
                  />
                ))}
              </RecordList>
            </Panel>
          )}
        </>
      )}

      {active === "acceptance" && (
        <>
          <Panel title={t("projectReports.acceptance.title")}>
            <AvailabilityNotice
              availability={acceptance.availability}
              reasonCode={acceptance.reasonCode}
            />
            {acceptance.availability === "Available" && (
              <Figures className="rounded-md border">
                <Figure label={t("projectReports.totalCount")} value={acceptance.totalCount} />
                <Figure
                  label={t("projectReports.overdue")}
                  value={acceptance.overdueCount}
                  tone="danger"
                />
              </Figures>
            )}
          </Panel>
          {acceptance.availability === "Available" && (
            <div className="grid gap-4 lg:grid-cols-2">
              <Panel title={t("projectReports.acceptance.byStatus")}>
                <Ledger
                  values={acceptance.countsByStatus}
                  emptyLabel={t("projectReports.noStatusData")}
                  labelFormatter={(status) => t(statusKey("acceptance", status))}
                />
              </Panel>
              <Panel title={t("projectReports.acceptance.byRevision")}>
                <Ledger
                  values={acceptance.countsByRevision}
                  emptyLabel={t("projectReports.noRevisionData")}
                />
              </Panel>
            </div>
          )}
        </>
      )}

      {active === "permits" && (
        <>
          <Panel
            title={t("projectReports.permits.title")}
            note={
              permits.availability === "Available"
                ? t("projectReports.permits.window", { days: permits.dueSoonWindowDays })
                : undefined
            }
          >
            <AvailabilityNotice
              availability={permits.availability}
              reasonCode={permits.reasonCode}
            />
            {permits.availability === "Available" && (
              <Figures className="rounded-md border">
                <Figure
                  label={t("projectReports.overdue")}
                  value={permits.overdueCount}
                  tone="danger"
                />
                <Figure label={t("projectReports.dueSoon")} value={permits.dueSoonCount} />
                <Figure label={t("projectReports.expiring")} value={permits.expiringCount} />
              </Figures>
            )}
          </Panel>
          {permits.availability === "Available" && (
            <Panel title={t("projectReports.permits.title")}>
              {permits.items.length > 0 ? (
                <RecordList>
                  {permits.items.map((item) => (
                    <RecordRow
                      key={item.id}
                      record={
                        <DrillDownLink drillDown={item.drillDown}>
                          {item.permitTypeCode}
                        </DrillDownLink>
                      }
                      status={t(statusKey("permit", item.status))}
                      detail={formatReportDate(item.targetDeadline || item.expiresAt, lang)}
                    />
                  ))}
                </RecordList>
              ) : (
                <p className="text-sm text-muted-foreground">
                  {t("projectReports.permits.noItems")}
                </p>
              )}
            </Panel>
          )}
        </>
      )}

      {active === "finance" && (
        <>
          <Panel
            title={t("projectReports.finance.title")}
            note={
              contractualFinance.availability === "Available"
                ? `${t("projectReports.finance.contractualOnly")} ${t("projectReports.finance.notCashRevenue")}`
                : undefined
            }
          >
            <AvailabilityNotice availability={contractualFinance.availability} />
            {contractualFinance.availability === "Available" && (
              <Figures className="rounded-md border max-sm:grid-cols-1">
                <Figure
                  label={t("projectReports.finance.quoteTotal")}
                  value={formatVndWithSymbol(contractualFinance.quoteGrandTotal)}
                />
                <Figure
                  label={t("projectReports.finance.baseContract")}
                  value={formatVndWithSymbol(contractualFinance.contractBaseValue)}
                />
                <Figure
                  label={t("projectReports.finance.approvedVo")}
                  value={formatVndWithSymbol(contractualFinance.approvedVariationOrderDelta)}
                />
                <Figure
                  label={t("projectReports.finance.currentContract")}
                  value={formatVndWithSymbol(contractualFinance.contractCurrentValue)}
                />
              </Figures>
            )}
          </Panel>
          {contractualFinance.availability === "Available" && (
            <div className="grid gap-4 lg:grid-cols-2">
              <Panel title={t("projectReports.finance.quotesByStatus")}>
                <Ledger
                  values={contractualFinance.quoteTotalsByStatus}
                  emptyLabel={t("projectReports.noStatusData")}
                  valueFormatter={formatVndWithSymbol}
                  labelFormatter={(status) => t(statusKey("quote", status))}
                />
              </Panel>
              <Panel
                title={t("projectReports.finance.milestoneSchedule")}
                note={t("projectReports.finance.milestoneExplanation")}
              >
                <Ledger
                  values={contractualFinance.milestoneScheduledValuesByStatus}
                  emptyLabel={t("projectReports.finance.noMilestones")}
                  valueFormatter={formatVndWithSymbol}
                  labelFormatter={(status) => t(statusKey("milestone", status))}
                />
              </Panel>
            </div>
          )}
        </>
      )}

      {active === "cm" && report.cmControl && (
        <div className="space-y-4" data-testid="cm-portfolio">
          <p className="text-sm text-muted-foreground">
            {t("construction.portfolio.currentState")} ·{" "}
            {formatDateTime(report.cmControl.generatedAtUtc, lang, {
              dateStyle: "short",
              timeStyle: "short",
            })}
          </p>
          <div className="grid gap-4 lg:grid-cols-2">
            {(["upstream", "downstream", "qaQc", "safety", "budget"] as const).map((key) => {
              const section = report.cmControl![key];
              return (
                <Panel
                  key={key}
                  title={`${t(`construction.portfolio.${key}`)}${
                    section.availability === "Available"
                      ? ` · ${formatNumber(section.count ?? 0, lang)} ${t("construction.portfolio.records")}`
                      : ""
                  }`}
                >
                  {section.availability === "Available" ? (
                    <RecordList>
                      {section.sources.map((source) => (
                        <RecordRow
                          key={source.id}
                          record={
                            <Link className={RECORD_LINK} to={source.route}>
                              {source.code}
                            </Link>
                          }
                          status={t(
                            key === "qaQc"
                              ? `construction.qaQc.status.${source.status}`
                              : `${key === "safety" ? "hse" : "construction"}.status.${source.status}`,
                          )}
                          detail={
                            source.certifiedAmount != null && (
                              <>
                                <span className="sr-only">
                                  {t("construction.portfolio.certifiedAmount")}:{" "}
                                </span>
                                <span className="block text-foreground">
                                  {formatVndWithSymbol(source.certifiedAmount)}
                                </span>
                                {source.periodFrom && source.periodTo && (
                                  <span className="block">
                                    {formatReportDate(source.periodFrom, lang)} –{" "}
                                    {formatReportDate(source.periodTo, lang)}
                                  </span>
                                )}
                              </>
                            )
                          }
                        />
                      ))}
                    </RecordList>
                  ) : (
                    <p className="text-muted-foreground">
                      {t(
                        section.reasonCode === "SOURCE_PERMISSION_REQUIRED"
                          ? "construction.portfolio.restricted"
                          : "construction.portfolio.unavailable",
                      )}
                    </p>
                  )}
                </Panel>
              );
            })}
          </div>
        </div>
      )}

      {active === "gaps" && (
        <Panel
          title={t("projectReports.unavailableMetrics", {
            count: report.unavailableMetrics.length,
          })}
          note={t("projectReports.dataQuality.summary", { count: unavailableGroups.length })}
        >
          <ul
            className="divide-y border-y"
            data-testid={`project-report-unavailable-groups-${projectValue}`}
          >
            {unavailableGroups.map(([reasonCode, metrics]) => (
              <li key={reasonCode} className="grid gap-x-4 gap-y-1 py-2 sm:grid-cols-2">
                <p>{t(reasonLabelKey(reasonCode))}</p>
                <p className="text-muted-foreground">
                  {metrics.map((metric) => t(metricLabelKey(metric.metricCode))).join(", ")}
                </p>
              </li>
            ))}
          </ul>
        </Panel>
      )}
    </div>
  );
}

export default function ProjectReports() {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const [exporting, setExporting] = useState<ProjectReportExportParams["format"] | null>(null);

  const projectValue = searchParams.get("project") ?? "";
  const parsedProjectId = Number(projectValue);
  const projectId =
    Number.isInteger(parsedProjectId) && parsedProjectId > 0 ? parsedProjectId : undefined;
  const from = searchParams.get("from") ?? "";
  const to = searchParams.get("to") ?? "";
  const datesValid = (!from || isValidDate(from)) && (!to || isValidDate(to));
  const rangeValid = datesValid && (!from || !to || from <= to);
  const validationMessage = !datesValid
    ? t("projectReports.filters.invalidDate")
    : !rangeValid
      ? t("projectReports.filters.invalidRange")
      : null;

  const baseFilters: ProjectReportFilters = {
    from: from || undefined,
    to: to || undefined,
  };
  const portfolioQuery = useQuery({
    queryKey: ["project-reports", "portfolio", baseFilters.from, baseFilters.to],
    queryFn: async () => (await adminApi.getProjectReports(baseFilters)).data,
    enabled: rangeValid,
  });
  const selectedQuery = useQuery({
    queryKey: ["project-reports", "project", projectId, baseFilters.from, baseFilters.to],
    queryFn: async () => (await adminApi.getProjectReports({ ...baseFilters, projectId })).data,
    enabled: rangeValid && projectId != null,
  });
  const activeQuery = projectId ? selectedQuery : portfolioQuery;
  const projects = activeQuery.data?.projects ?? [];
  const projectOptions = portfolioQuery.data?.projects ?? activeQuery.data?.projects ?? [];
  const canExport = has(ADMIN_PERMS.projectReportsExport);

  // Format at render time so the configured zone is applied even when the
  // settings resolve after the report query.
  const generatedAtValue = activeQuery.data?.generatedAtUtc;
  const generatedAt = generatedAtValue
    ? formatDateTime(generatedAtValue, lang, { dateStyle: "medium", timeStyle: "short" })
    : null;

  const updateFilter = (key: "project" | "from" | "to", value: string) => {
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (value && value !== ALL_PROJECTS) next.set(key, value);
        else next.delete(key);
        if (key === "project") next.delete("tab");
        return next;
      },
      { replace: true },
    );
  };

  const showTab = (next: ReportTab) =>
    setSearchParams(
      (current) => {
        const params = new URLSearchParams(current);
        if (next === "construction") params.delete("tab");
        else params.set("tab", next);
        return params;
      },
      { replace: true },
    );
  const projectHref = (id: number) => {
    const next = new URLSearchParams(searchParams);
    next.set("project", String(id));
    next.delete("tab");
    return `?${next.toString()}`;
  };
  const backHref = () => {
    const next = new URLSearchParams(searchParams);
    next.delete("project");
    next.delete("tab");
    const query = next.toString();
    return query ? `?${query}` : "?";
  };

  const handleExport = async (format: ProjectReportExportParams["format"]) => {
    if (!canExport || !rangeValid) return;
    setExporting(format);
    try {
      const response = await adminApi.exportProjectReports({
        ...baseFilters,
        projectId,
        format,
        language: lang,
      });
      saveBlob(
        response.data,
        `project-operational-report-${new Date().toISOString().slice(0, 10)}.${format}`,
      );
      toast({ title: t("projectReports.export.success") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setExporting(null);
    }
  };

  const stateNode = !rangeValid ? null : activeQuery.isLoading ? (
    <PageLoading label={t("projectReports.loading")} />
  ) : activeQuery.isError ? (
    <PageError message={uiError(activeQuery.error)} onRetry={() => void activeQuery.refetch()} />
  ) : projects.length === 0 ? (
    <PageEmpty
      message={projectId ? t("projectReports.emptyProject") : t("projectReports.emptyPortfolio")}
    />
  ) : undefined;

  return (
    <AdminLayout>
      <div className="space-y-5" data-testid="project-reports-page">
        <PageHeader
          title={t("projectReports.title")}
          count={activeQuery.data ? projects.length : undefined}
          description={t("projectReports.description")}
          actions={
            canExport && (
              <>
                <Button
                  type="button"
                  variant="outline"
                  data-testid="project-reports-export-xlsx"
                  onClick={() => void handleExport("xlsx")}
                  disabled={!rangeValid || exporting != null}
                >
                  {exporting === "xlsx" ? (
                    <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                  ) : (
                    <FileSpreadsheet className="mr-2 h-4 w-4" />
                  )}
                  {t("projectReports.export.xlsx")}
                </Button>
                <Button
                  type="button"
                  variant="outline"
                  data-testid="project-reports-export-pdf"
                  onClick={() => void handleExport("pdf")}
                  disabled={!rangeValid || exporting != null}
                >
                  {exporting === "pdf" ? (
                    <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                  ) : (
                    <Download className="mr-2 h-4 w-4" />
                  )}
                  {t("projectReports.export.pdf")}
                </Button>
              </>
            )
          }
        />

        {projectId == null && stateNode === undefined && projects.length > 0 && (
          <div className="grid grid-cols-2 gap-3 xl:grid-cols-4">
            {[
              {
                label: t("nav.operationalProjects"),
                value: projects.length,
                icon: Building2,
                borderTop: "border-t-info/50",
                iconBg: "bg-info-soft text-info-strong ring-info/30",
              },
              {
                label: t("operationalProjects.status.Planning"),
                value: projects.filter((item) => item.project.status === "Planning").length,
                icon: CalendarClock,
                borderTop: "border-t-indigo/50",
                iconBg: "bg-indigo/10 text-indigo ring-indigo/30",
              },
              {
                label: t("operationalProjects.status.Active"),
                value: projects.filter((item) => item.project.status === "Active").length,
                icon: HardHat,
                borderTop: "border-t-success/50",
                iconBg: "bg-success-soft text-success-strong ring-success/30",
              },
              {
                label: t("projectReports.overdue"),
                value: projects.reduce((sum, item) => sum + overdueTotal(item), 0),
                icon: AlertTriangle,
                borderTop: "border-t-danger/50",
                iconBg: "bg-danger-soft text-danger-strong ring-danger/30",
              },
            ].map((card) => {
              const Icon = card.icon;
              return (
                <div
                  key={card.label}
                  className={cn(
                    "flex flex-col justify-between rounded-xl border border-border/80 border-t-[3px] bg-card px-4 py-3.5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]",
                    card.borderTop,
                  )}
                >
                  <div className="flex items-center gap-2.5">
                    <span
                      className={cn(
                        "flex h-8 w-8 shrink-0 items-center justify-center rounded-lg ring-1 ring-inset",
                        card.iconBg,
                      )}
                    >
                      <Icon className="h-4 w-4" strokeWidth={2} aria-hidden />
                    </span>
                    <span className="truncate text-xs font-semibold text-muted-foreground">
                      {card.label}
                    </span>
                  </div>
                  <p className="mt-2.5 text-2xl font-bold leading-none tracking-[-0.03em] tabular-nums text-foreground">
                    {groupNumber(card.value)}
                  </p>
                </div>
              );
            })}
          </div>
        )}

        <section className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_12px_-4px_rgba(15,23,42,0.07)]">
          <div
            className="grid gap-4 bg-workspace/60 p-4 md:grid-cols-[minmax(0,1fr)_12rem_12rem]"
            role="group"
            aria-label={t("projectReports.filters.title")}
          >
            <div className="space-y-2">
              <Label htmlFor="report-project">{t("projectReports.filters.project")}</Label>
              <Select
                value={projectId ? String(projectId) : ALL_PROJECTS}
                onValueChange={(value) => updateFilter("project", value)}
              >
                <SelectTrigger id="report-project">
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value={ALL_PROJECTS}>
                    {t("projectReports.filters.allProjects")}
                  </SelectItem>
                  {projectOptions.map(({ project }) => (
                    <SelectItem
                      key={project.operationalProjectId}
                      value={String(project.operationalProjectId)}
                    >
                      {project.code} · {project.name}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            </div>
            <div className="space-y-2">
              <Label htmlFor="report-from">{t("projectReports.filters.from")}</Label>
              <Input
                id="report-from"
                type="date"
                value={from}
                onChange={(event) => updateFilter("from", event.target.value)}
                aria-invalid={Boolean(validationMessage)}
              />
            </div>
            <div className="space-y-2">
              <Label htmlFor="report-to">{t("projectReports.filters.to")}</Label>
              <Input
                id="report-to"
                type="date"
                value={to}
                onChange={(event) => updateFilter("to", event.target.value)}
                aria-invalid={Boolean(validationMessage)}
              />
            </div>
            {validationMessage && (
              <p className="col-span-full text-sm font-medium text-destructive" role="alert">
                {validationMessage}
              </p>
            )}
          </div>

          {projectId == null && stateNode === undefined && (
            <>
              <ListHeading />
              <ul>
                {projects.map((project) => (
                  <ProjectRow
                    key={project.project.operationalProjectId}
                    report={project}
                    href={projectHref(project.project.operationalProjectId)}
                  />
                ))}
              </ul>
            </>
          )}
          {projectId == null && stateNode !== undefined && stateNode}

          {generatedAt && (
            <p className="border-t px-4 py-3 text-xs text-muted-foreground">
              {t("projectReports.generatedAt", { value: generatedAt })}
            </p>
          )}
        </section>

        {projectId != null && (
          <>
            <Link
              to={backHref()}
              data-testid="project-report-back"
              className="inline-flex items-center gap-2 text-sm font-medium hover:underline"
            >
              <ArrowLeft className="h-4 w-4" aria-hidden />
              {t("projectReports.filters.allProjects")}
            </Link>
            {stateNode !== undefined ? (
              stateNode
            ) : (
              <ProjectDetail
                report={projects[0]}
                tab={searchParams.get("tab") ?? ""}
                onTab={showTab}
              />
            )}
          </>
        )}
      </div>
    </AdminLayout>
  );
}
