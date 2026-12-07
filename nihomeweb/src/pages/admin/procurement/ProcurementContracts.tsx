import { Link } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { HelpButton } from "@/components/admin/ListLayout";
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
  const downstream = rows.filter((row) => row.direction === "Downstream");
  const registry = `/admin/contracts?direction=Downstream&operationalProjectId=${projectId}`;
  return (
    <section className="mb-6 space-y-3" data-testid="procurement-contract-registry">
      <div className="flex items-center gap-x-2">
        <h2 className="text-lg font-semibold">{t("procurement.contractRegistry.title")}</h2>
        <HelpButton>
          <p>{t("cmAreas.supplierContractGuide")}</p>
          {has(ADMIN_PERMS.contractsManage) && (
            <p>{t("procurement.contractRegistry.createHint")}</p>
          )}
        </HelpButton>
      </div>
      <p className="text-sm text-muted-foreground">{t("procurement.contractRegistry.hint")}</p>
      {has(ADMIN_PERMS.procurementRfqs) && (
        <Button asChild variant="outline">
          <Link to={`/admin/procurement-control/rfqs?projectId=${projectId}`}>
            {t("cmAreas.openRfq")}
          </Link>
        </Button>
      )}
      {!canRead ? (
        <p>{t("procurement.contractRegistry.permission")}</p>
      ) : (
        <>
          <Button asChild variant="outline">
            <Link to={registry}>{t("nav.contracts")}</Link>
          </Button>
          {!available ? (
            <div role="alert">
              <p>{t("procurement.contractRegistry.loadError")}</p>
              <Button variant="outline" onClick={onRetry}>
                {t("common.retry")}
              </Button>
            </div>
          ) : downstream.length === 0 ? (
            <p>{t("procurement.contractRegistry.empty")}</p>
          ) : (
            <>
              <ul className="space-y-2 sm:hidden">
                {downstream.map((row) => (
                  <li key={row.id} className="space-y-1 rounded-lg border p-3 text-sm">
                    <Link
                      className="inline-flex min-h-11 items-center break-all font-medium text-primary underline"
                      to={`/admin/contracts/${row.id}`}
                    >
                      {row.contractNumber}
                    </Link>
                    <p>{row.vendorName ?? row.vendorCode}</p>
                    <p className="text-muted-foreground">{t(`contracts.status.${row.status}`)}</p>
                    <p className="tabular-nums">{formatMoney(row.currentValue, row.currency)}</p>
                  </li>
                ))}
              </ul>
              <div className="hidden overflow-x-auto sm:block">
                <table className="w-full text-sm">
                  <thead>
                    <tr>
                      <th className="p-2 text-left">{t("contracts.field.number")}</th>
                      <th className="p-2 text-left">{t("contracts.field.vendor")}</th>
                      <th className="p-2 text-left">{t("contracts.field.status")}</th>
                      <th className="p-2 text-right">{t("contracts.field.value")}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {downstream.map((row) => (
                      <tr key={row.id} className="border-t">
                        <td className="p-2">
                          <Link
                            className="text-primary underline"
                            to={`/admin/contracts/${row.id}`}
                          >
                            {row.contractNumber}
                          </Link>
                        </td>
                        <td className="p-2">{row.vendorName ?? row.vendorCode}</td>
                        <td className="p-2">{t(`contracts.status.${row.status}`)}</td>
                        <td className="p-2 text-right tabular-nums">
                          {formatMoney(row.currentValue, row.currency)}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </>
          )}
        </>
      )}
    </section>
  );
}
