import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router-dom";
import { FilePlus2, HandCoins } from "lucide-react";

import { FinanceTabs } from "@/components/admin/finance/FinanceTabs";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import AdminLayout from "@/components/layout/AdminLayout";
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
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { financeApi, type FinanceDirection, type VoucherLine } from "@/services/admin/financeApi";
import { useAppSelector } from "@/store";

import { cashSourceLink, vnd } from "./cashFlowFormat";
import { VoucherEntryDialog } from "./VoucherEntryDialog";

const ALL = "all";
const NO_PROJECT = "none";
const KINDS = [
  "Receipt",
  "ReceiptReversal",
  "ReceiptFine",
  "ReceiptFineReversal",
  "Payment",
  "PaymentReversal",
];

/** The three parts add up to the list (007 FR-070); unverified is money already inside them. */
const PARTS: { key: string; has: (line: VoucherLine) => boolean }[] = [
  { key: "counted", has: (line) => line.projectId !== null && !line.beforeOpening },
  { key: "beforeOpening", has: (line) => line.projectId !== null && line.beforeOpening },
  { key: "unassigned", has: (line) => line.projectId === null },
  { key: "total", has: () => true },
  { key: "unverified", has: (line) => line.unverified },
];

const sum = (lines: VoucherLine[], receipts: boolean) =>
  lines
    .filter((line) => line.kind.startsWith("Receipt") === receipts)
    .reduce((total, line) => total + line.amountVnd, 0);

const lastDayOfMonth = (month: string) =>
  new Date(Date.UTC(Number(month.slice(0, 4)), Number(month.slice(5, 7)), 0))
    .toISOString()
    .slice(0, 10);

