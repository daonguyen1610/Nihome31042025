import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";

import { RegisterTable } from "@/components/admin/RegisterTable";
import { WorkBlockCard } from "@/components/admin/dashboard/WorkBlock";
import { ListSkeleton, PageError } from "@/components/PageState";
import { Dialog, DialogContent, DialogHeader, DialogTitle } from "@/components/ui/dialog";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { vnd } from "@/pages/admin/finance/cashFlowFormat";
import {
  financeApi,
  type FinanceContractRow,
  loansApi,
  type FinanceDirection,
} from "@/services/admin/financeApi";
import { useAppSelector } from "@/store";

import { canSeeCashOverview, canSeeContractOverview } from "./financeSections";

const YEARS_SHOWN = 3;

type Figure = {
  key: string;
  /** The rows behind the figure: the number and its list come from the same filter. */
  has: (row: FinanceContractRow) => boolean;
  /** Absent for a figure that counts contracts. */
  amount?: (row: FinanceContractRow) => number | null;
  /** Belongs to the figure above it. */
  sub?: boolean;
  performed?: boolean;
};

const amountFigure = (
  key: string,
  amount: (row: FinanceContractRow) => number | null,
  sub?: boolean,
): Figure => ({ key, amount, sub, has: (row) => !!amount(row) });

const signed = (row: FinanceContractRow) => row.signedValueVnd !== null;

const performedFigure = (
  key: string,
  amount: (row: FinanceContractRow) => number | null,
): Figure => ({
  key,
  amount,
  has: (row) => amount(row) !== null,
  performed: true,
});

function figuresOf(direction: FinanceDirection, rows: FinanceContractRow[]): Figure[] {
  const sale = direction === "Upstream";
  // Null on every row means the person may not see it, not that it is zero.
  const visible = (pick: (row: FinanceContractRow) => unknown) =>
    rows.some((row) => pick(row) !== null);
  return [
    { key: "signedCount", has: signed },
    { key: "unsignedCount", has: (row) => !signed(row) },
    amountFigure("signedValue", (row) => row.signedValueVnd),
    performedFigure(sale ? "performedSale" : "performedQs", (row) => row.performedQsVnd),
    ...(sale ? [] : [performedFigure("performedReceipt", (row) => row.performedReceiptVnd)]),
    {
      key: "noPerformed",
      has: (row) => signed(row) && row.performedQsVnd === null && row.performedReceiptVnd === null,
    },
    amountFigure(sale ? "receivable" : "payable", (row) => row.remainingVnd),
    ...(sale
      ? [
          amountFigure("overdue", (row) => row.overdueVnd, true),
          amountFigure("dueSoon", (row) => row.dueSoonVnd, true),
          amountFigure("notScheduled", (row) => row.notScheduledVnd, true),
        ]
      : []),
    amountFigure("liquidated", (row) => (row.liquidatedWithMoney ? row.remainingVnd : null), true),
    ...(!sale && visible((row) => row.pendingReadyVnd)
      ? [
          amountFigure("pendingReady", (row) => row.pendingReadyVnd, true),
          amountFigure("pendingApproved", (row) => row.pendingApprovedVnd, true),
          { key: "paidByHand", has: (row: FinanceContractRow) => !!row.paidByHandWithoutRequest },
        ]
      : []),
  ];
}

const totalOf = (figure: Figure, rows: FinanceContractRow[]) =>
  figure.amount
    ? vnd(rows.reduce((sum, row) => sum + (figure.amount?.(row) ?? 0), 0))
    : groupNumber(rows.length);

function FigureDialog({
  title,
  figure,
  rows,
  onClose,
}: {
  title: string;
  figure: Figure;
  rows: FinanceContractRow[];
  onClose: () => void;
}) {
  const { t } = useI18n();
  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] w-[95vw] max-w-3xl overflow-y-auto">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
        </DialogHeader>
        <p className="text-sm font-medium tabular-nums">
          {t("financeOverview.total")}: {totalOf(figure, rows)}
        </p>
        <RegisterTable<FinanceContractRow & { id: number }>
          label={title}
          rows={rows.map((row) => ({ ...row, id: row.contractId }))}
          emptyMessage={t("financeOverview.empty")}
          columns={[
            {
              header: t("financeOverview.column.contract"),
              cell: (row) => (
                <Link
                  to={`/admin/contracts/${row.contractId}`}
                  className="inline-flex items-center font-medium underline-offset-4 hover:underline focus-visible:underline pointer-coarse:min-h-11"
                >
                  {row.contractNumber}
                </Link>
              ),
            },
            {
              header: t("financeOverview.column.counterparty"),
              cell: (row) => row.counterparty,
            },
            {
              header: t("financeOverview.column.project"),
              cell: (row) => row.projectName ?? "—",
            },
            {
              header: t("financeOverview.column.status"),
              cell: (row) => t(`contracts.status.${row.status}`),
            },
            ...(figure.amount
              ? [
                  {
                    header: t("financeOverview.column.amount"),
                    className: "text-right",
                    cellClassName: "tabular-nums md:text-right",
                    cell: (row: FinanceContractRow) => vnd(figure.amount?.(row) ?? 0),
                  },
                ]
              : []),
          ]}
        />
      </DialogContent>
    </Dialog>
  );
}

