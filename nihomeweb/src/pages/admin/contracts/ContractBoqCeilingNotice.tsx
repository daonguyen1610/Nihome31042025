import { useEffect, useState } from "react";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { adminApi, type BoqCeilingViolation, type ContractBoqCeiling } from "@/services/adminApi";

interface Props {
  contractId: number;
  /** Changes whenever the contract or the last action did, so the check is read again. */
  refreshKey: string;
  /** One line for the send dialog: how many lines are over and what sending will do. */
  compact?: boolean;
}

/** Lines of a supply or subcontract contract that go over the contract BOQ (#643). Shown only when the ceiling applies. */
export function ContractBoqCeilingNotice({ contractId, refreshKey, compact }: Props) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [ceiling, setCeiling] = useState<ContractBoqCeiling | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [retry, setRetry] = useState(0);

  useEffect(() => {
    let active = true;
    setError(null);
    void adminApi
      .getContractBoqCeiling(contractId)
      .then(({ data }) => active && setCeiling(data))
      .catch((cause) => {
        if (!active) return;
        setCeiling(null);
        setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [contractId, refreshKey, retry, uiError]);

  if (error)
    return (
      <div
        className="mt-3.5 flex flex-wrap items-center justify-between gap-2 rounded-lg border border-border/75 bg-muted/20 p-3 text-sm"
        role="alert"
      >
        <p className="min-w-0 break-words text-destructive">{error}</p>
        <Button variant="outline" size="sm" onClick={() => setRetry((value) => value + 1)}>
          {t("common.retry")}
        </Button>
      </div>
    );
  if (!ceiling?.applies) return null;
  const over = ceiling.violations.length > 0;

  if (compact) {
    return over ? (
      <p
        className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong"
        role="status"
        data-testid="contract-boq-ceiling-send"
      >
        {t(`contracts.boqCeiling.send.${ceiling.mode}`, { count: ceiling.violations.length })}
      </p>
    ) : null;
  }

  return (
    <div
      className="mt-3.5 rounded-lg border border-border/75 bg-muted/20 p-3 text-sm"
      data-testid="contract-boq-ceiling"
    >
      <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-1">
        <h3 className="font-medium text-foreground">{t("contracts.boqCeiling.title")}</h3>
        <span className="text-xs text-muted-foreground">
          {t(`contracts.boqCeiling.mode.${ceiling.mode}`)}
        </span>
      </div>
      <p
        className={over ? "mt-1 font-medium text-warning-strong" : "mt-1 text-muted-foreground"}
        role={over ? "status" : undefined}
      >
        {over
          ? t("contracts.boqCeiling.over", { count: ceiling.violations.length })
          : t("contracts.boqCeiling.within")}
      </p>
      {over && (
        <ul className="mt-2 divide-y divide-border/60">
          {ceiling.violations.map((violation) => (
            <ViolationItem key={violation.itemCode} violation={violation} />
          ))}
        </ul>
      )}
      {ceiling.recorded && (
        <p className="mt-2 text-xs text-muted-foreground">{t("contracts.boqCeiling.recorded")}</p>
      )}
    </div>
  );
}

function ViolationItem({ violation }: { violation: BoqCeilingViolation }) {
  const { t } = useI18n();
  return (
    <li className="space-y-0.5 py-2 first:pt-0 last:pb-0" data-testid="contract-boq-ceiling-line">
      <p className="font-medium text-foreground">
        <span className="font-mono text-xs">{violation.itemCode}</span> {violation.description}
      </p>
      {violation.priceExceeded && violation.budgetUnitPrice !== null && (
        <p className="text-muted-foreground">
          {t("contracts.boqCeiling.price", {
            price: groupNumber(violation.negotiatedUnitPrice),
            budget: groupNumber(violation.budgetUnitPrice),
          })}
        </p>
      )}
      {violation.removedFromBoq && (
        <p className="text-muted-foreground">{t("contracts.boqCeiling.removed")}</p>
      )}
      {violation.quantityExceeded && !violation.removedFromBoq && (
        <p className="text-muted-foreground">
          {t("contracts.boqCeiling.quantity", {
            quantity: groupNumber(violation.quantity),
            elsewhere: groupNumber(violation.committedElsewhere),
            boq: groupNumber(violation.boqQuantity),
            unit: violation.unit,
          })}
        </p>
      )}
      {violation.quantityExceeded && violation.otherContractCount > 0 && (
        <p className="text-xs text-muted-foreground">
          {violation.otherContractNumbers.length > 0
            ? t("contracts.boqCeiling.others", {
                numbers: violation.otherContractNumbers.join(", "),
              })
            : t("contracts.boqCeiling.othersCount", { count: violation.otherContractCount })}
        </p>
      )}
    </li>
  );
}
