import { contractStatusTone } from "@/lib/contractStatus";
import { ConstructionStatusBadge } from "./constructionUi";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import api from "@/lib/api";
import { ListPagination } from "@/components/admin/ListPagination";
import type { ContractDirection } from "@/services/admin/types/operationalProjects";
import { contractsApi } from "@/services/admin/contractsApi";
import type { ContractResponse } from "@/services/adminApi";
import { convertToDisplayCurrency, formatDate, formatMoney } from "@/lib/displaySettings";
import { formatVnd } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

export function CmContractsPanel({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [rows, setRows] = useState<ContractResponse[]>([]);
  const [page, setPage] = useState(1);
  const [total, setTotal] = useState(0);
  const pageSize = 20;
  const [contractTotals, setContractTotals] = useState<
    { direction: ContractDirection; currency: string; count: number; amount: number }[]
  >([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [reload, setReload] = useState(0);

  useEffect(() => {
    let active = true;
    setLoading(true);
    setError(null);
    void contractsApi
      .listContracts({ operationalProjectId: projectId, pageSize, page })
      .then(({ data }) => {
        if (!active) return;
        setRows(data.items ?? []);
        setTotal(data.total);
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
  }, [page, projectId, reload, t, uiError]);

  useEffect(() => {
    const controller = new AbortController();
    void api
      .get<{ contractTotals: typeof contractTotals }>("/construction/registers/contracts", {
        params: { projectId, pageSize: 1 },
        signal: controller.signal,
      })
      .then(({ data }) => {
        if (!controller.signal.aborted) setContractTotals(data.contractTotals ?? []);
      })
      .catch((cause: unknown) => {
        if (!controller.signal.aborted)
          setError(uiError(cause, t("construction.cm.contracts.loadError")));
      });
    return () => controller.abort();
  }, [projectId, reload, t, uiError]);

  if (loading) return <PageLoading />;
  if (error) return <PageError message={error} onRetry={() => setReload((value) => value + 1)} />;

  const totalsFor = (direction: ContractDirection) =>
    contractTotals.reduce(
      (total, row) =>
        row.direction === direction
          ? {
              count: total.count + row.count,
              value: total.value + convertToDisplayCurrency(row.amount, row.currency),
            }
          : total,
      { count: 0, value: 0 },
    );
  const upstream = totalsFor("Upstream");
  const downstream = totalsFor("Downstream");

  return (
    <section className="space-y-4" data-testid="cm-contracts-panel">
      <div className="space-y-1">
        <h3 className="font-semibold flex items-center gap-2">
          {t("construction.cm.contracts.singleLedgerTitle")}
          <InfoTip>{t("construction.cm.contracts.singleLedgerGuide")}</InfoTip>
        </h3>
      </div>
      <dl className="grid gap-3 sm:grid-cols-2">
        <div className="erp-surface erp-surface-interactive rounded-xl border border-t-[3px] border-t-info bg-card p-4">
          <dt className="text-[11px] font-semibold text-muted-foreground">
            {t("construction.cm.contracts.soldSummary")}
          </dt>
          <dd className="mt-1.5 font-mono text-lg font-semibold tabular-nums text-foreground">
            {t("construction.cm.contracts.countAndTotal", {
              count: upstream.count,
              total: formatVnd(upstream.value),
            })}
          </dd>
        </div>
        <div className="erp-surface erp-surface-interactive rounded-xl border border-t-[3px] border-t-warning/50 bg-card p-4">
          <dt className="text-[11px] font-semibold text-muted-foreground">
            {t("construction.cm.contracts.boughtSummary")}
          </dt>
          <dd className="mt-1.5 font-mono text-lg font-semibold tabular-nums text-warning-strong">
            {t("construction.cm.contracts.countAndTotal", {
              count: downstream.count,
              total: formatVnd(downstream.value),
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
                <tr className="border-b bg-workspace/90 text-left text-[11px] font-semibold text-muted-foreground">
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
                    className="transition-colors hover:bg-info-soft"
                  >
                    <td className="px-4 py-3">
                      <span
                        className={`inline-flex rounded-md border px-2 py-0.5 font-mono text-[11px] font-semibold ${
                          row.direction === "Downstream"
                            ? "border-warning/30 bg-warning-soft text-warning-strong"
                            : "border-info/30 bg-info-soft text-info-strong"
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
                    <td className="px-4 py-3">
                      <ConstructionStatusBadge tone={contractStatusTone[row.status] ?? "muted"}>
                        {t(`contracts.status.${row.status}`)}
                      </ConstructionStatusBadge>
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                      {row.signedDate ? formatDate(row.signedDate, lang, { timeZone: "UTC" }) : "—"}
                    </td>
                    <td className="whitespace-nowrap px-4 py-3 text-right font-mono font-semibold tabular-nums text-foreground">
                      {formatMoney(row.currentValue, row.currency)}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        </>
      )}
      <ListPagination page={page} pageSize={pageSize} total={total} onPageChange={setPage} />
    </section>
  );
}