function ContractFigures() {
  const { t } = useI18n();
  const uiError = useUiError();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [open, setOpen] = useState<{ direction: FinanceDirection; key: string } | null>(null);
  const query = useQuery({
    queryKey: ["finance-overview", "contracts", userId],
    queryFn: async () => (await financeApi.contractOverview()).data,
    retry: false,
  });

  if (query.isLoading) return <ListSkeleton rows={6} />;
  if (query.isError || !query.data)
    return <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />;

  return (
    <section className="space-y-3" aria-label={t("financeOverview.title")}>
      <div className="grid gap-4 lg:grid-cols-2">
        {query.data.directions.map(({ direction, rows }) => {
          const title = t(`financeOverview.direction.${direction}`);
          const figures = figuresOf(direction, rows);
          const figure = open?.direction === direction && figures.find((x) => x.key === open.key);
          return (
            <WorkBlockCard key={direction} title={title}>
              <ul className="divide-y divide-border/80">
                {figures.map((item) => {
                  const matching = rows.filter(item.has);
                  // A sub-line with nothing in it adds noise, not information.
                  if (item.sub && !matching.length) return null;
                  const label = t(`financeOverview.figure.${item.key}`);
                  if (item.performed && matching.length === 0)
                    return (
                      <li
                        key={item.key}
                        className="flex min-h-11 items-center justify-between gap-3 px-4 py-2 text-sm"
                      >
                        <span>{label}</span>
                        <span className="text-right text-muted-foreground">
                          {t("financeOverview.figure.noPerformed")}
                        </span>
                      </li>
                    );
                  return (
                    <li key={item.key}>
                      <button
                        type="button"
                        onClick={() => setOpen({ direction, key: item.key })}
                        className={`flex min-h-11 w-full items-center justify-between gap-3 py-2 pr-4 text-left text-sm hover:bg-workspace focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring ${item.sub ? "pl-8 text-muted-foreground" : "pl-4"}`}
                      >
                        <span className="min-w-0">{label}</span>
                        <span className="shrink-0 font-medium tabular-nums text-foreground">
                          {item.key === "liquidated"
                            ? t("financeOverview.liquidatedTotal", {
                                count: groupNumber(matching.length),
                                amount: totalOf(item, matching),
                              })
                            : totalOf(item, matching)}
                        </span>
                      </button>
                    </li>
                  );
                })}
              </ul>
              {figure && (
                <FigureDialog
                  title={`${title}: ${t(`financeOverview.figure.${figure.key}`)}`}
                  figure={figure}
                  rows={rows.filter(figure.has)}
                  onClose={() => setOpen(null)}
                />
              )}
            </WorkBlockCard>
          );
        })}
      </div>
      <p className="text-xs text-muted-foreground">
        {t("financeOverview.explain")}{" "}
        {t("financeOverview.rate", { rate: groupNumber(query.data.usdVndRate) })}
      </p>
    </section>
  );
}

