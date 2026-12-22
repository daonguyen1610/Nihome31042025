import { contractStatusClass } from "@/lib/contractStatus";
import { Link } from "react-router-dom";
import { ArrowLeft, Loader2, Pencil, Save } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { formatMoney } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import BlockedNote from "@/components/admin/BlockedNote";
import { PersonChip } from "@/components/admin/PersonChip";
import { type ContractResponse, type ContractStatus } from "@/services/adminApi";
import {
  transitionsFor,
  FORWARD_TRANSITION,
  TRANSITION_LABEL_KEY,
  TRANSITION_ICON,
} from "./contractDetailShared";

export interface HeaderProps {
  contract: ContractResponse;
  returnTo: string;
  canEdit: boolean;
  canTransition: boolean;
  /** The viewer holds the right, but this contract belongs to someone else. */
  blocked: boolean;
  editing: boolean;
  saving: boolean;
  onEditInfo: () => void;
  onCancelEdit: () => void;
  onSave: () => void;
  onTransition: (next: ContractStatus) => void;
  transitionBusy: ContractStatus | null;
}

export const ContractHeader = ({
  contract,
  returnTo,
  canEdit,
  canTransition,
  blocked,
  editing,
  saving,
  onEditInfo,
  onCancelEdit,
  onSave,
  onTransition,
  transitionBusy,
}: HeaderProps) => {
  const { t } = useI18n();

  const transitions = transitionsFor(contract);
  const label = (target: ContractStatus): string => {
    // Signed -> InProgress on the Signed row = "Move to In progress",
    // OnHold -> InProgress = "Resume". Same icon, clearer wording.
    if (target === "InProgress" && contract.status === "OnHold") {
      return t("contracts.detail.transition.markResume");
    }
    return t(TRANSITION_LABEL_KEY[target]);
  };

  const showTransitions = !editing && canTransition && transitions.length > 0;
  const forward = FORWARD_TRANSITION[contract.status];
  const rank = (target: ContractStatus) =>
    target === forward ? 0 : target === "Cancelled" ? 2 : 1;
  const facts = [
    {
      label: t("contracts.detail.header.currentValue"),
      value: formatMoney(contract.currentValue, contract.currency),
      className: "text-xl text-info-strong",
    },
    {
      label: t("contracts.detail.header.baseValue"),
      value: formatMoney(contract.value, contract.currency),
    },
    {
      label: t("contracts.detail.header.voTotal"),
      value: `${contract.approvedVoTotal > 0 ? "+" : ""}${formatMoney(contract.approvedVoTotal, contract.currency)}`,
      className:
        contract.approvedVoTotal > 0
          ? "text-success-strong"
          : contract.approvedVoTotal < 0
            ? "text-destructive"
            : undefined,
    },
  ];

  return (
    <div className="space-y-4">
      <section className="overflow-hidden rounded-xl border border-border/80 border-t-[3px] border-t-info bg-card erp-surface">
        <div className="p-5">
          <Link
            to={returnTo}
            className="mb-2 inline-flex items-center gap-1.5 text-sm text-muted-foreground pointer-coarse:py-1.5 transition-colors hover:text-foreground"
          >
            <ArrowLeft className="h-4 w-4" />
            {t("contracts.detail.back")}
          </Link>
          <header className="flex flex-col gap-3 lg:flex-row lg:items-start lg:justify-between">
            <div className="min-w-0">
              <div className="flex flex-wrap items-center gap-3">
                <h1 className="text-xl font-semibold tracking-tight sm:text-2xl break-words font-mono text-foreground">
                  {contract.contractNumber}
                </h1>
                <Badge className={cn("border", contractStatusClass[contract.status])}>
                  {t(`contracts.status.${contract.status}`)}
                </Badge>
              </div>
              <div className="mt-1.5 flex flex-wrap items-center gap-2 text-sm text-muted-foreground">
                <span className="font-medium text-foreground">{contract.customerName ?? "—"}</span>
                {contract.ownerName ? (
                  <>
                    <span aria-hidden>·</span>
                    <PersonChip name={contract.ownerName} size="xs" />
                  </>
                ) : null}
              </div>
            </div>
            <div className="flex shrink-0 flex-wrap gap-2">
              {showTransitions &&
                [...transitions]
                  // Forward step first, cancelling last.
                  .sort((x, y) => rank(x) - rank(y))
                  .map((target) => (
                    <Button
                      key={target}
                      variant={
                        target === forward
                          ? "default"
                          : target === "Cancelled"
                            ? "destructiveOutline"
                            : "outline"
                      }
                      disabled={blocked || transitionBusy !== null}
                      onClick={() => onTransition(target)}
                    >
                      {transitionBusy === target ? (
                        <Loader2 className="animate-spin" />
                      ) : (
                        TRANSITION_ICON[target]
                      )}
                      {label(target)}
                    </Button>
                  ))}
              {canEdit && !editing ? (
                <Button variant="outline" onClick={onEditInfo} disabled={blocked}>
                  <Pencil />
                  {t("common.edit")}
                </Button>
              ) : null}
              {editing ? (
                <>
                  <Button variant="outline" onClick={onCancelEdit} disabled={saving}>
                    {t("common.cancel")}
                  </Button>
                  <Button onClick={onSave} disabled={saving}>
                    {saving ? <Loader2 className="animate-spin" /> : <Save />}
                    {t("common.save")}
                  </Button>
                </>
              ) : null}
              {blocked && (showTransitions || canEdit) && <BlockedNote reason="notOwner" />}
            </div>
          </header>
        </div>

        <dl className="grid divide-y border-t border-border/80 bg-workspace/60 sm:grid-cols-3 sm:divide-x sm:divide-y-0">
          {facts.map((fact) => (
            <div key={fact.label} className="flex flex-col justify-between gap-1 px-5 py-3.5">
              <dt className="text-xs font-medium text-muted-foreground">{fact.label}</dt>
              <dd className={cn("font-mono text-lg font-semibold tabular-nums", fact.className)}>
                {fact.value}
              </dd>
            </div>
          ))}
        </dl>
      </section>

      {!editing && contract.type === "Unclassified" ? (
        <p className="rounded-md border border-warning/40 bg-warning-soft p-3 text-sm text-warning-strong">
          {t("contracts.validation.classifyBeforeTransition")}
        </p>
      ) : null}
    </div>
  );
};
