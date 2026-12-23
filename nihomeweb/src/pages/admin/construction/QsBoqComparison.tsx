import { type FormEvent, useEffect, useId, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { ListPagination } from "@/components/admin/ListPagination";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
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

export function QsBoqComparison({ projectId }: { projectId: number }) {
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
        <ComparisonResults data={active.data} />
      ) : null}
    </div>
  );
}

function ComparisonResults({ data }: { data: ConstructionBoqComparisonResponse }) {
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
        <ComparisonLines lines={data.lines} />
      ) : (
        <PageEmpty message={text("noBoq")} action={<p>{text("noBoqNext")}</p>} />
      )}
    </>
  );
}

function ComparisonLines({ lines }: { lines: ConstructionBoqComparisonLine[] }) {
  const { t, lang } = useI18n();
  const text = (key: string) => t(`${prefix}.${key}`);
  const id = useId();
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [selected, setSelected] = useState<ConstructionBoqComparisonLine | null>(null);
  const matches = lines.filter((line) =>
    matchesAllTerms(`${line.itemCode} ${line.description}`, search),
  );
  const pageSize = constructionProjectPageSize;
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
  const item = (line: ConstructionBoqComparisonLine) => (
    <>
      <Button
        type="button"
        variant="ghost"
        aria-haspopup="dialog"
        className="h-auto max-w-full flex-col items-start gap-1 whitespace-normal px-0 text-left hover:bg-transparent hover:underline"
        onClick={() => setSelected(line)}
      >
        <span className="max-w-full break-words font-mono text-xs text-info-strong">
          {line.itemCode}
        </span>
        <span className="max-w-full break-words">{line.description}</span>
        <span className="text-xs text-muted-foreground underline underline-offset-2">
          {text("sources")}
        </span>
      </Button>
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

  return (
    <div className="erp-surface min-w-0">
      <div className="space-y-2 p-4">
        <Label htmlFor={`${id}-search`}>{text("search")}</Label>
        <Input
          id={`${id}-search`}
          type="search"
          value={search}
          className="sm:max-w-sm"
          onChange={(event) => {
            setSearch(event.target.value);
            setPage(1);
          }}
        />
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
                    className="group/row cursor-pointer"
                    onClick={(event) => {
                      if ((event.target as HTMLElement).closest("button")) return;
                      const button = event.currentTarget.querySelector("button");
                      button?.focus();
                      button?.click();
                    }}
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
                {item(line)}
                <dl className="grid grid-cols-2 gap-x-3 gap-y-2 sm:grid-cols-3">
                  <div className="min-w-0">
                    <dt className="text-xs text-muted-foreground">{text("unit")}</dt>
                    <dd className="break-words">{line.unit}</dd>
                  </div>
                  {values(line).map((value, index) => (
                    <div key={quantityColumns[index]} className="min-w-0">
                      <dt className="text-xs text-muted-foreground">
                        {text(quantityColumns[index])}
                      </dt>
                      <dd className="break-words tabular-nums">{value}</dd>
                    </div>
                  ))}
                </dl>
              </li>
            ))}
          </ul>
          <div className="border-t p-4">
            <ListPagination
              page={page}
              pageSize={pageSize}
              total={matches.length}
              onPageChange={setPage}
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
            {selected.batches.length === 0 ? (
              <PageEmpty message={text("noSources")} />
            ) : (
              <ul className="divide-y">
                {selected.batches.map((batch) => (
                  <li key={batch.id} className="space-y-2 py-2">
                    <div className="flex flex-wrap justify-between gap-x-3">
                      <span className="break-all font-mono text-sm font-medium">{batch.code}</span>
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
                ))}
              </ul>
            )}
          </DialogContent>
        )}
      </Dialog>
    </div>
  );
}