function CashFigures() {
  const { t } = useI18n();
  const uiError = useUiError();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const currentYear = Number(todayIsoDate().slice(0, 4));
  const [year, setYear] = useState(currentYear);
  const query = useQuery({
    queryKey: ["finance-overview", "cash", userId, year],
    queryFn: async () => (await financeApi.cashOverview(year)).data,
    retry: false,
  });
  const title = t("financeOverview.cashTitle");
  const months = (query.data?.months ?? []).map((month) => ({ ...month, id: month.month }));

  return (
    <WorkBlockCard
      title={title}
      action={
        <Select value={String(year)} onValueChange={(value) => setYear(Number(value))}>
          <SelectTrigger className="h-9 w-32" aria-label={t("cashFlow.field.year")}>
            <SelectValue />
          </SelectTrigger>
          <SelectContent>
            {Array.from({ length: YEARS_SHOWN }, (_, index) => currentYear - index).map((value) => (
              <SelectItem key={value} value={String(value)}>
                {t("cashFlow.yearLabel", { year: String(value) })}
              </SelectItem>
            ))}
          </SelectContent>
        </Select>
      }
    >
      {query.isLoading ? (
        <ListSkeleton rows={4} />
      ) : query.isError || !query.data ? (
        <div className="p-3">
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        </div>
      ) : (
        <>
          <RegisterTable
            label={title}
            rows={months}
            emptyMessage={t("financeOverview.empty")}
            columns={[
              {
                header: t("financeOverview.column.month"),
                cell: (row) => (
                  <>
                    <span className="font-medium">
                      {t("financeOverview.month", { month: row.month })}
                    </span>
                    {row.excluded.projects > 0 && (
                      <span className="block text-xs text-muted-foreground">
                        {t("financeOverview.excluded", {
                          receipts: vnd(row.excluded.receipts),
                          payments: vnd(row.excluded.payments),
                          projects: groupNumber(row.excluded.projects),
                        })}
                      </span>
                    )}
                  </>
                ),
              },
              ...(["receipts", "payments", "net"] as const).map((column) => ({
                header: t(`financeOverview.column.${column}`),
                className: "text-right",
                cellClassName: "tabular-nums md:text-right",
                cell: (row: (typeof months)[number]) => (
                  <>
                    {/* The column heading is hidden on a phone. */}
                    <span className="block text-xs text-muted-foreground md:hidden">
                      {t(`financeOverview.column.${column}`)}
                    </span>
                    {vnd(column === "net" ? row.receipts - row.payments : row[column])}
                  </>
                ),
              })),
            ]}
          />
          {query.data.unassigned.length > 0 && (
            <div className="border-t px-4 py-3 text-sm">
              <h3 className="font-medium">{t("financeOverview.unassigned")}</h3>
              <ul className="mt-1 space-y-1 text-muted-foreground">
                {query.data.unassigned.map((line) => (
                  <li key={line.contractId}>
                    {t("financeOverview.unassignedLine", {
                      contract: line.contractNumber,
                      counterparty: line.counterparty,
                      receipts: vnd(line.receiptsVnd),
                      payments: vnd(line.paymentsVnd),
                    })}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </>
      )}
    </WorkBlockCard>
  );
}

/** Company loans, apart from project cash (007 FR-077). */
function LoanFigures() {
  const { t } = useI18n();
  const uiError = useUiError();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const query = useQuery({
    queryKey: ["finance-loan-totals", userId],
    queryFn: async () => (await loansApi.list()).data,
    retry: false,
  });

  return (
    <WorkBlockCard title={t("loans.title")}>
      {query.isLoading ? (
        <ListSkeleton rows={3} />
      ) : query.isError || !query.data ? (
        <div className="p-3">
          <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
        </div>
      ) : (
        <ul className="divide-y divide-border/80">
          {(["outstanding", "dueSoon", "overdue"] as const).map((name) => (
            <li key={name}>
              <Link
                to="/admin/finance/loans"
                className="flex min-h-11 w-full items-center justify-between gap-3 px-4 py-2 text-sm hover:bg-workspace focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
              >
                <span className="min-w-0">{t(`loans.total.${name}`)}</span>
                <span className="shrink-0 font-medium tabular-nums">
                  {vnd(query.data[`${name}Vnd`])}
                </span>
              </Link>
            </li>
          ))}
        </ul>
      )}
    </WorkBlockCard>
  );
}

const NOT_INCLUDED = ["ledger", "invoices", "advances", "other"] as const;

/** The company figures on the finance overview (007 FR-066 to FR-069). */
export function FinanceOverview() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const contracts = canSeeContractOverview(has);
  const cash = canSeeCashOverview(has);
  const loans = has(ADMIN_PERMS.financeLoans);
  if (!contracts && !cash && !loans) return null;
  return (
    <div className="space-y-4">
      {contracts && <ContractFigures />}
      {cash && <CashFigures />}
      {loans && <LoanFigures />}
      {/* A missing source is named, never shown as zero. */}
      <details className="text-sm text-muted-foreground">
        <summary className="min-h-11 cursor-pointer py-3 font-medium">
          {t("financeOverview.notIncluded")}
        </summary>
        <ul className="list-disc space-y-1 pl-5">
          {NOT_INCLUDED.map((key) => (
            <li key={key}>{t(`financeOverview.notIncluded.${key}`)}</li>
          ))}
        </ul>
      </details>
    </div>
  );
}