function Filter({
  id,
  label,
  value,
  options,
  onChange,
}: {
  id: string;
  label: string;
  value: string;
  options: [string, string][];
  onChange: (value: string) => void;
}) {
  const { t } = useI18n();
  return (
    <div className="min-w-0 space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Select value={value} onValueChange={onChange}>
        <SelectTrigger id={id}>
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={ALL}>{t("vouchers.filter.all")}</SelectItem>
          {options.map(([option, text]) => (
            <SelectItem key={option} value={option}>
              {text}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
    </div>
  );
}

const Vouchers = () => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [params, setParams] = useSearchParams();
  const [entry, setEntry] = useState<FinanceDirection | null>(null);
  const month = todayIsoDate().slice(0, 7);
  const from = params.get("from") ?? `${month}-01`;
  const to = params.get("to") ?? lastDayOfMonth(month);
  const kind = params.get("kind") ?? ALL;
  const project = params.get("project") ?? ALL;
  const contract = params.get("contract") ?? ALL;
  // The server takes one calendar year at a time, like the export.
  const rangeValid = !!from && !!to && from <= to && from.slice(0, 4) === to.slice(0, 4);
  const query = useQuery({
    queryKey: ["vouchers", userId, from, to],
    queryFn: async () => (await financeApi.vouchers(from, to)).data,
    enabled: rangeValid,
    retry: false,
  });

  const set = (name: string, value: string) => {
    const next = new URLSearchParams(params);
    next.set(name, value);
    setParams(next, { replace: true });
  };

  const all = query.data ?? [];
  const lines = all.filter(
    (line) =>
      (kind === ALL || line.kind === kind) &&
      (project === ALL || String(line.projectId ?? NO_PROJECT) === project) &&
      (contract === ALL || String(line.contractId) === contract),
  );
  const projects = [
    ...new Map(
      all.map((line) => [
        String(line.projectId ?? NO_PROJECT),
        line.projectName ?? t("vouchers.noProject"),
      ]),
    ),
  ];
  const contracts = [...new Map(all.map((line) => [String(line.contractId), line.contractNumber]))];

  return (
    <div className="space-y-5">
      <PageHeader
        title={t("vouchers.title")}
        description={t("vouchers.accountingNote")}
        actions={
          has(ADMIN_PERMS.financePaymentsManage) && (
            <div className="flex flex-wrap gap-2">
              {has(ADMIN_PERMS.contracts) && (
                <Button variant="outline" onClick={() => setEntry("Upstream")}>
                  <HandCoins className="mr-2 h-4 w-4" />
                  {t("vouchers.entry.Upstream")}
                </Button>
              )}
              <Button onClick={() => setEntry("Downstream")}>
                <FilePlus2 className="mr-2 h-4 w-4" />
                {t("vouchers.entry.Downstream")}
              </Button>
            </div>
          )
        }
      />
      <FinanceTabs section="cash" />

      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-5">
        {(["from", "to"] as const).map((name) => (
          <div key={name} className="min-w-0 space-y-1.5">
            <Label htmlFor={`vouchers-${name}`}>{t(`cashFlow.accounting.${name}`)}</Label>
            <Input
              id={`vouchers-${name}`}
              type="date"
              value={name === "from" ? from : to}
              onChange={(event) => set(name, event.target.value)}
            />
          </div>
        ))}
        <Filter
          id="vouchers-kind"
          label={t("vouchers.field.kind")}
          value={kind}
          options={KINDS.map((value) => [value, t(`cashFlow.kind.${value}`)])}
          onChange={(value) => set("kind", value)}
        />
        <Filter
          id="vouchers-project"
          label={t("vouchers.field.project")}
          value={project}
          options={projects}
          onChange={(value) => set("project", value)}
        />
        <Filter
          id="vouchers-contract"
          label={t("vouchers.field.contract")}
          value={contract}
          options={contracts}
          onChange={(value) => set("contract", value)}
        />
      </div>

      {!rangeValid ? (
        <p role="alert" className="text-sm text-destructive">
          {t("vouchers.rangeInvalid")}
        </p>
      ) : query.isError ? (
        <PageError message={uiError(query.error)} onRetry={() => void query.refetch()} />
      ) : query.isLoading ? (
        <ListSkeleton rows={5} />
      ) : lines.length === 0 ? (
        <PageEmpty message={t("vouchers.empty")} />
      ) : (
        <>
          <div className="overflow-x-auto rounded-xl border bg-card">
            <table className="w-full text-sm">
              <caption className="sr-only">{t("vouchers.totals")}</caption>
              <thead className="border-b bg-workspace text-xs text-muted-foreground">
                <tr>
                  <th scope="col" className="px-3 py-2 text-left font-medium">
                    {t("vouchers.totals")}
                  </th>
                  <th scope="col" className="px-3 py-2 text-right font-medium">
                    {t("financeOverview.column.receipts")}
                  </th>
                  <th scope="col" className="px-3 py-2 text-right font-medium">
                    {t("financeOverview.column.payments")}
                  </th>
                </tr>
              </thead>
              <tbody className="divide-y">
                {PARTS.map((part) => {
                  const matching = lines.filter(part.has);
                  // A part with nothing in it adds noise; the total always shows.
                  if (part.key !== "total" && !matching.length) return null;
                  return (
                    <tr key={part.key} className={part.key === "total" ? "font-semibold" : ""}>
                      <th scope="row" className="px-3 py-2 text-left font-normal">
                        {t(`vouchers.part.${part.key}`)}
                      </th>
                      <td className="whitespace-nowrap px-3 py-2 text-right tabular-nums">
                        {vnd(sum(matching, true))}
                      </td>
                      <td className="whitespace-nowrap px-3 py-2 text-right tabular-nums">
                        {vnd(sum(matching, false))}
                      </td>
                    </tr>
                  );
                })}
              </tbody>
            </table>
          </div>
          <ul className="divide-y overflow-hidden rounded-xl border bg-card">
            {lines.map((line, index) => {
              const link = cashSourceLink(line, line.projectId, has);
              return (
                <li
                  key={`${line.kind}-${line.sourceId}-${index}`}
                  className="flex flex-col gap-1 p-3 sm:flex-row sm:items-start sm:justify-between"
                >
                  <div className="min-w-0">
                    <p className="break-words font-medium">
                      {t(`cashFlow.kind.${line.kind}`)} ·{" "}
                      {link ? (
                        <Link className="text-primary underline-offset-2 hover:underline" to={link}>
                          {line.sourceCode}
                        </Link>
                      ) : (
                        line.sourceCode
                      )}
                    </p>
                    <p className="break-words text-sm text-muted-foreground">
                      {formatDate(line.date, lang)} · {line.counterparty} · {line.contractNumber}
                    </p>
                    <p className="break-words text-sm text-muted-foreground">
                      {line.projectName ?? t("vouchers.noProject")}
                    </p>
                    <div className="mt-1 flex flex-wrap gap-1.5">
                      {line.unverified && (
                        <Badge variant="outline">{t("cashFlow.unverified")}</Badge>
                      )}
                      {line.beforeOpening && line.projectId !== null && (
                        <Badge variant="outline">{t("vouchers.beforeOpening")}</Badge>
                      )}
                    </div>
                  </div>
                  <div className="text-left sm:text-right">
                    <p className="font-semibold tabular-nums">{vnd(line.amountVnd)}</p>
                    {line.currency !== "VND" && (
                      <p className="text-sm tabular-nums text-muted-foreground">
                        {groupNumber(line.amount)} {line.currency}
                      </p>
                    )}
                  </div>
                </li>
              );
            })}
          </ul>
        </>
      )}
      {entry && <VoucherEntryDialog direction={entry} onClose={() => setEntry(null)} />}
    </div>
  );
};

const VouchersPage = () => (
  <AdminLayout>
    <Vouchers />
  </AdminLayout>
);

export default VouchersPage;
