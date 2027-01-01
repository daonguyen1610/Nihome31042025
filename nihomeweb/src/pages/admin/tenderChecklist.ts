import type { DepartmentWorkPackageResponse, TenderResponse } from "@/services/adminApi";

export const isTenderChecklistEvidenceReady = (tender: Pick<TenderResponse, "checklistItems">) => {
  const requiredItems = tender.checklistItems.filter((item) => item.isRequired);
  return (
    requiredItems.length > 0 &&
    requiredItems.every((item) => {
      const complete =
        item.status === "Submitted" && item.verifiedAt != null && item.verifiedByUserId != null;
      const hasFile = Boolean(item.filePath && item.originalFileName);
      return (
        complete &&
        hasFile &&
        (item.templateCode === "capability"
          ? item.capabilityDocumentId != null
          : item.capabilityDocumentId == null)
      );
    })
  );
};

/** A required document that nobody has finished: not started, or still being prepared. */
export const isChecklistItemOpen = (item: TenderResponse["checklistItems"][number]) =>
  item.isRequired && (item.status === "NotStarted" || item.status === "Preparing");

export const countOpenChecklistItems = (items: TenderResponse["checklistItems"]) =>
  items.filter(isChecklistItemOpen).length;

export type TenderReadinessKey =
  "planning" | "dossier" | "finance" | "estimate" | "gate" | "submit";

export interface TenderReadinessStep {
  key: TenderReadinessKey;
  done: boolean;
  /** The one step the tender waits on now; at most one step is active. */
  active: boolean;
}

/** What must be true before the bid is submitted, in the order it happens. */
export const getTenderReadiness = (
  tender: Pick<
    TenderResponse,
    "status" | "checklistItems" | "operationalProjectId" | "gateTwoApprovedAt"
  >,
  planPackages: DepartmentWorkPackageResponse[],
  financePackages: DepartmentWorkPackageResponse[],
  /** null while unknown (not loaded, or the load failed): no estimate step is claimed as waiting. */
  estimateApproved: boolean | null,
): TenderReadinessStep[] => {
  const cancelled = tender.status === "Cancelled";
  const passedSubmission = ["Submitted", "Won", "Lost"].includes(tender.status);
  const activePackages = planPackages.filter((item) => item.status !== "Cancelled");
  const requiredItems = tender.checklistItems.filter((item) => item.isRequired);
  const planningDone =
    passedSubmission ||
    (requiredItems.length > 0 &&
      requiredItems.every((item) => item.ownerUserId != null && item.internalDeadline != null) &&
      activePackages.every((item) => item.status === "Completed"));
  const dossierDone = passedSubmission || isTenderChecklistEvidenceReady(tender);
  const financeDone =
    passedSubmission ||
    financePackages.some(
      (item) =>
        item.operationalProjectId === tender.operationalProjectId &&
        item.financeReview?.status === "Approved",
    );
  const estimateDone = passedSubmission || estimateApproved === true;
  const gateDone = passedSubmission || tender.gateTwoApprovedAt != null;
  return [
    { key: "planning", done: planningDone, active: !cancelled && !planningDone },
    { key: "dossier", done: dossierDone, active: !cancelled && planningDone && !dossierDone },
    {
      key: "finance",
      done: financeDone,
      active: !cancelled && dossierDone && !financeDone,
    },
    {
      key: "estimate",
      done: estimateDone,
      active: !cancelled && financeDone && estimateApproved !== null && !estimateDone,
    },
    {
      key: "gate",
      done: gateDone,
      active: !cancelled && estimateDone && !gateDone,
    },
    {
      key: "submit",
      done: passedSubmission,
      active: !cancelled && gateDone && tender.status === "Preparing",
    },
  ];
};
