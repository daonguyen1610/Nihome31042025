import { formatMoney, formatNumber } from "@/lib/displaySettings";

/**
 * Input-price offers keep the currency they were quoted in; display converts
 * them to the active currency at the configured exchange rate.
 */
export const money = (value: number, currency?: string | null) => formatMoney(value, currency);

/** A task without a KPI is confirmed, not "KPI verified"; one with a KPI keeps the KPI wording. */
export const verifyTaskTextKeys = (task: { kpiDefinitionId?: number | null }) =>
  task.kpiDefinitionId
    ? { action: "workPackages.action.verify", toast: "workPackages.toast.verified" }
    : { action: "workPackages.action.confirmTask", toast: "workPackages.toast.confirmedTask" };

export const taskStatusKey = (task: { status: string; kpiDefinitionId?: number | null }) =>
  task.status === "Verified" && !task.kpiDefinitionId
    ? "workPackages.taskStatus.Confirmed"
    : `workPackages.taskStatus.${task.status}`;

export const formatPriceNumber = (value: number) =>
  formatNumber(value, undefined, { maximumFractionDigits: 4 });

export const newPriceLine = () => ({
  itemCode: "",
  description: "",
  unit: "",
  quantity: 1,
  unitPrice: 0,
  vatPercent: 0,
  sortOrder: 0,
});
