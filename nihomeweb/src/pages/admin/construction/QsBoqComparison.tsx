import { type FormEvent, useEffect, useId, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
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
const quantityColumns = [
  "original",
  "current",
  "uncountedVo",
  "doneInMonth",
  "doneToDate",
  "waitingVo",
  "percent",
  "percentOfOriginal",
] as const;

const number = (value: number | null) => formatNumber(value, null, { maximumFractionDigits: 3 });
// One decimal, as on the Project progress page.
const percent = (value: number | null) =>
  value == null ? number(null) : `${formatNumber(value, null, { maximumFractionDigits: 1 })}%`;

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

  return (
    <div className="min-w-0 space-y-5">
      <div className="erp-surface flex min-w-0 flex-wrap items-end gap-4 p-4">
        {latest && latest.groups.length >= 2 && (
          <div className="min-w-0 space-y-2">
            <Label htmlFor={`${id}-contract`}>{t("construction.qs.contract")}</Label>
            <Select
              value={
                latest.groups.some((group) => String(group.contractId) === contract)
                  ? contract!
                  : String(latest.contractId)
              }
              onValueChange={(value) => updateFilters({ boqContractId: value })}
            >
              <SelectTrigger
                id={`${id}-contract`}
                className="w-full pointer-coarse:min-h-11 sm:w-56"
              >
                <SelectValue placeholder={t("construction.qs.selectContract")} />
              </SelectTrigger>
              <SelectContent>
                {latest.groups.map((group, index) => (
                  <SelectItem key={group.contractId} value={String(group.contractId)}>
                    {group.code || t(`${prefix}.unnamedContract`, { number: number(index + 1) })}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
          </div>
        )}
        <form onSubmit={submitMonth} className="flex min-w-0 flex-wrap items-end gap-2">
          <div className="min-w-0 space-y-2">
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
              className="w-full sm:w-44"
            />
          </div>
          <Button type="submit" variant="outline">
            {t(`${prefix}.applyMonth`)}
          </Button>
        </form>
      </div>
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
      ) : active.data ? (
        <ComparisonResults data={active.data} filters={filters} onFiltersChange={onFiltersChange} />
      ) : null}
    </div>
  );
}

function ComparisonResults({
  data,
  ...lineFilters
}: { data: ConstructionBoqComparisonResponse } & LineFilterProps) {
  const { t } = useI18n();
  const text = (key: string, count?: number) =>
    t(`${prefix}.${key}`, count === undefined ? undefined : { count: number(count) });
  const money = (value: number | null) =>
    value == null ? text("noData") : t(`${prefix}.vnd`, { value: number(value) });
  const hasBoq = data.state !== "NoApprovedBoq";

  return (
    <>
      {hasBoq && (
        <dl className="erp-surface grid gap-4 p-4 sm:grid-cols-2 xl:grid-cols-4">
          <div>
            <dt className="text-sm text-muted-foreground">{text("total")}</dt>
            <dd className="mt-1 text-lg font-semibold tabular-nums">
              {data.percent == null ? text("noData") : percent(data.percent)}
            </dd>
            {data.percent == null && !data.lines.some((line) => line.batches.length > 0) && (
              <dd className="text-xs text-muted-foreground">{text("noApprovedBatches")}</dd>
            )}
          </div>
          {data.showMoney && (
            <>
              <div>
                <dt className="text-sm text-muted-foreground">{text("currentValue")}</dt>
                <dd className="mt-1 font-semibold tabular-nums">{money(data.currentValue)}</dd>
                <dd className="text-xs text-muted-foreground">{text("currentValueSource")}</dd>
              </div>
              <div>
                <dt className="text-sm text-muted-foreground">{text("certifiedValue")}</dt>
                <dd className="mt-1 font-semibold tabular-nums">{money(data.certifiedValue)}</dd>
                <dd className="text-xs text-muted-foreground">{text("certifiedValueSource")}</dd>
              </div>
              <div>
                <dt className="text-sm text-muted-foreground">{text("actualCost")}</dt>
                <dd className="mt-1 font-semibold">{text("noActualCost")}</dd>
              </div>
            </>
          )}
        </dl>
      )}
      {((hasBoq && !data.baselineFrozen) ||
        data.pendingCmBatchCount > 0 ||
        data.unassignedBatchCount > 0 ||
        data.excludedLineCount > 0) && (
        <div className="space-y-2">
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
      {hasBoq ? (
        <ComparisonLines data={data} {...lineFilters} />
      ) : (
        <PageEmpty message={text("noBoq")} action={<p>{text("noBoqNext")}</p>} />
      )}
    </>
  );
}

function ComparisonLines({
  data: { lines, contractId, month },
  filters,
  onFiltersChange,
}: { data: ConstructionBoqComparisonResponse } & LineFilterProps) {
  const { t, lang } = useI18n();
  const text = (key: string) => t(`${prefix}.${key}`);
  const id = useId();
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
  const values = (line: ConstructionBoqComparisonLine) => {
    const hasBatches = line.batches.length > 0;
    return [
      number(line.original),
      number(line.current),
      number(line.uncountedVo),
      number(hasBatches ? line.doneInMonth : null),
      number(hasBatches ? line.doneToDate : null),
      number(hasBatches ? line.waitingVo : null),
      hasBatches ? percent(line.percent) : text("noData"),
      percent(hasBatches ? line.percentOfOriginal : null),
    ];
  };
  const item = (line: ConstructionBoqComparisonLine, showUnit = false) => {
    const heading = (
      <>
        <span className="max-w-full break-words font-mono text-xs text-info-strong">
          {line.itemCode}
        </span>
        <span className="max-w-full break-words">
          {line.description}
          {showUnit && line.unit && <span className="text-muted-foreground"> ({line.unit})</span>}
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
      </>
    );
  };

  return (
    <div className="erp-surface min-w-0">
      <div className="space-y-2 p-4">
        <div className="flex flex-wrap items-end gap-x-4 gap-y-2">
          <div className="min-w-0 basis-full space-y-2 sm:max-w-sm sm:basis-80">
            <Label htmlFor={`${id}-search`}>{text("search")}</Label>
            <Input
              id={`${id}-search`}
              type="search"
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
                onFiltersChange({ ...filters, needsReview: checked === true, page: undefined })
              }
            />
            {text("needsReview")}
          </Label>
        </div>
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
              <TableHeader>
                <TableRow>
                  <TableHead scope="col" sticky className="min-w-40">
                    {text("item")}
                  </TableHead>
                  <TableHead scope="col">{text("unit")}</TableHead>
                  {quantityColumns.map((key) => (
                    <TableHead key={key} scope="col" numeric className="min-w-20 whitespace-normal">
                      {text(key)}
                    </TableHead>
                  ))}
                </TableRow>
              </TableHeader>
              <TableBody>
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
                    <TableCell sticky className="max-w-72">
                      {item(line)}
                    </TableCell>
                    <TableCell>{line.unit}</TableCell>
                    {values(line).map((value, index) => (
                      <TableCell key={quantityColumns[index]} numeric>
                        {value}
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
                {item(line, true)}
                <dl className="grid grid-cols-2 gap-x-3 gap-y-2 sm:grid-cols-3">
                  {values(line).map((value, index) => {
                    const column = quantityColumns[index];
                    if (
                      (column === "uncountedVo" && line.uncountedVo === 0) ||
                      (column === "waitingVo" && line.waitingVo === 0) ||
                      ((column === "original" || column === "percentOfOriginal") &&
                        line.original === line.current)
                    ) {
                      return null;
                    }
                    return (
                      <div key={column} className="min-w-0">
                        <dt className="text-xs text-muted-foreground">{text(column)}</dt>
                        <dd className="break-words tabular-nums">{value}</dd>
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
    </div>
  );
}
