import { procurementControlPath, purchasingPath } from "../procurementNavigation";
import { toDateTimeLocalValue } from "@/lib/displaySettings";
import {
  SEVERITY_CLASSES,
  STATUS_TONE_CLASSES,
  type StatusTone,
} from "@/components/admin/StatusPill";
import type {
  MaterialRequestBoqLineOptionResponse,
  MaterialAlertSeverity,
  MaterialAlertStatus,
} from "@/services/adminApi";
import { type PersonIdentity } from "@/lib/people";
import { type ReactNode } from "react";
import { Check, Plus, Send, Trash2, X } from "lucide-react";
import { Button } from "@/components/ui/button";
export type DialogKind = "boq" | "request" | "contract" | "receipt" | "issue" | "rating" | null;

export type DecisionKind = "boq" | "request" | "rating";

export type UserOption = PersonIdentity & { userId: number; userName: string };

export type BoqLineDraft = {
  itemCode: string;
  description: string;
  unit: string;
  approvedQuantity: number;
  budgetUnitPrice: number;
};

export type RequestLineDraft = { projectBoqLineId: number; requestedQuantity: number };

export type ReceiptLineDraft = {
  materialRequestLineId: number;
  contractLineId: number | null;
  receivedQuantity: number;
};

export type IssueLineDraft = { projectBoqLineId: number; issuedQuantity: number };

export const procurementTabs = [
  "overview",
  "resourceControl",
  "rfqs",
  "boq",
  "alerts",
  "requests",
  "resources",
  "contracts",
  "warehouse",
  "ratings",
  "ifc",
] as const;

/** One page holds at most six tabs, so planning and control sit apart from buying and receiving. */
export const procurementTabGroups = {
  control: ["boq", "requests", "resources", "alerts", "ifc"],
  execution: ["rfqs", "contracts", "warehouse", "ratings"],
} as const;
export type ProcurementGroup = keyof typeof procurementTabGroups;
export const procurementGroupPath: Record<ProcurementGroup, string> = {
  control: procurementControlPath,
  execution: purchasingPath,
};

export const emptyBoqLine = (): BoqLineDraft => ({
  itemCode: "",
  description: "",
  unit: "",
  approvedQuantity: 1,
  budgetUnitPrice: 0,
});

export const emptyRequestLine = (): RequestLineDraft => ({
  projectBoqLineId: 0,
  requestedQuantity: 1,
});

export const emptyReceiptLine = (): ReceiptLineDraft => ({
  materialRequestLineId: 0,
  contractLineId: null,
  receivedQuantity: 1,
});

export const emptyIssueLine = (): IssueLineDraft => ({ projectBoqLineId: 0, issuedQuantity: 1 });

export const localDateTime = (daysFromNow = 0) => {
  const now = toDateTimeLocalValue(new Date());
  const date = new Date(`${now}Z`);
  date.setUTCDate(date.getUTCDate() + daysFromNow);
  return date.toISOString().slice(0, 16);
};

export const statusClass: Record<string, string> = {
  Draft: STATUS_TONE_CLASSES.neutral,
  PendingSiteCheck: STATUS_TONE_CLASSES.warning,
  ReturnedForRevision: STATUS_TONE_CLASSES.warning,
  Submitted: STATUS_TONE_CLASSES.info,
  Approved: STATUS_TONE_CLASSES.success,
  TenderApproved: STATUS_TONE_CLASSES.success,
  Rejected: STATUS_TONE_CLASSES.danger,
  PartiallyFulfilled: STATUS_TONE_CLASSES.warning,
  Fulfilled: STATUS_TONE_CLASSES.success,
  Cancelled: STATUS_TONE_CLASSES.muted,
  Posted: STATUS_TONE_CLASSES.success,
  Reversed: STATUS_TONE_CLASSES.danger,
  Superseded: STATUS_TONE_CLASSES.muted,
};

export const alertStatusTone = {
  Open: "danger",
  Acknowledged: "warning",
  Resolved: "success",
} as const satisfies Record<MaterialAlertStatus, StatusTone>;

export const alertStatusClass: Record<MaterialAlertStatus, string> = {
  Open: STATUS_TONE_CLASSES[alertStatusTone.Open],
  Acknowledged: STATUS_TONE_CLASSES[alertStatusTone.Acknowledged],
  Resolved: STATUS_TONE_CLASSES[alertStatusTone.Resolved],
};

export const alertSeverityClass: Record<MaterialAlertSeverity, string> = {
  Critical: SEVERITY_CLASSES.Critical,
  Warning: SEVERITY_CLASSES.High,
};

export type Translate = (key: string, params?: Record<string, string | number>) => string;

export function materialBoqLabel(line: MaterialRequestBoqLineOptionResponse, t: Translate) {
  const level = line.boqUsageLevel;
  const balance = t("procurement.request.remaining", { quantity: line.remainingQuantity });
  const usage = level && level !== "Normal" ? t(`procurement.request.usage.${level}`) : "";
  return [line.itemCode, line.description, balance, usage].filter(Boolean).join(" · ");
}
