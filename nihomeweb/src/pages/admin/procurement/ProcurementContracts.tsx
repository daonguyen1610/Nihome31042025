import { contractStatusClass as CONTRACT_STATUS_CLASS } from "@/lib/contractStatus";
import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { Badge } from "@/components/ui/badge";
import { HelpButton } from "@/components/admin/ListLayout";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatMoney } from "@/lib/displaySettings";
import type { ContractResponse } from "@/services/adminApi";

export default function ProcurementContracts({
  projectId,
  rows,
  canRead,
  available,
  onRetry,
}: {
  projectId: number;
  rows: ContractResponse[];
  canRead: boolean;
  available: boolean;
  onRetry: () => void;
}) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const canCreate =
    canRead && (has(ADMIN_PERMS.contractsManage) || has(ADMIN_PERMS.contractsManageDownstream));
  const downstream = rows.filter((row) => row.direction === "Downstream");
  const registry = `/admin/contracts?direction=Downstream&operationalProjectId=${projectId}`;
  return (
    <section
      className="mb-6 rounded-xl border border-border/80 border-t-[3px] border-t-warning/50 bg-card p-5 space-y-4 erp-surface"
      data-testid="procurement-contract-registry"
    >
      <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
        <div className="space-y-1">
          <div className="flex items-center gap-x-2">
            <h2 className="text-base font-semibold tracking-tight">
              {t("procurement.contractRegistry.title")}
            </h2>
            <HelpButton>
              <p>{t("cmAreas.supplierContractGuide")}</p>
              {canCreate && <p>{t("procurement.contractRegistry.createHint")}</p>}
            </HelpButton>
          </div>
          <p className="text-sm text-muted-foreground">{t("procurement.contractRegistry.hint")}</p>
        </div>
        <div className="flex flex-wrap items-center gap-2 shrink-0">
          {has(ADMIN_PERMS.procurementRfqs) && (
            <Button asChild variant="outline" size="sm">
              <Link to={`/admin/procurement-control/rfqs?projectId=${projectId}`}>
                {t("cmAreas.openRfq")}
              </Link>
            </Button>
          )}
          {canCreate && (
            <Button asChild size="sm">
              <Link to={`${registry}&createSupplier=1`}>
                {t("procurement.contractRegistry.createSupplier")}
              </Link>
            </Button>
          )}
          {canRead && (
            <Button asChild variant="outline" size="sm">
              <Link to={registry}>{t("nav.contracts")}</Link>
            </Button>
          )}
        </div>
      </div>

      {!canRead ? (
        <p className="rounded-lg border border-dashed bg-muted/20 p-4 text-sm text-muted-foreground">
          {t("procurement.contractRegistry.permission")}
        </p>
      ) : !available ? (
        <div
          role="alert"
          className="flex flex-wrap items-center justify-between gap-3 rounded-lg border border-destructive/30 bg-destructive/5 p-4 text-sm"
        >
          <p className="text-destructive">{t("procurement.contractRegistry.loadError")}</p>
          <Button variant="outline" size="sm" onClick={onRetry}>
            {t("common.retry")}
          </Button>
        </div>
      ) : downstream.length === 0 ? (
        <p className="rounded-lg border border-dashed bg-muted/20 p-6 text-center text-sm text-muted-foreground">
          {t("procurement.contractRegistry.empty")}
        </p>
      ) : (
        <>
          <ul className="space-y-2.5 sm:hidden">
            {downstream.map((row) => (
              <li
                key={row.id}
                className="space-y-2 rounded-lg border border-border/80 bg-workspace/40 p-3.5 text-sm"
              >
                <div className="flex items-start justify-between gap-2">
                  <Link
                    className="inline-flex min-h-8 items-center rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong hover:bg-warning-soft"
                    to={`/admin/contracts/${row.id}`}
                  >
                    {row.contractNumber}
                  </Link>
                  <Badge
                    variant="outline"
                    className={CONTRACT_STATUS_CLASS[row.status] ?? STATUS_TONE_CLASSES.neutral}
                  >
                    {t(`contracts.status.${row.status}`)}
                  </Badge>
                </div>
                <p className="font-medium text-foreground">{row.vendorName ?? row.vendorCode}</p>
                <p className="font-mono text-sm font-semibold tabular-nums text-foreground">
                  {formatMoney(row.currentValue, row.currency)}
                </p>
              </li>
            ))}
          </ul>
          <div className="hidden border-y border-border/80 sm:block">
            <div className="overflow-x-auto">
              <table className="w-full text-sm">
                <thead className="border-b border-border/80 bg-workspace/90 text-xs font-medium text-muted-foreground">
                  <tr>
                    <th className="px-4 py-2.5 text-left font-medium">
                      {t("contracts.field.number")}
                    </th>
                    <th className="px-4 py-2.5 text-left font-medium">
                      {t("contracts.field.vendor")}
                    </th>
                    <th className="px-4 py-2.5 text-left font-medium">
                      {t("contracts.field.status")}
                    </th>
                    <th className="px-4 py-2.5 text-right font-medium">
                      {t("contracts.field.value")}
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y divide-border/70">
                  {downstream.map((row) => (
                    <tr key={row.id} className="transition-colors hover:bg-workspace/60">
                      <td className="px-4 py-3">
                        <Link
                          className="inline-flex rounded-md border border-warning/30 bg-warning-soft px-2 py-0.5 font-mono text-xs font-medium text-warning-strong transition-colors hover:bg-warning-soft"
                          to={`/admin/contracts/${row.id}`}
                        >
                          {row.contractNumber}
                        </Link>
                      </td>
                      <td className="px-4 py-3 font-medium text-foreground">
                        {row.vendorName ?? row.vendorCode}
                      </td>
                      <td className="px-4 py-3">
                        <Badge
                          variant="outline"
                          className={
                            CONTRACT_STATUS_CLASS[row.status] ?? STATUS_TONE_CLASSES.neutral
                          }
                        >
                          {t(`contracts.status.${row.status}`)}
                        </Badge>
                      </td>
                      <td className="px-4 py-3 text-right font-mono font-semibold tabular-nums text-foreground">
                        {formatMoney(row.currentValue, row.currency)}
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          </div>
        </>
      )}
    </section>
  );
}
