import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { ArrowUpRight, Download, FileSpreadsheet, Loader2 } from "lucide-react";
import { Link, useSearchParams } from "react-router-dom";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Progress } from "@/components/ui/progress";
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
import { formatVnd, formatVndWithSymbol } from "@/lib/numberFormat";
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
// One set of columns for the heading row and every project row, so they line up.
const ROW_COLUMNS =
  "grid min-w-0 flex-1 gap-x-4 gap-y-2 xl:grid-cols-[minmax(0,1fr)_10rem_10rem_13rem]";
// Every group of figures sits on the same four columns, down the whole report.
const FIGURE_COLUMNS = "grid grid-cols-2 gap-x-6 gap-y-4 xl:grid-cols-4";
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

function Metric({
  label,
  value,
  tone = "default",
}: {
  label: string;
  value: string | number;
  tone?: "default" | "danger";
}) {
  return (
    <div className="min-w-0">
      <p className="text-xs text-muted-foreground">{label}</p>
      <p
        className={cn(
          "mt-1 break-words text-xl font-semibold tabular-nums",
          // Red only when something is actually late.
          tone === "danger" && value !== 0 && "text-danger-strong",
        )}
      >
        {value}
      </p>
    </div>
  );
}

function DictionaryMetrics({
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
    <dl className={FIGURE_COLUMNS}>
      {entries.map(([key, value]) => (
        <div key={key} className="min-w-0">
          <dt
            className="truncate text-xs text-muted-foreground"
            title={labelFormatter ? labelFormatter(key) : key}
          >
            {labelFormatter ? labelFormatter(key) : key}
          </dt>
          <dd className="mt-1 break-words font-semibold tabular-nums">
            {valueFormatter ? valueFormatter(value) : value}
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

/** Title in the left column, content on one shared left edge. */
function ReportSection({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="grid min-w-0 gap-x-8 gap-y-3 border-t py-5 lg:grid-cols-[13rem_minmax(0,1fr)]">
      <h3 className="text-sm font-semibold">{title}</h3>
      <div className="min-w-0 space-y-4">{children}</div>
    </section>
  );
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
    <li className="grid grid-cols-[minmax(0,1fr)_auto] gap-x-4 gap-y-1 py-2 sm:grid-cols-[minmax(0,1fr)_10rem_minmax(0,14rem)]">
      <div className="min-w-0">{record}</div>
      <span className="text-right text-muted-foreground sm:text-left">{status}</span>
      {detail && (
        <span className="col-span-2 tabular-nums text-muted-foreground sm:col-span-1 sm:text-right">
          {detail}
        </span>
      )}
    </li>
  );
}

function ProjectReportCard({ report }: { report: ProjectOperationalReportResponse }) {
  const { t, lang } = useI18n();
  const projectLink = safeDrillDown(report.project.drillDown);
  const projectValue = String(report.project.operationalProjectId);
  const rowDate = (value?: string | null) => (value ? formatDate(value, lang) : "—");
  const partial =
    [report.design, report.construction, report.acceptance, report.permits].some(
      (section) => section.availability !== "Available",
    ) || report.unavailableMetrics.length > 0;
  const unavailableGroups = Object.entries(
    report.unavailableMetrics.reduce<Record<string, ProjectReportUnavailableMetricResponse[]>>(
      (groups, metric) => {
        (groups[metric.reasonCode] ??= []).push(metric);
        return groups;
      },
      {},
    ),
  );

  return (
    <AccordionItem
      value={projectValue}
      className="last:border-b-0"
      data-testid={`project-report-${projectValue}`}
    >
      <AccordionTrigger
        className="gap-4 px-4 py-3 text-left font-normal hover:bg-muted/40 hover:no-underline"
        data-testid={`project-report-trigger-${projectValue}`}
      >
        <div className={ROW_COLUMNS}>
          <div className="min-w-0">
            <p className="font-mono text-xs text-muted-foreground">{report.project.code}</p>
            <h2 className="break-words text-sm font-medium">{report.project.name}</h2>
            <p className="break-words text-sm text-muted-foreground">
              {report.project.customerName}
            </p>
          </div>
          <div className="flex flex-wrap items-center gap-2 xl:flex-col xl:items-start xl:gap-1">
            <Badge
              variant="outline"
              className={cn(
                "whitespace-nowrap",
                operationalProjectStatusClass[
                  report.project.status as keyof typeof operationalProjectStatusClass
                ],
              )}
            >
              {t(statusKey("project", report.project.status))}
            </Badge>
            {partial && (
              <span
                className="text-xs text-muted-foreground"
                title={t("projectReports.partialDataHelp")}
              >
                {t("projectReports.partialData")}
              </span>
            )}
          </div>
          <p className="min-w-0 break-words text-sm">
            <span className="text-muted-foreground xl:sr-only">
              {t("projectReports.manager")}:{" "}
            </span>
            {report.project.projectManagerName || t("projectReports.notAssigned")}
          </p>
          <p className="text-sm tabular-nums">
            <span className="text-muted-foreground xl:sr-only">
              {t("operationalProjects.field.period")}:{" "}
            </span>
            {report.project.startDate || report.project.endDate
              ? `${rowDate(report.project.startDate)} – ${rowDate(report.project.endDate)}`
              : "—"}
          </p>
        </div>
      </AccordionTrigger>

      <AccordionContent
        className="bg-muted/20 px-4 pb-0"
        data-testid={`project-report-content-${projectValue}`}
      >
        {projectLink && (
          <div className="border-t py-3">
            <Button asChild variant="outline" size="sm">
              <Link to={projectLink}>
                {t("projectReports.openProject")}
                <ArrowUpRight className="ml-2 h-4 w-4" aria-hidden />
              </Link>
            </Button>
          </div>
        )}

        {report.cmControl && (
          <div data-testid="cm-portfolio">
            <ReportSection title={t("construction.portfolio.title")}>
              <p className="text-sm text-muted-foreground">
                {t("construction.portfolio.currentState")} ·{" "}
                {formatDateTime(report.cmControl.generatedAtUtc, lang, {
                  dateStyle: "short",
                  timeStyle: "short",
                })}
              </p>
              {(["upstream", "downstream", "qaQc", "safety", "budget"] as const).map((key) => {
                const section = report.cmControl![key];
                return (
                  <div key={key} className="min-w-0">
                    <h4 className="flex flex-wrap items-baseline gap-x-2 border-b pb-2 font-medium">
                      {t(`construction.portfolio.${key}`)}
                      {section.availability === "Available" && (
                        <span className="text-xs font-normal tabular-nums text-muted-foreground">
                          {formatNumber(section.count ?? 0, lang)}{" "}
                          {t("construction.portfolio.records")}
                        </span>
                      )}
                    </h4>
                    {section.availability === "Available" ? (
                      <ul className="divide-y divide-border/70">
                        {section.sources.map((source) => (
                          <RecordRow
                            key={source.id}
                            record={
                              <Link className={RECORD_LINK} to={source.route}>
                                {source.code}
                              </Link>
                            }
                            status={t(
                              `${key === "safety" ? "hse" : "construction"}.status.${source.status}`,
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
                                    <span className="block text-xs">
                                      {formatReportDate(source.periodFrom, lang)} –{" "}
                                      {formatReportDate(source.periodTo, lang)}
                                    </span>
                                  )}
                                </>
                              )
                            }
                          />
                        ))}
                      </ul>
                    ) : (
                      <p className="pt-2 text-muted-foreground">
                        {t(
                          section.reasonCode === "SOURCE_PERMISSION_REQUIRED"
                            ? "construction.portfolio.restricted"
                            : "construction.portfolio.unavailable",
                        )}
                      </p>
                    )}
                  </div>
                );
              })}
            </ReportSection>
          </div>
        )}
        <ReportSection title={t("projectReports.design.title")}>
          <AvailabilityNotice
            availability={report.design.availability}
            reasonCode={report.design.reasonCode}
          />
          {report.design.availability === "Available" &&
            report.design.weightedProgressPercent != null && (
              <div className="space-y-3">
                <div className="flex items-end justify-between gap-3">
                  <span className="text-sm text-muted-foreground">
                    {t("projectReports.design.weightedProgress")}
                  </span>
                  <strong className="text-2xl">{report.design.weightedProgressPercent}%</strong>
                </div>
                <Progress
                  value={report.design.weightedProgressPercent}
                  aria-label={t("projectReports.design.weightedProgress")}
                />
                <p className="text-xs text-muted-foreground">
                  {t("projectReports.design.policy")}: {report.design.rollupPolicyVersion}
                </p>
              </div>
            )}
        </ReportSection>

        <ReportSection title={t("projectReports.construction.title")}>
          <AvailabilityNotice
            availability={report.construction.availability}
            reasonCode={report.construction.reasonCode}
          />
          {report.construction.availability === "Available" && (
            <div className="space-y-4">
              <div className={FIGURE_COLUMNS}>
                <Metric
                  label={t("projectReports.totalCount")}
                  value={report.construction.totalCount}
                />
                <Metric
                  label={t("projectReports.overdue")}
                  value={report.construction.overdueCount}
                  tone="danger"
                />
              </div>
              <DictionaryMetrics
                values={report.construction.countsByStatus}
                emptyLabel={t("projectReports.noStatusData")}
                labelFormatter={(status) => t(statusKey("construction", status))}
              />
              {report.construction.overdueItems.length > 0 && (
                <div>
                  <p className="mb-2 text-sm font-medium">
                    {t("projectReports.construction.overdueItems")}
                  </p>
                  <ul className="divide-y border-y">
                    {report.construction.overdueItems.map((item) => (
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
                  </ul>
                </div>
              )}
            </div>
          )}
        </ReportSection>

        <ReportSection title={t("projectReports.acceptance.title")}>
          <AvailabilityNotice
            availability={report.acceptance.availability}
            reasonCode={report.acceptance.reasonCode}
          />
          {report.acceptance.availability === "Available" && (
            <div className="space-y-4">
              <div className={FIGURE_COLUMNS}>
                <Metric
                  label={t("projectReports.totalCount")}
                  value={report.acceptance.totalCount}
                />
                <Metric
                  label={t("projectReports.overdue")}
                  value={report.acceptance.overdueCount}
                  tone="danger"
                />
              </div>
              <div>
                <p className="mb-2 text-sm font-medium">
                  {t("projectReports.acceptance.byStatus")}
                </p>
                <DictionaryMetrics
                  values={report.acceptance.countsByStatus}
                  emptyLabel={t("projectReports.noStatusData")}
                  labelFormatter={(status) => t(statusKey("acceptance", status))}
                />
              </div>
              <div>
                <p className="mb-2 text-sm font-medium">
                  {t("projectReports.acceptance.byRevision")}
                </p>
                <DictionaryMetrics
                  values={report.acceptance.countsByRevision}
                  emptyLabel={t("projectReports.noRevisionData")}
                />
              </div>
            </div>
          )}
        </ReportSection>

        <ReportSection title={t("projectReports.permits.title")}>
          <AvailabilityNotice
            availability={report.permits.availability}
            reasonCode={report.permits.reasonCode}
          />
          {report.permits.availability === "Available" && (
            <div className="space-y-4">
              <div className={FIGURE_COLUMNS}>
                <Metric
                  label={t("projectReports.overdue")}
                  value={report.permits.overdueCount}
                  tone="danger"
                />
                <Metric label={t("projectReports.dueSoon")} value={report.permits.dueSoonCount} />
                <Metric label={t("projectReports.expiring")} value={report.permits.expiringCount} />
              </div>
              <p className="text-xs text-muted-foreground">
                {t("projectReports.permits.window", { days: report.permits.dueSoonWindowDays })}
              </p>
              {report.permits.items.length > 0 ? (
                <ul className="divide-y border-y">
                  {report.permits.items.map((item) => (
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
                </ul>
              ) : (
                <p className="text-sm text-muted-foreground">
                  {t("projectReports.permits.noItems")}
                </p>
              )}
            </div>
          )}
        </ReportSection>

        <ReportSection title={t("projectReports.finance.title")}>
          <AvailabilityNotice availability={report.contractualFinance.availability} />
          {report.contractualFinance.availability === "Available" && (
            <div className="space-y-4">
              <div className="max-w-[75ch] text-muted-foreground">
                <p>{t("projectReports.finance.contractualOnly")}</p>
                <p>{t("projectReports.finance.notCashRevenue")}</p>
              </div>
              <div className={FIGURE_COLUMNS}>
                <Metric
                  label={t("projectReports.finance.quoteTotal")}
                  value={formatVndWithSymbol(report.contractualFinance.quoteGrandTotal)}
                />
                <Metric
                  label={t("projectReports.finance.baseContract")}
                  value={formatVndWithSymbol(report.contractualFinance.contractBaseValue)}
                />
                <Metric
                  label={t("projectReports.finance.approvedVo")}
                  value={formatVndWithSymbol(report.contractualFinance.approvedVariationOrderDelta)}
                />
                <Metric
                  label={t("projectReports.finance.currentContract")}
                  value={formatVndWithSymbol(report.contractualFinance.contractCurrentValue)}
                />
              </div>
              <div className="space-y-4">
                <div>
                  <p className="mb-2 text-sm font-medium">
                    {t("projectReports.finance.quotesByStatus")}
                  </p>
                  <DictionaryMetrics
                    values={report.contractualFinance.quoteTotalsByStatus}
                    emptyLabel={t("projectReports.noStatusData")}
                    valueFormatter={formatVndWithSymbol}
                    labelFormatter={(status) => t(statusKey("quote", status))}
                  />
                </div>
                <div>
                  <p className="mb-2 text-sm font-medium">
                    {t("projectReports.finance.milestoneSchedule")}
                  </p>
                  <p className="mb-2 text-xs text-muted-foreground">
                    {t("projectReports.finance.milestoneExplanation")}
                  </p>
                  <DictionaryMetrics
                    values={report.contractualFinance.milestoneScheduledValuesByStatus}
                    emptyLabel={t("projectReports.finance.noMilestones")}
                    valueFormatter={formatVndWithSymbol}
                    labelFormatter={(status) => t(statusKey("milestone", status))}
                  />
                </div>
              </div>
            </div>
          )}
        </ReportSection>

        {unavailableGroups.length > 0 && (
          <section
            className="grid min-w-0 gap-x-8 gap-y-3 border-t py-5 lg:grid-cols-[13rem_minmax(0,1fr)]"
            aria-labelledby={`project-report-data-quality-${projectValue}`}
          >
            <div>
              <h3 id={`project-report-data-quality-${projectValue}`} className="font-semibold">
                {t("projectReports.unavailableMetrics", {
                  count: report.unavailableMetrics.length,
                })}
              </h3>
              <p className="mt-1 text-xs text-muted-foreground">
                {t("projectReports.dataQuality.summary", { count: unavailableGroups.length })}
              </p>
            </div>
            <ul
              className="min-w-0 divide-y border-y"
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
          </section>
        )}
      </AccordionContent>
    </AccordionItem>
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
        return next;
      },
      { replace: true },
    );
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

        <section className="overflow-hidden rounded-lg border bg-card">
          <div
            className="grid gap-4 border-b p-4 md:grid-cols-3 xl:grid-cols-[minmax(0,1fr)_10rem_10rem_13rem] xl:pr-12"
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

          {!rangeValid ? null : activeQuery.isLoading ? (
            <PageLoading label={t("projectReports.loading")} />
          ) : activeQuery.isError ? (
            <PageError
              message={uiError(activeQuery.error)}
              onRetry={() => void activeQuery.refetch()}
            />
          ) : projects.length === 0 ? (
            <PageEmpty
              message={
                projectId ? t("projectReports.emptyProject") : t("projectReports.emptyPortfolio")
              }
            />
          ) : (
            <>
              <div
                className="hidden gap-4 border-b bg-muted/30 px-4 py-2 text-xs font-medium text-muted-foreground xl:flex"
                aria-hidden
              >
                <div className={ROW_COLUMNS}>
                  <span>{t("operationalProjects.list.projectColumn")}</span>
                  <span>{t("operationalProjects.field.status")}</span>
                  <span>{t("operationalProjects.field.manager")}</span>
                  <span>{t("operationalProjects.field.period")}</span>
                </div>
                <span className="w-4 shrink-0" />
              </div>
              <Accordion
                key={`${projectId ?? ALL_PROJECTS}-${from}-${to}`}
                type="multiple"
                defaultValue={projectId ? [String(projectId)] : []}
              >
                {projects.map((project) => (
                  <ProjectReportCard key={project.project.operationalProjectId} report={project} />
                ))}
              </Accordion>
            </>
          )}

          {generatedAt && (
            <p className="border-t px-4 py-3 text-xs text-muted-foreground">
              {t("projectReports.generatedAt", { value: generatedAt })}
            </p>
          )}
        </section>
      </div>
    </AdminLayout>
  );
}
