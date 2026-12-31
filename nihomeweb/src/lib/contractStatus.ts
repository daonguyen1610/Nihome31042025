import { STATUS_TONE_CLASSES, type StatusTone } from "@/components/admin/StatusPill";
import type {
  ContractDirection,
  ContractPhase,
  ContractResponse,
  ContractStatus,
} from "@/services/adminApi";
import { formatDate } from "@/lib/displaySettings";
import type { useI18n } from "@/lib/i18n";

export function contractPhaseKey(phase: ContractPhase, direction?: ContractDirection | null) {
  switch (phase) {
    case "Negotiation":
      return "contracts.phase.negotiation";
    case "Execution":
      return "contracts.phase.execution";
    case "Completion":
      return direction === "Upstream"
        ? "contracts.phase.completionWithWarranty"
        : "contracts.phase.completion";
    case "Liquidation":
      return "contracts.phase.liquidation";
  }
}

export function contractWarrantyText(
  contract: ContractResponse,
  t: ReturnType<typeof useI18n>["t"],
) {
  if (contract.direction !== "Upstream") return null;
  if (contract.warrantyEndsOn)
    return t("projectClosure.warrantyEndsOn", { date: formatDate(contract.warrantyEndsOn) });
  if (contract.status !== "Settled") return null;
  return contract.gateSixNotApplicable
    ? t("contracts.phase.warrantyNotApplicable")
    : t("contracts.phase.warrantyPending");
}

export const contractStatusTone = {
  Draft: "muted",
  UnderReview: "info",
  Approved: "success",
  Signed: "info",
  InProgress: "info",
  OnHold: "warning",
  Settled: "success",
  Liquidated: "muted",
  Cancelled: "muted",
} as const satisfies Record<ContractStatus, StatusTone>;

export const contractStatusClass = Object.fromEntries(
  Object.entries(contractStatusTone).map(([status, tone]) => [status, STATUS_TONE_CLASSES[tone]]),
) as Record<ContractStatus, string>;
