import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { collectLookupPages } from "@/lib/pagination";
import { contractsApi } from "@/services/admin/contractsApi";
import type { ContractResponse } from "@/services/adminApi";
import { convertToDisplayCurrency, formatDate, formatMoney } from "@/lib/displaySettings";
import { formatVnd } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

export function CmContractsPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [rows, setRows] = useState<ContractResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void collectLookupPages((page) =>
      contractsApi.listContracts({ operationalProjectId: projectId, pageSize: 200, page }),
    )
      .then(({ data }) => {
        if (active) setRows(data.items ?? []);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause, t("construction.cm.contracts.loadError")));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [projectId, reload, t, uiError]);

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => setReload((value) => value + 1)} />;

  const committedRows = rows.filter((row) => row.status !== "Draft" && row.status !== "Cancelled");
  const upstreamRows = committedRows.filter((row) => row.direction === "Upstream");
  const downstreamRows = committedRows.filter((row) => row.direction === "Downstream");
  const totalValue = (contracts: ContractResponse[]) =>
    contracts.reduce(
      (total, contract) =>
        total + convertToDisplayCurrency(contract.currentValue, contract.currency),
      0,
    );

  return (
    <section className="space-y-4" data-testid="cm-contracts-panel">
      <div className="space-y-1">
        <h3 className="font-semibold flex items-center gap-2">
          {t("construction.cm.contracts.singleLedgerTitle")}
          <InfoTip>{t("construction.cm.contracts.singleLedgerGuide")}</InfoTip>
        </h3>
      </div>
      <dl className="grid gap-3 sm:grid-cols-2">
        <div className="erp-surface erp-surface-interactive rounded-xl border border-t-[3px] border-t-blue-600 bg-card p-4">
          <dt className="text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
            {t("construction.cm.contracts.soldSummary")}
          </dt>
          <dd className="mt-1.5 font-mono text-lg font-bold tabular-nums text-blue-700">
            {t("construction.cm.contracts.countAndTotal", {
              count: upstreamRows.length,
              total: formatVnd(totalValue(upstreamRows)),
            })}
          </dd>
        </div>
        <div className="erp-surface erp-surface-interactive rounded-xl border border-t-[3px] border-t-amber-500 bg-card p-4">
          <dt className="text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
            {t("construction.cm.contracts.boughtSummary")}
          </dt>
          <dd className="mt-1.5 font-mono text-lg font-bold tabular-nums text-amber-800">
            {t("construction.cm.contracts.countAndTotal", {
              count: downstreamRows.length,
              total: formatVnd(totalValue(downstreamRows)),
            })}
          </dd>
        </div>
      </dl>
      <p className="text-xs text-muted-foreground">{t("construction.cm.contracts.summaryScope")}</p>
      <div className="flex flex-wrap items-center justify-between gap-3">
        <p className="text-sm font-medium">{t("construction.cm.contracts.openFilteredGuide")}</p>
        <div className="flex flex-wrap gap-2">
          <Button asChild variant="outline">
            <Link to={`/admin/contracts?direction=Upstream&operationalProjectId=${projectId}`}>
              {t("construction.cm.contracts.openUpstreamLedger")}
            </Link>
          </Button>
          <Button asChild variant="outline">
            <Link to={`/admin/contracts?direction=Downstream&operationalProjectId=${projectId}`}>
              {t("construction.cm.contracts.openDownstreamLedger")}
            </Link>
          </Button>
        </div>
      </div>
      {rows.length === 0 ? (
        <PageEmpty message={t("construction.cm.contracts.empty")} />
      ) : (
        <>
          <p className="text-xs text-muted-foreground lg:hidden">
            {t("construction.cm.scrollTableHint")}
          </p>
          <div className="erp-surface overflow-x-auto rounded-xl border bg-card">
            <table className="w-full min-w-[720px] text-sm">
              <thead>
                <tr className="border-b bg-slate-50/90 text-left text-[11px] font-semibold uppercase tracking-[0.04em] text-muted-foreground">
                  <th className="px-4 py-3">{t("contracts.field.number")}</th>
                  <th className="px-4 py-3">{t("contracts.field.counterparty")}</th>
                  <th className="px-4 py-3">{t("contracts.field.direction")}</th>
                  <th className="px-4 py-3">{t("contracts.field.status")}</th>
                  <th className="px-4 py-3">{t("contracts.field.signedDate")}</th>
                  <th className="px-4 py-3 text-right">{t("contracts.field.value")}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-border/70">
                {rows.map((row) => (
                  <tr
                    key={`${row.direction}-${row.id}`}
                    className="transition-colors hover:bg-sky-50/50"
                  >
                    <td className="px-4 py-3">
                      <span
                        className={`inline-flex rounded-md border px-2 py-0.5 font-mono text-[11px] font-semibold ${
                          row.direction === "Downstream"
                            ? "border-amber-200/90 bg-amber-50/90 text-amber-800"
                            : "border-blue-200/90 bg-blue-50/90 text-blue-700"
                        }`}
                      >
                        {row.contractNumber}
                      </span>
                    </td>
                    <td className="px-4 py-3 font-medium text-foreground">
                      {row.direction === "Upstream"
                        ? (row.customerName ?? "—")
                        : (row.vendorName ?? "—")}
                    </td>
                    <td className="px-4 py-3 text-muted-foreground">
                      {t(`contracts.direction.${row.direction}`)}
                    </td>
                    <td className="px-4 py-3">{t(`contracts.status.${row.status}`)}</td>
                    <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                      {row.signedDate ? formatDate(row.signedDate, lang, { timeZone: "UTC" }) : "—"}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-right font-mono font-bold tabular-nums text-blue-700">
                      {formatMoney(row.currentValue, row.currency)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
    </section>
  );
}
