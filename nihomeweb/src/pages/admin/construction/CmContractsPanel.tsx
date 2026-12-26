import { RegisterTable } from "@/components/admin/RegisterTable";
import { contractStatusTone } from "@/lib/contractStatus";
import { ConstructionStatusBadge } from "./constructionUi";
import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { PageError, PageLoading } from "@/components/PageState";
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
    <section className="min-w-0 space-y-4" data-testid="cm-contracts-panel">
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
      <div className="erp-surface min-w-0 overflow-hidden rounded-xl border bg-card">
        <RegisterTable
          label={t("construction.cm.contracts.singleLedgerTitle")}
          rows={rows}
          emptyMessage={t("construction.cm.contracts.empty")}
          columns={[
            {
              header: t("contracts.field.number"),
              cell: (row) => (
                <span className="font-mono font-semibold [overflow-wrap:anywhere]">
                  {row.contractNumber}
                </span>
              ),
            },
            {
              header: t("contracts.field.counterparty"),
              cell: (row) =>
                row.direction === "Upstream" ? (row.customerName ?? "—") : (row.vendorName ?? "—"),
            },
            {
              header: t("contracts.field.direction"),
              cell: (row) => t(`contracts.direction.${row.direction}`),
            },
            {
              header: t("contracts.field.status"),
              cell: (row) => (
                <ConstructionStatusBadge tone={contractStatusTone[row.status] ?? "muted"}>
                  {t(`contracts.status.${row.status}`)}
                </ConstructionStatusBadge>
              ),
            },
            {
              header: t("contracts.field.signedDate"),
              cellClassName: "tabular-nums",
              cell: (row) =>
                row.signedDate ? formatDate(row.signedDate, lang, { timeZone: "UTC" }) : "—",
            },
            {
              header: t("contracts.field.value"),
              className: "text-right",
              cellClassName: "tabular-nums md:text-right",
              cell: (row) => formatMoney(row.currentValue, row.currency),
            },
          ]}
        />
      </div>
      <ListPagination page={page} pageSize={pageSize} total={total} onPageChange={setPage} />
    </section>
  );
}
