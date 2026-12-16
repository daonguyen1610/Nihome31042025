import type { VoDraft } from "./ContractAppendicesTab";
import { CheckCircle2, Clock, Pencil, Play, ShieldCheck, XCircle } from "lucide-react";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import {
  type ContractAppendixStatus,
  type ContractPaymentMilestoneRequest,
  type ContractResponse,
  type ContractDirection,
  type ContractStatus,
  type ContractType,
  type PaymentMilestoneStatus,
  type DesignReviewStage,
} from "@/services/adminApi";
import { todayIsoDate } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";

export const STATUS_STYLES: Record<ContractStatus, string> = {
  Draft: "border-border bg-muted/30 text-foreground",
  UnderReview: "border-info-strong/30 bg-info-soft text-info-strong",
  Approved: "border-success-strong/30 bg-success-soft text-success-strong",
  Signed: "border-info/30 bg-info-soft text-info-strong",
  InProgress: "border-warning/40 bg-warning-soft text-warning-strong",
  OnHold: "border-warning/40 bg-warning-soft text-warning-strong",
  Settled: "border-success/30 bg-success-soft text-success-strong",
  Liquidated: "border-border bg-muted text-foreground",
  Cancelled: "border-border bg-muted text-muted-foreground",
};

export const VO_STATUS_STYLES: Record<ContractAppendixStatus, string> = {
  Draft: "border-border bg-muted/30 text-foreground",
  Submitted: "border-warning/40 bg-warning-soft text-warning-strong",
  Approved: "border-success/30 bg-success-soft text-success-strong",
  Rejected: "border-destructive/20 bg-destructive/10 text-destructive",
};

export const MILESTONE_STATUS_STYLES: Record<PaymentMilestoneStatus, string> = {
  Pending: "border-border bg-muted/30 text-foreground",
  Requested: "border-warning/40 bg-warning-soft text-warning-strong",
  Paid: "border-success/30 bg-success-soft text-success-strong",
};

export const formatDate = (value?: string | null): string => {
  if (!value) return "—";
  const iso = value.slice(0, 10);
  if (!/^\d{4}-\d{2}-\d{2}$/.test(iso)) return iso;
  return formatDateInZone(iso);
};

export const formatBytes = (bytes: number | undefined | null): string => {
  if (!bytes || bytes <= 0) return "—";
  if (bytes < 1024) return `${groupNumber(bytes)} B`;
  if (bytes < 1024 * 1024) return `${groupNumber((bytes / 1024).toFixed(1))} KB`;
  return `${groupNumber((bytes / (1024 * 1024)).toFixed(2))} MB`;
};

export interface MilestoneDraft {
  id?: number;
  order: number;
  name: string;
  percentValue: number;
  dueDate: string;
  actualPaymentDate: string;
  status: PaymentMilestoneStatus;
  responsibleAccountantUserId: number | null;
  requestedAt: string | null;
  note: string;
  opensOnDesignStage: DesignReviewStage | null;
  /** Set once the BB-02 opened it; the stage is then locked. */
  openedAt: string | null;
}

export interface ContractEditForm {
  contractNumber: string;
  customerId: number;
  direction: ContractDirection;
  type: ContractType;
  vendorId: number | null;
  operationalProjectId: number | null;
  ownerName: string;
  signedDate: string;
  startDate: string;
  endDate: string;
  value: number;
  scopeOfWork: string;
  note: string;
  warrantyMonths: string;
  milestones: MilestoneDraft[];
}

/** The warranty months a sale contract sends; a purchase contract sends none. */
export const warrantyMonthsPayload = (direction: string, value: string): number | null =>
  direction === "Upstream" && value.trim() !== "" ? Number(value) : null;

export const toIsoDate = (value?: string | null): string => value?.slice(0, 10) ?? "";

export const getLocalIsoDate = (): string => todayIsoDate();

export const toIsoTimestamp = (value: string): string | null => {
  if (!value) return null;
  const date = new Date(`${value}T00:00:00Z`);
  return Number.isNaN(date.getTime()) ? null : date.toISOString();
};

export const toEditForm = (contract: ContractResponse): ContractEditForm => ({
  contractNumber: contract.contractNumber,
  customerId: contract.customerId,
  direction: contract.direction,
  type: contract.type,
  vendorId: contract.vendorId ?? null,
  operationalProjectId: contract.operationalProjectId ?? null,
  ownerName: contract.ownerName ?? "",
  signedDate: toIsoDate(contract.signedDate),
  startDate: toIsoDate(contract.startDate),
  endDate: toIsoDate(contract.endDate),
  value: contract.value,
  scopeOfWork: contract.scopeOfWork ?? "",
  note: contract.note ?? "",
  warrantyMonths: contract.warrantyMonths?.toString() ?? "",
  milestones: contract.paymentMilestones.map((milestone) => ({
    id: milestone.id,
    order: milestone.order,
    name: milestone.name,
    percentValue: milestone.percentValue,
    dueDate: toIsoDate(milestone.dueDate),
    actualPaymentDate: toIsoDate(milestone.actualPaymentDate),
    status: milestone.status,
    responsibleAccountantUserId: milestone.responsibleAccountantUserId ?? null,
    requestedAt: milestone.requestedAt ?? null,
    note: milestone.note ?? "",
    opensOnDesignStage: milestone.opensOnDesignStage ?? null,
    openedAt: milestone.openedAt ?? null,
  })),
});

