import { useRef, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "react-router-dom";
import { ArrowLeft } from "lucide-react";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import AdminLayout from "@/components/layout/AdminLayout";
import { FinanceTabs } from "@/components/admin/finance/FinanceTabs";
import { PageHeader } from "@/components/admin/ListLayout";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Tabs, TabsList, TabsTrigger, TabsContent } from "@/components/ui/tabs";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatMonthName, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { matchesAllTerms } from "@/lib/searchMatch";
import {
  adminApi,
  type ProfitProject,
  type ProfitReport,
  type ProfitTotals,
  type ProjectCostReport,
} from "@/services/adminApi";
import { vnd } from "./cashFlowFormat";

const profitColumns = ["revenue", "cost", "grossProfit", "margin"];
const projectColumns = [...profitColumns, "toDate"];
const costColumns = ["currentBudget", "committed", "actual", "projected", "remaining"];
const row = "grid gap-3 px-4 py-3 xl:grid-cols-[minmax(0,1fr)_minmax(0,3fr)] xl:items-start";
const selectable =
  row +
  " w-full text-left hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring aria-pressed:bg-muted";
const table = "overflow-hidden rounded-xl border bg-card";
const muted = "block text-sm text-muted-foreground";
const warning = "block text-sm text-warning-strong";

function FiguresHeader({ label, columns }: { label: string; columns: string[] }) {
  const { t } = useI18n();
  return (
    <div
      aria-hidden
      className={
        row + " hidden border-b bg-workspace text-xs font-medium text-muted-foreground xl:grid"
      }
    >
      <span>{label}</span>
      <span
        className={
          columns.length === 4
            ? "grid grid-cols-4 gap-3 text-right"
            : "grid grid-cols-5 gap-3 text-right"
        }
      >
        {columns.map((key) => (
          <span key={key}>{t(`projectProfit.column.${key}`)}</span>
        ))}
      </span>
    </div>
  );
}

function Figures({
  columns,
  values,
  summary = false,
}: {
  columns: string[];
  values: ReactNode[];
  summary?: boolean;
}) {
  const { t } = useI18n();
  return (
    <span
      className={
        "grid min-w-0 grid-cols-2 gap-3 xl:text-right " +
        (columns.length === 4 ? "sm:grid-cols-4" : "xl:grid-cols-5")
      }
    >
      {columns.map((key, index) => (
        <span key={key} className="min-w-0">
          <span className={"block text-xs text-muted-foreground " + (summary ? "" : "xl:sr-only")}>
            {t(`projectProfit.column.${key}`)}
          </span>
          <span
            className={
              "block break-words tabular-nums " + (summary ? "font-semibold" : "font-medium")
            }
          >
            {values[index]}
          </span>
        </span>
      ))}
    </span>
  );
}

function ProfitFigures({
  totals,
  toDate,
  summary,
}: {
  totals: ProfitTotals;
  toDate?: ProfitTotals;
  summary?: boolean;
}) {
  const { t } = useI18n();
  const values = [
    vnd(totals.revenue),
    vnd(totals.cost),
    vnd(totals.grossProfit),
    totals.marginPercent == null ? "—" : groupNumber(totals.marginPercent) + "%",
  ];
  if (toDate) values.push(vnd(toDate.grossProfit));
  return (
    <span className="min-w-0 xl:text-right">
      <Figures
        columns={toDate ? projectColumns : profitColumns}
        values={values}
        summary={summary}
      />
      {!totals.hasDocuments && <span className={muted}>{t("projectProfit.noDocuments")}</span>}
    </span>
  );
}

