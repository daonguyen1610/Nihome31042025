import { type FormEvent, useEffect, useId, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { ListPanelFrame } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { matchesAllTerms } from "@/lib/searchMatch";
import { adminApi } from "@/services/adminApi";
import type {
  ConstructionBoqComparisonLine,
  ConstructionBoqComparisonResponse,
} from "@/services/admin/constructionApi";
import { constructionProjectPageSize } from "./useConstructionProjectPage";

const prefix = "construction.qs.comparison";
const columnGroups = [
  { key: "boq", span: 3 },
  { key: "done", span: 3 },
  { key: "ratio", span: 2 },
];
const planGroup = { key: "plan", span: 4 };
const quantityColumns = [
  "original",
  "current",
  "uncountedVo",
  "doneInMonth",
  "doneToDate",
  "waitingVo",
  "percent",
  "percentOfOriginal",
  "planInMonth",
  "planToDate",
  "planPercent",
  "variance",
] as const;
const planColumns = ["planInMonth", "planToDate", "planPercent", "variance"] as const;

const cardColumns = [
  "doneToDate",
  "current",
  "doneInMonth",
  "original",
  "uncountedVo",
  "waitingVo",
  "percentOfOriginal",
  ...planColumns,
] as const;

const number = (value: number | null) => formatNumber(value, null, { maximumFractionDigits: 3 });
// One decimal, as on the Project progress page.
const percent = (value: number | null) =>
  value == null ? number(null) : `${formatNumber(value, null, { maximumFractionDigits: 1 })}%`;
type Translate = ReturnType<typeof useI18n>["t"];
const variance = (value: number | null, t: Translate) => {
  if (value == null) return t(`${prefix}.noData`);
  const points = Math.round(value * 10) / 10;
  return t(`${prefix}.${points > 0 ? "ahead" : points < 0 ? "behind" : "onPlan"}`, {
    points: formatNumber(Math.abs(points), null, { maximumFractionDigits: 1 }),
  });
};

export type ComparisonFilters = {
  search: string;
  needsReview: boolean;
  page?: { contractId: number; month: string; index: number };
};

const defaultFilters: ComparisonFilters = { search: "", needsReview: false };

type LineFilterProps = {
  filters: ComparisonFilters;
  onFiltersChange: (filters: ComparisonFilters) => void;
};

export function QsBoqComparison({
  projectId,
  filters = defaultFilters,
  onFiltersChange,
}: {
  projectId: number;
  filters?: ComparisonFilters;
  onFiltersChange: LineFilterProps["onFiltersChange"];
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const id = useId();
  const [params, setParams] = useSearchParams();
  const contract = params.get("boqContractId");
  const month = params.get("boqMonth") || null;
  const [attempt, setAttempt] = useState(0);
  const [result, setResult] = useState<{
    contract: string | null;
    month: string | null;
    attempt: number;
    data?: ConstructionBoqComparisonResponse;
    error?: string;
  }>();
  const [latest, setLatest] = useState<ConstructionBoqComparisonResponse>();

  useEffect(() => {
    const request = { contract, month, attempt };
    const contractId = contract === null ? undefined : Number(contract);
    if (contractId !== undefined && (!Number.isSafeInteger(contractId) || contractId <= 0)) {
      setResult({ ...request, error: t(`${prefix}.error.contract`) });
      return;
    }
    const controller = new AbortController();
    void adminApi
      .getConstructionBoqComparison(
        projectId,
        { contractId, month: month ?? undefined },
        controller.signal,
      )
      .then(({ data }) => {
        if (controller.signal.aborted) return;
        setLatest(data);
        setResult({ ...request, data });
      })
      .catch((cause: unknown) => {
        if (!controller.signal.aborted) setResult({ ...request, error: uiError(cause) });
      });
    return () => controller.abort();
  }, [attempt, contract, month, projectId, t, uiError]);

  const active =
    result?.contract === contract && result.month === month && result.attempt === attempt
      ? result
      : undefined;

  const updateFilters = (updates: { boqContractId?: string; boqMonth?: string }) =>
    setParams((current) => {
      const next = new URLSearchParams(current);
      for (const [key, value] of Object.entries(updates)) {
        if (value) next.set(key, value);
        else next.delete(key);
      }
      return next;
    });

  const submitMonth = (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    const selected = String(new FormData(event.currentTarget).get("month") ?? "");
    if (!selected && month === null) {
      event.currentTarget.reset();
      return;
    }
    if (selected !== (month ?? latest?.month)) updateFilters({ boqMonth: selected });
  };

  const data = active?.data;
  const hasBoq = data && data.state !== "NoApprovedBoq";

  return (
    <div className="min-w-0 space-y-5">
      {data && <ComparisonSummary data={data} />}
      {hasBoq && data.months.length > 0 && <ComparisonMonths data={data} />}
      <ListPanelFrame
        toolbar={
          <div className="flex w-full min-w-0 flex-wrap items-end gap-3">
            <form
              onSubmit={submitMonth}
              className="flex w-full min-w-0 flex-wrap items-end gap-2 sm:w-auto"
            >
              <div className="min-w-0 flex-1 space-y-2 sm:flex-none">
                <Label htmlFor={`${id}-month`}>{t(`${prefix}.month`)}</Label>
                <Input
                  key={`${latest?.contractId}:${month ?? latest?.month}`}
                  id={`${id}-month`}
                  name="month"
                  type="month"
                  min="2000-01"
                  max="2100-12"
                  pattern="[0-9]{4}-(0[1-9]|1[0-2])"
                  placeholder={t(`${prefix}.monthFormat`)}
                  defaultValue={month ?? latest?.month ?? ""}
                  className="w-full sm:w-44 pointer-coarse:min-h-11"
                />
              </div>
              <Button type="submit" variant="outline">
                {t(`${prefix}.applyMonth`)}
              </Button>
            </form>
            {latest && latest.groups.length >= 2 && (
              <div className="w-full min-w-0 space-y-2 sm:w-44">
                <Label htmlFor={`${id}-contract`}>{t("construction.qs.contract")}</Label>
                <Select
                  value={
                    latest.groups.some((group) => String(group.contractId) === contract)
                      ? contract!
                      : String(latest.contractId)
                  }
                  onValueChange={(value) => updateFilters({ boqContractId: value })}
                >
                  <SelectTrigger id={`${id}-contract`} className="w-full pointer-coarse:min-h-11">
                    <SelectValue placeholder={t("construction.qs.selectContract")} />
                  </SelectTrigger>
                  <SelectContent>
                    {latest.groups.map((group, index) => (
                      <SelectItem key={group.contractId} value={String(group.contractId)}>
                        {group.code ||
                          t(`${prefix}.unnamedContract`, { number: number(index + 1) })}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
              </div>
            )}
            {hasBoq && (
              <>
                <div className="min-w-0 flex-auto basis-full space-y-2 sm:basis-48">
                  <Label htmlFor={`${id}-search`}>{t(`${prefix}.search`)}</Label>
                  <Input
                    id={`${id}-search`}
                    type="search"
                    className="pointer-coarse:min-h-11"
                    value={filters.search}
                    onChange={(event) =>
                      onFiltersChange({ ...filters, search: event.target.value, page: undefined })
                    }
                  />
                </div>
                <Label
                  htmlFor={`${id}-needs-review`}
                  className="flex min-h-11 cursor-pointer items-center gap-2 leading-normal sm:min-h-9 pointer-coarse:min-h-11"
                >
                  <Checkbox
                    id={`${id}-needs-review`}
                    checked={filters.needsReview}
                    onCheckedChange={(checked) =>
                      onFiltersChange({
                        ...filters,
                        needsReview: checked === true,
                        page: undefined,
                      })
                    }
                  />
                  {t(`${prefix}.needsReview`)}
                </Label>
              </>
            )}
          </div>
        }
      >
        {!active ? (
          <PageLoading />
        ) : active.error ? (
          <>
            <PageError message={active.error} onRetry={() => setAttempt((value) => value + 1)} />
            {(contract !== null || month !== null) && (
              <Button
                type="button"
                variant="outline"
                onClick={() => updateFilters({ boqContractId: "", boqMonth: "" })}
              >
                {t(`${prefix}.resetFilters`)}
              </Button>
            )}
          </>
        ) : data ? (
          hasBoq ? (
            <ComparisonLines data={data} filters={filters} onFiltersChange={onFiltersChange} />
          ) : (
            <PageEmpty message={t(`${prefix}.noBoq`)} action={<p>{t(`${prefix}.noBoqNext`)}</p>} />
          )
        ) : null}
      </ListPanelFrame>
    </div>
  );
}

function ComparisonSummary({ data }: { data: ConstructionBoqComparisonResponse }) {
  const { t } = useI18n();
  const text = (key: string, count?: number) =>
    t(`${prefix}.${key}`, count === undefined ? undefined : { count: number(count) });
  const money = (value: number | null) =>
    value == null ? text("noData") : t(`${prefix}.vnd`, { value: number(value) });
  const hasBoq = data.state !== "NoApprovedBoq";
  const items = [
    {
      label: text("total"),
      value: data.percent == null ? text("noData") : percent(data.percent),
      note:
        data.percent == null && !data.lines.some((line) => line.batches.length > 0)
          ? text("noApprovedBatches")
          : undefined,
    },
  ];
  if (data.planVersion != null) {
    items.push(
      {
        label: text("planTotal"),
        value: data.planPercent == null ? text("noData") : percent(data.planPercent),
        note: t(`${prefix}.planVersion`, { version: data.planVersion }),
      },
      {
        label: text("planVariance"),
        value: variance(data.planVariance, t),
        note: text("viewOnly"),
      },
    );
  }
  if (data.showMoney) {
    items.push(
      { label: text("originalValue"), value: money(data.originalValue), note: undefined },
      {
        label: text("currentValue"),
        value: money(data.currentValue),
        note: text("currentValueSource"),
      },
      {
        label: text("certifiedValue"),
        value: money(data.certifiedValue),
        note: text("certifiedValueSource"),
      },
      { label: text("actualCost"), value: text("noActualCost"), note: undefined },
    );
  }

  return (
    <>
      {hasBoq && (
        <KeyFigureStrip
          items={items}
          className={data.showMoney ? "[&>div]:justify-start" : "sm:grid-cols-1"}
        />
      )}
      {((hasBoq && !data.baselineFrozen) ||
        data.pendingCmBatchCount > 0 ||
        data.unassignedBatchCount > 0 ||
        data.excludedLineCount > 0 ||
        data.unplannedLineCount > 0 ||
        (hasBoq && data.planVersion == null)) && (
        <div className="space-y-1">
          {hasBoq && data.planVersion == null && (
            <InlineWarning message={t("construction.qs.plan.noPublished")} />
          )}
          {data.unplannedLineCount > 0 && (
            <InlineWarning message={text("unplanned", data.unplannedLineCount)} />
          )}
          {hasBoq && !data.baselineFrozen && <InlineWarning message={text("unfrozen")} />}
          {data.pendingCmBatchCount > 0 && (
            <InlineWarning message={text("pending", data.pendingCmBatchCount)} />
          )}
          {data.unassignedBatchCount > 0 && (
            <InlineWarning message={text("unassigned", data.unassignedBatchCount)} />
          )}
          {data.excludedLineCount > 0 && (
            <InlineWarning message={text("excluded", data.excludedLineCount)} />
          )}
        </div>
      )}
    </>
  );
}

function ComparisonMonths({ data }: { data: ConstructionBoqComparisonResponse }) {
  const { t } = useI18n();
  const text = (key: string) => t(`${prefix}.${key}`);
  const today = new Date();
  const currentMonth = `${today.getFullYear()}-${String(today.getMonth() + 1).padStart(2, "0")}`;
  const value = (amount: number | null) => (amount == null ? text("noData") : number(amount));
  const share = (amount: number | null) => (amount == null ? text("noData") : percent(amount));
  const columns = [
    "month",
    "planPercent",
    "donePlanned",
    "variance",
    "doneAll",
    ...(data.showMoney ? ["planValue", "doneValue"] : []),
  ];
  return (
    <section className="min-w-0 space-y-2">
      <h3 className="text-sm font-semibold">{text("byMonth")}</h3>
      <div
        className="min-w-0 overflow-hidden rounded-lg border bg-card"
        role="region"
        aria-label={text("byMonth")}
        tabIndex={0}
      >
        <Table role="table" className="block xl:table">
          <TableHeader className="hidden xl:table-header-group">
            <TableRow>
              {columns.map((column) => (
                <TableHead key={column} scope="col" numeric={column !== "month"}>
                  {text(`monthColumn.${column}`)}
                </TableHead>
              ))}
            </TableRow>
          </TableHeader>
          <TableBody role="rowgroup" className="block divide-y xl:table-row-group">
            {data.months.map((row) => (
              <TableRow
                key={row.month}
                role="row"
                className="grid grid-cols-2 gap-3 p-3 xl:table-row xl:p-0"
                data-state={row.month === data.month ? "selected" : ""}
              >
                <TableCell
                  role="cell"
                  className="col-span-2 min-w-0 p-0 font-medium xl:px-3 xl:py-2.5"
                >
                  {row.month.split("-").reverse().join("/")}
                  {(row.backdated || row.month === currentMonth) && (
                    <span className="block text-xs text-muted-foreground">
                      {text(row.backdated ? "backdated" : "unfinished")}
                    </span>
                  )}
                </TableCell>
                {[
                  share(row.planPercent),
                  share(row.donePercent),
                  variance(row.variance, t),
                  share(row.allPercent),
                  ...(data.showMoney ? [value(row.planValue), value(row.doneValue)] : []),
                ].map((amount, index) => (
                  <TableCell
                    key={columns[index + 1]}
                    role="cell"
                    className="min-w-0 p-0 tabular-nums [overflow-wrap:anywhere] xl:px-3 xl:py-2.5 xl:text-right"
                  >
                    <span className="block text-xs text-muted-foreground xl:hidden">
                      {text(`monthColumn.${columns[index + 1]}`)}
                    </span>
                    {amount}
                  </TableCell>
                ))}
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
    </section>
  );
}

function ComparisonLines({
  data: { lines, contractId, month, planVersion },
  filters,
  onFiltersChange,
}: { data: ConstructionBoqComparisonResponse } & LineFilterProps) {
  const { t, lang } = useI18n();
  const text = (key: string) => t(`${prefix}.${key}`);
  const [params] = useSearchParams();
  const [selected, setSelected] = useState<ConstructionBoqComparisonLine | null>(null);
  const matches = lines.filter(
    (line) =>
      (!filters.needsReview || line.issue || line.overBoq || line.waitingVo > 0) &&
      matchesAllTerms(`${line.itemCode} ${line.description}`, filters.search),
  );
  const pageSize = constructionProjectPageSize;
  const savedPage = filters.page;
  const page =
    savedPage?.contractId === contractId && savedPage.month === month
      ? Math.min(savedPage.index, Math.max(1, Math.ceil(matches.length / pageSize)))
      : 1;
  const visible = matches.slice((page - 1) * pageSize, page * pageSize);
  const planned = planVersion != null;
  const columns = planned
    ? quantityColumns
    : quantityColumns.filter((column) => !(planColumns as readonly string[]).includes(column));
  const amountFor = (
    line: ConstructionBoqComparisonLine,
    column: (typeof quantityColumns)[number],
  ) =>
    line.batches.length ||
    column === "original" ||
    column === "current" ||
    column === "uncountedVo" ||
    (planColumns as readonly string[]).includes(column)
      ? line[column]
      : null;
  const value = (line: ConstructionBoqComparisonLine, column: (typeof quantityColumns)[number]) => {
    const hasBatches = line.batches.length > 0;
    if (column === "percent") {
      if (!hasBatches) return text("noData");
      if (line.percent == null) return percent(null);
      return (
        <div className="relative">
          <span
            className={
              line.overBoq
                ? "text-warning-strong"
                : line.percent === 0
                  ? "text-muted-foreground"
                  : undefined
            }
          >
            {percent(line.percent)}
          </span>
          <div
            aria-hidden="true"
            className="mt-1 h-1 overflow-hidden rounded-full bg-muted xl:absolute xl:inset-x-0 xl:top-full"
          >
            <div
              className={line.overBoq ? "h-full bg-warning-strong" : "h-full bg-muted-foreground"}
              style={{ width: `${Math.min(100, Math.max(0, line.percent))}%` }}
            />
          </div>
        </div>
      );
    }
    const amount = amountFor(line, column);
    if (column === "variance") return variance(amount, t);
    return (
      <span className={amount === 0 ? "text-muted-foreground" : undefined}>
        {column === "percentOfOriginal" || column === "planPercent"
          ? percent(amount)
          : number(amount)}
      </span>
    );
  };
  const item = (line: ConstructionBoqComparisonLine) => {
    const heading = (
      <>
        <span className="max-w-full break-words">{line.description}</span>
        <span className="flex max-w-full flex-wrap items-center gap-2 text-xs text-muted-foreground">
          <span className="max-w-full break-words rounded-md border border-info/30 bg-info-soft px-2 font-mono text-info-strong">
            {line.itemCode}
          </span>
          <span className="max-w-full break-words">{line.unit}</span>
        </span>
      </>
    );
    return (
      <>
        {line.batches.length > 0 ? (
          <Button
            type="button"
            variant="ghost"
            aria-haspopup="dialog"
            className="h-auto max-w-full flex-col items-start gap-1 whitespace-normal px-0 text-left hover:bg-transparent"
            onClick={() => setSelected(line)}
          >
            {heading}
            <span className="text-xs text-muted-foreground underline underline-offset-2">
              {text("sources")}
            </span>
          </Button>
        ) : (
          <div className="flex min-w-0 flex-col gap-1 text-sm font-medium">{heading}</div>
        )}
        {line.overBoq && (
          <p className="text-xs font-medium text-warning-strong">
            {text(
              line.waitingVo > 0 && line.doneToDate >= line.current ? "overBoqWaiting" : "overBoq",
            )}
          </p>
        )}
        {line.issue && <p className="text-xs text-warning-strong">{text(`issue.${line.issue}`)}</p>}
        {planned && !line.issue && line.planTotal != null && (
          <p className="text-xs text-warning-strong">
            {line.planTotal === 0
              ? text("notPlanned")
              : line.planTotal < line.current
                ? text("partlyPlanned")
                : (line.planPercent ?? 0) > 100 && text("planOverBoq")}
          </p>
        )}
      </>
    );
  };

  return (
    <>
      <div className="space-y-1 px-4 py-2">
        <p className="text-xs text-muted-foreground">{text("abbreviations")}</p>
        {lines.some((line) => line.waitingVo > 0) && (
          <p className="text-xs text-muted-foreground">{text("waitingVoNote")}</p>
        )}
      </div>
      {matches.length === 0 ? (
        <div className="px-4 pb-4">
          <PageEmpty message={text("noMatches")} />
        </div>
      ) : (
        <>
          <div
            className="hidden min-w-0 overflow-x-auto xl:block [&>div]:overflow-visible"
            role="region"
            aria-label={text("title")}
            tabIndex={0}
          >
            <Table>
              <colgroup span={1} />
              {(planned ? [...columnGroups, planGroup] : columnGroups).map(({ key, span }) => (
                <colgroup key={key} span={span} />
              ))}
              <TableHeader className="bg-workspace/65">
                <TableRow>
                  <TableHead scope="col" rowSpan={2} sticky className="w-60 min-w-48 bg-workspace">
                    {text("item")}
                  </TableHead>
                  {(planned ? [...columnGroups, planGroup] : columnGroups).map(({ key, span }) => (
                    <TableHead
                      key={key}
                      scope="colgroup"
                      colSpan={span}
                      className="h-8 border-l text-center text-foreground"
                    >
                      {text(`group.${key}`)}
                    </TableHead>
                  ))}
                </TableRow>
                <TableRow className="[&>th:nth-child(4)]:border-l [&>th:nth-child(7)]:border-l [&>th:nth-child(9)]:border-l">
                  {columns.map((key) => (
                    <TableHead
                      key={key}
                      scope="col"
                      numeric
                      className="min-w-20 whitespace-normal px-2 py-2"
                    >
                      {text(`column.${key}`)}
                    </TableHead>
                  ))}
                </TableRow>
              </TableHeader>
              <TableBody className="[&_td:nth-child(5)]:border-l [&_td:nth-child(8)]:border-l [&_td:nth-child(10)]:border-l">
                {visible.map((line) => (
                  <TableRow
                    key={JSON.stringify([line.itemCode, line.unit])}
                    className={line.batches.length > 0 ? "group/row cursor-pointer" : undefined}
                    onClick={
                      line.batches.length > 0
                        ? (event) => {
                            if ((event.target as HTMLElement).closest("button")) return;
                            const button = event.currentTarget.querySelector("button");
                            button?.focus();
                            button?.click();
                          }
                        : undefined
                    }
                  >
                    <TableCell sticky className="max-w-72 group-hover/row:bg-workspace">
                      {item(line)}
                    </TableCell>
                    {columns.map((column) => (
                      <TableCell key={column} numeric className="px-2">
                        {value(line, column)}
                      </TableCell>
                    ))}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
          <ul className="divide-y border-t xl:hidden">
            {visible.map((line) => (
              <li
                key={JSON.stringify([line.itemCode, line.unit])}
                className="min-w-0 space-y-2 p-4"
              >
                {item(line)}
                <div className="space-y-1 break-words tabular-nums">
                  <div className="text-xs text-muted-foreground">{text("percent")}</div>
                  <div
                    className={
                      amountFor(line, "percent") == null
                        ? "text-sm text-muted-foreground"
                        : "text-xl font-semibold"
                    }
                  >
                    {value(line, "percent")}
                  </div>
                </div>
                <dl className="grid grid-cols-2 gap-x-3 gap-y-2">
                  {(planned
                    ? cardColumns
                    : cardColumns.filter(
                        (column) => !(planColumns as readonly string[]).includes(column),
                      )
                  ).map((column) => {
                    const withUnit = column === "doneToDate" || column === "current";
                    if (column === "original" || column === "percentOfOriginal") {
                      if (line.original === line.current) return null;
                    } else if (
                      !withUnit &&
                      column !== "doneInMonth" &&
                      !(planColumns as readonly string[]).includes(column) &&
                      !amountFor(line, column)
                    ) {
                      return null;
                    }
                    return (
                      <div key={column} className="min-w-0">
                        <dt className="text-xs text-muted-foreground">{text(column)}</dt>
                        <dd className="break-words tabular-nums">
                          {value(line, column)}
                          {withUnit && amountFor(line, column) != null && ` ${line.unit}`}
                        </dd>
                      </div>
                    );
                  })}
                </dl>
              </li>
            ))}
          </ul>
          <div className="border-t p-4">
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={matches.length}
              onPageChange={(index) =>
                onFiltersChange({ ...filters, page: { contractId, month, index } })
              }
            />
          </div>
        </>
      )}
      <Dialog
        open={selected !== null}
        onOpenChange={(open) => {
          if (!open) setSelected(null);
        }}
      >
        {selected && (
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{text("sources")}</DialogTitle>
              <DialogDescription className="break-words">
                {selected.itemCode} · {selected.description} ({selected.unit})
              </DialogDescription>
            </DialogHeader>
            <ul className="divide-y">
              {selected.batches.map((batch) => {
                const next = new URLSearchParams(params);
                next.set("batchId", String(batch.id));
                next.delete("view");
                next.delete("contractId");
                return (
                  <li key={batch.id} className="space-y-2 py-2">
                    <div className="flex flex-wrap justify-between gap-x-3">
                      <Link
                        to={{ search: next.toString() }}
                        className="break-all font-mono text-sm font-medium text-info-strong underline underline-offset-2"
                      >
                        {batch.code}
                      </Link>
                      <span className="text-sm text-muted-foreground">
                        {text("periodTo")} {formatDate(batch.periodTo, lang)}
                      </span>
                    </div>
                    <dl className="grid grid-cols-2 gap-2">
                      <div>
                        <dt className="text-xs text-muted-foreground">{text("sourceQuantity")}</dt>
                        <dd className="tabular-nums">{number(batch.quantity)}</dd>
                      </div>
                      <div>
                        <dt className="text-xs text-muted-foreground">{text("waitingVo")}</dt>
                        <dd className="tabular-nums">{number(batch.waitingVo)}</dd>
                      </div>
                    </dl>
                  </li>
                );
              })}
            </ul>
          </DialogContent>
        )}
      </Dialog>
    </>
  );
}