export const hasScheduleChanges = (
  contract: ContractResponse,
  milestones: MilestoneDraft[],
): boolean => {
  if (contract.paymentMilestones.length !== milestones.length) return true;
  return milestones.some((milestone, index) => {
    const persisted = contract.paymentMilestones[index];
    return (
      milestone.order !== persisted.order ||
      milestone.name.trim() !== persisted.name ||
      milestone.percentValue !== persisted.percentValue ||
      milestone.dueDate !== toIsoDate(persisted.dueDate) ||
      milestone.actualPaymentDate !== toIsoDate(persisted.actualPaymentDate) ||
      milestone.status !== persisted.status ||
      (milestone.note.trim() || null) !== (persisted.note?.trim() || null) ||
      milestone.opensOnDesignStage !== (persisted.opensOnDesignStage ?? null)
    );
  });
};

export const toMilestoneRequests = (
  milestones: MilestoneDraft[],
): ContractPaymentMilestoneRequest[] =>
  milestones.map((milestone, index) => ({
    id: milestone.id ?? null,
    order: index + 1,
    name: milestone.name.trim(),
    percentValue: milestone.percentValue,
    dueDate: toIsoTimestamp(milestone.dueDate),
    actualPaymentDate:
      milestone.status === "Paid" ? toIsoTimestamp(milestone.actualPaymentDate) : null,
    status: milestone.status,
    responsibleAccountantUserId: milestone.responsibleAccountantUserId,
    requestedAt: milestone.requestedAt,
    note: milestone.note.trim() || null,
    opensOnDesignStage: milestone.opensOnDesignStage,
  }));

/**
 * The step that moves a contract forward: the header's only filled button. A draft or a
 * contract under review moves forward in the review panel, which has its own button.
 */
export const FORWARD_TRANSITION: Partial<Record<ContractStatus, ContractStatus>> = {
  Approved: "Signed",
  Signed: "InProgress",
  InProgress: "Settled",
  Settled: "Liquidated",
  OnHold: "InProgress",
};

export const AVAILABLE_TRANSITIONS: Record<ContractStatus, ContractStatus[]> = {
  Draft: ["Signed", "Cancelled"],
  // Sending for review and deciding a step happen in ContractReviewPanel.
  UnderReview: ["Draft", "Cancelled"],
  Approved: ["Signed", "Draft", "Cancelled"],
  Signed: ["InProgress", "Cancelled"],
  InProgress: ["OnHold", "Settled", "Cancelled"],
  OnHold: ["InProgress", "Cancelled"],
  Settled: ["Liquidated"],
  Liquidated: [],
  Cancelled: [],
};

/**
 * The transitions the header offers. A sale or purchase contract is reviewed and approved before
 * it is signed (NICON approval matrix), so a draft contract moves on through the review panel.
 */
export const transitionsFor = (contract: {
  status: ContractStatus;
  type: string;
}): ContractStatus[] =>
  contract.type === "Unclassified"
    ? []
    : (AVAILABLE_TRANSITIONS[contract.status] ?? []).filter(
        (target) => !(contract.status === "Draft" && target === "Signed"),
      );

export const TRANSITION_ICON: Record<ContractStatus, JSX.Element> = {
  Signed: <CheckCircle2 className="h-4 w-4" />,
  InProgress: <Play className="h-4 w-4" />,
  OnHold: <Clock className="h-4 w-4" />,
  Settled: <ShieldCheck className="h-4 w-4" />,
  Liquidated: <ShieldCheck className="h-4 w-4" />,
  Cancelled: <XCircle className="h-4 w-4" />,
  Draft: <Pencil className="h-4 w-4" />,
  UnderReview: <Clock className="h-4 w-4" />,
  Approved: <CheckCircle2 className="h-4 w-4" />,
};

export const TRANSITION_LABEL_KEY: Record<ContractStatus, string> = {
  Signed: "contracts.detail.transition.markSigned",
  // Note: InProgress action is contextual — "resume" from OnHold vs
  // "start" from Signed. Resolved at render time below.
  InProgress: "contracts.detail.transition.markInProgress",
  OnHold: "contracts.detail.transition.markOnHold",
  Settled: "contracts.detail.transition.markSettled",
  Liquidated: "contracts.detail.transition.markLiquidated",
  Cancelled: "contracts.detail.transition.markCancelled",
  Draft: "contracts.detail.transition.backToDraft",
  UnderReview: "",
  Approved: "",
};

export const blankVoDraft = (): VoDraft => ({
  title: "",
  reason: "",
  valueDelta: "",
  files: [],
  pendingFiles: [],
});

export const isOverdue = (
  dueDate: string | null | undefined,
  status: PaymentMilestoneStatus,
): boolean => {
  if (!dueDate || status === "Paid") return false;
  const d = new Date(dueDate).getTime();
  if (Number.isNaN(d)) return false;
  return d < Date.now();
};