function ProjectList({
  projects,
  open,
}: {
  projects: ProfitProject[];
  open: (id: number) => void;
}) {
  const { t } = useI18n();
  if (!projects.length) return <PageEmpty message={t("projectProfit.empty")} />;
  // Projects with recorded work come first; the server order by code holds within each group.
  const ordered = [...projects].sort(
    (a, b) => Number(b.toDate.hasDocuments) - Number(a.toDate.hasDocuments),
  );
  return (
    <div className={table}>
      <FiguresHeader label={t("register.column.project")} columns={projectColumns} />
      <ul className="divide-y">
        {ordered.map((p) => (
          <li key={p.projectId}>
            <button type="button" className={selectable} onClick={() => open(p.projectId)}>
              <span className="min-w-0 break-words font-semibold">
                {p.projectName}
                <span className={muted}>{p.projectCode}</span>
                {p.gapCount > 0 && (
                  <span className={warning}>
                    {t("projectProfit.gapsTitle")} · {groupNumber(p.gapCount)}
                  </span>
                )}
              </span>
              <ProfitFigures totals={p.year} toDate={p.toDate} />
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

function Profit({ report }: { report: ProfitReport }) {
  const { t, lang } = useI18n();
  const documentsHeading = useRef<HTMLHeadingElement>(null);
  const [month, setMonth] = useState(0);
  const { project, year, gaps } = report;
  const documents = report.documents.filter((d) => !month || Number(d.date.slice(5, 7)) === month);
  const monthLabel = (value: number) =>
    t("cashFlow.monthLabel", {
      month: String(value),
      year: String(year),
      name: formatMonthName(value, lang),
    });
  return (
    <div className="space-y-5">
      <section className="space-y-2">
        <h3 className="font-semibold">{t("cashFlow.yearLabel", { year: String(year) })}</h3>
        <ProfitFigures totals={project.year} toDate={project.toDate} summary />
      </section>
      <section className={table} aria-label={t("projectProfit.monthsTitle")}>
        <FiguresHeader label={t("finance.field.month")} columns={profitColumns} />
        <ul className="divide-y">
          {report.months.map(({ month: value, totals }) => (
            <li key={value}>
              <button
                type="button"
                className={selectable}
                aria-pressed={month === value}
                onClick={() => {
                  setMonth(month === value ? 0 : value);
                  documentsHeading.current?.focus({ preventScroll: true });
                  documentsHeading.current?.scrollIntoView({ block: "start" });
                }}
              >
                <span className="font-medium">{monthLabel(value)}</span>
                {totals.hasDocuments ? (
                  <ProfitFigures totals={totals} />
                ) : (
                  <span className={muted}>{t("projectProfit.noDocuments")}</span>
                )}
              </button>
            </li>
          ))}
        </ul>
      </section>
      <section className="space-y-3">
        <div className="flex flex-wrap items-center gap-3">
          <h3 tabIndex={-1} ref={documentsHeading} className="scroll-mt-20 font-semibold">
            {month
              ? t("cashFlow.documentsMonth", { month: monthLabel(month) })
              : t("cashFlow.documentsYear", { year: String(year) })}
          </h3>
          {month !== 0 && (
            <Button size="sm" variant="outline" onClick={() => setMonth(0)}>
              {t("projectProfit.allMonths")}
            </Button>
          )}
        </div>
        {!documents.length ? (
          <PageEmpty message={t("projectProfit.noDocuments")} />
        ) : (
          <ul className="divide-y rounded-xl border bg-card">
            {documents.map((d) => (
              <li
                key={`${d.kind}-${d.sourceId}-${d.basis}`}
                className="flex flex-col gap-1 p-3 sm:flex-row sm:justify-between"
              >
                <div className="min-w-0 break-words">
                  <p className="font-medium">
                    {t(`projectProfit.kind.${d.kind}`)} · {d.sourceCode}
                  </p>
                  <p className={muted}>
                    {[formatDate(d.date, lang), d.counterparty, d.contractNumber]
                      .filter(Boolean)
                      .join(" · ")}
                  </p>
                  {d.basis !== "Contract" && (
                    <p className={warning}>{t(`projectProfit.costBasis.${d.basis}`)}</p>
                  )}
                </div>
                <span className="font-semibold tabular-nums">{vnd(d.amountVnd)}</span>
              </li>
            ))}
          </ul>
        )}
      </section>
      {gaps.length > 0 && (
        <section className="space-y-3">
          <h3 className="font-semibold">{t("projectProfit.gapsTitle")}</h3>
          <ul className="divide-y rounded-xl border bg-card">
            {gaps.map((g) => (
              <li key={`${g.kind}-${g.contractId}-${g.sourceId}`} className="break-words p-3">
                <p className="font-medium">
                  {[g.counterparty, g.contractNumber].filter(Boolean).join(" · ") || g.sourceCode}
                </p>
                <p className={muted}>
                  {t(`projectProfit.gap.${g.kind}`, {
                    contract: g.contractNumber ?? "—",
                    code: g.sourceCode ?? "—",
                    amount: vnd(g.amountVnd),
                  })}
                </p>
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

function Cost({ report }: { report: ProjectCostReport }) {
  const { t } = useI18n();
  const [search, setSearch] = useState("");
  const [over, setOver] = useState(false);
  const { totals, unallocated } = report;
  const lines = report.lines.filter(
    (l) =>
      (!over || (l.projected > 0 && l.remaining != null && l.remaining < 0)) &&
      matchesAllTerms([l.itemCode, l.description, l.unit].join(" "), search),
  );
  function figures(line: ProjectCostReport["totals"] | ProjectCostReport["lines"][number]) {
    const remaining = line.remaining;
    return [
      vnd(line.currentBudget),
      vnd(line.committed),
      vnd(line.actual),
      vnd(line.projected),
      remaining != null && remaining < 0 ? (
        <span className={warning}>
          {t("projectProfit.cost.overBudget", { amount: vnd(-remaining) })}
        </span>
      ) : (
        vnd(remaining)
      ),
    ];
  }
  const details = (line: Pick<ProjectCostReport["totals"], "originalBudget" | "inStock">) => (
    <span className={muted}>
      <span className="block sm:inline">
        {t("projectProfit.column.originalBudget")} {vnd(line.originalBudget)}
      </span>
      <span className="block sm:ml-4 sm:inline">
        {t("projectProfit.column.inStock")} {vnd(line.inStock)}
      </span>
    </span>
  );
  return (
    <div className="space-y-5">
      <section className="space-y-2">
        <h3 className="font-semibold">{t("projectProfit.cost.toDate")}</h3>
        {!report.hasApprovedBoq && <p className={warning}>{t("projectProfit.cost.noBoq")}</p>}
        <Figures columns={costColumns} values={figures(totals)} summary />
        {details(totals)}
      </section>
      {report.lines.length > 0 && (
        <div className="flex flex-col gap-3 sm:flex-row sm:items-end">
          <div className="space-y-1.5 sm:w-80">
            <Label htmlFor="profit-search">{t("projectProfit.cost.search")}</Label>
            <Input
              id="profit-search"
              type="search"
              value={search}
              onChange={(e) => setSearch(e.target.value)}
            />
          </div>
          <Label className="flex min-h-11 cursor-pointer items-center gap-2">
            <Checkbox checked={over} onCheckedChange={(value) => setOver(value === true)} />
            {t("projectProfit.cost.onlyOver")} ({groupNumber(totals.overBudgetLineCount)})
          </Label>
        </div>
      )}
      {!lines.length ? (
        <PageEmpty
          message={t(report.lines.length ? "common.noResults" : "projectProfit.cost.empty")}
        />
      ) : (
        <div className={table}>
          <FiguresHeader label={t("projectProfit.cost.item")} columns={costColumns} />
          <ul className="divide-y">
            {lines.map((l) => (
              <li key={JSON.stringify([l.itemCode, l.unit])} className={row}>
                <div className="min-w-0 break-words">
                  <p className="font-medium">{l.description}</p>
                  <p className={muted}>{[l.itemCode, l.unit].filter(Boolean).join(" · ")}</p>
                  {!l.inBoq ? (
                    <p className={warning}>{t("projectProfit.cost.notInBoq")}</p>
                  ) : (
                    (l.currentBudget == null || l.partialBudget) && (
                      <p className={warning}>
                        {t(
                          l.partialBudget
                            ? "projectProfit.cost.partialBudgetPrice"
                            : "projectProfit.cost.noBudgetPrice",
                        )}
                      </p>
                    )
                  )}
                  {l.basis !== "Contract" && (
                    <p className={warning}>{t(`projectProfit.costBasis.${l.basis}`)}</p>
                  )}
                </div>
                <div className="min-w-0 space-y-2 xl:text-right">
                  <Figures columns={costColumns} values={figures(l)} />
                  {details(l)}
                  {l.uncountedVo != null && l.uncountedVo !== 0 && (
                    <p className={warning}>
                      {t("projectProfit.cost.uncountedVo", { amount: vnd(l.uncountedVo) })}
                    </p>
                  )}
                </div>
              </li>
            ))}
          </ul>
        </div>
      )}
      {unallocated.length > 0 && (
        <section className="space-y-2">
          <h3 className="font-semibold">
            {t("projectProfit.cost.unallocatedTitle")} · {vnd(totals.unallocated)}
          </h3>
          <p className={muted}>{t("projectProfit.cost.unallocatedHelp")}</p>
          <ul className="divide-y rounded-xl border bg-card">
            {unallocated.map((u) => (
              <li
                className="flex flex-col gap-1 p-3 sm:flex-row sm:justify-between"
                key={u.contractId}
              >
                <div className="min-w-0 break-words">
                  {u.contractNumber} · {u.counterparty}
                  <p className={muted}>
                    {t(
                      u.hasLines
                        ? "projectProfit.cost.appendices"
                        : "projectProfit.cost.contractWithoutLines",
                    )}
                  </p>
                </div>
                <span className="font-semibold tabular-nums">{vnd(u.amountVnd)}</span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

export default function ProjectProfitPage() {
  const { t } = useI18n();
  const uiError = useUiError();
  const [params, setParams] = useSearchParams();
  const currentYear = Number(todayIsoDate().slice(0, 4));
  const year = Number(params.get("year")) || currentYear;
  const projectId = Number(params.get("project")) || null;
  const cost = !!projectId && params.get("tab") === "cost";
  const period = cost ? null : year;
  const years = Array.from({ length: 6 }, (_, i) => currentYear - i);
  if (!years.includes(year)) years.unshift(year);
  const {
    data: result,
    error,
    refetch,
  } = useQuery({
    queryKey: ["project-profit", projectId, period],
    queryFn: async () => {
      if (period == null) return (await adminApi.getProjectCost(projectId)).data;
      if (!projectId) return (await adminApi.listProjectProfit(period)).data;
      return (await adminApi.getProjectProfit(projectId, period)).data;
    },
    retry: false,
    gcTime: 0,
  });
  const data = error ? undefined : result;
  const project = data && !Array.isArray(data) ? ("project" in data ? data.project : data) : null;
  // The rate the server converted with, not the one this browser has cached.
  const rate = Array.isArray(data) ? data[0]?.usdVndRate : project?.usdVndRate;
  const state = error ? (
    <PageError message={uiError(error)} onRetry={() => void refetch()} />
  ) : (
    <ListSkeleton rows={5} />
  );
  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("financeNav.tab.profit")}
          description={`${t("projectProfit.subtitle")} ${t("projectProfit.basisDetail")}`}
          actions={
            !cost && (
              <Select
                value={String(year)}
                onValueChange={(value) => setParams({ ...Object.fromEntries(params), year: value })}
              >
                <SelectTrigger className="w-32" aria-label={t("cashFlow.field.year")}>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  {years.map((value) => (
                    <SelectItem key={value} value={String(value)}>
                      {t("cashFlow.yearLabel", { year: String(value) })}
                    </SelectItem>
                  ))}
                </SelectContent>
              </Select>
            )
          }
        />
        <FinanceTabs section="cash" />
        {rate != null && (
          <p className={muted}>
            {t("projectProfit.basisShort", { rate: groupNumber(rate) })}{" "}
            {t("projectProfit.fineExclusion")}
          </p>
        )}
        {!projectId ? (
          Array.isArray(data) ? (
            <ProjectList
              projects={data}
              open={(id) => setParams({ year: String(year), project: String(id) })}
            />
          ) : (
            state
          )
        ) : (
          <div className="space-y-3">
            <Button
              variant="ghost"
              size="sm"
              className="-ml-3"
              onClick={() => setParams({ year: String(year) })}
            >
              <ArrowLeft className="mr-2 h-4 w-4" />
              {t("cashFlow.action.back")}
            </Button>
            {project && (
              <div className="break-words">
                <h2 className="text-lg font-semibold">{project.projectName}</h2>
                <p className={muted}>{project.projectCode}</p>
              </div>
            )}
            <Tabs
              value={cost ? "cost" : "profit"}
              onValueChange={(tab) =>
                setParams({ project: String(projectId), year: String(year), tab })
              }
            >
              <TabsList className="max-w-full">
                {["profit", "cost"].map((tab) => (
                  <TabsTrigger key={tab} value={tab} className="whitespace-normal">
                    {t(`projectProfit.tab.${tab}`)}
                  </TabsTrigger>
                ))}
              </TabsList>
              <TabsContent value="profit" className="mt-4">
                {data && "project" in data ? <Profit key={data.year} report={data} /> : state}
              </TabsContent>
              <TabsContent value="cost" className="mt-4">
                {data && "lines" in data ? <Cost report={data} /> : state}
              </TabsContent>
            </Tabs>
          </div>
        )}
      </div>
    </AdminLayout>
  );
}
