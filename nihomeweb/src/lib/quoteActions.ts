import type { QuoteStatus } from "@/services/admin/types/quotes";

export type QuoteAction =
  | "submit"
  | "approve"
  | "rejectInternal"
  | "send"
  | "customerApprove"
  | "customerReject"
  | "cancel";

export interface QuoteViewer {
  canApprove: boolean;
  /** The step waits for this person (or for someone they stand in for). */
  decides: boolean;
  canManage: boolean;
  canSend: boolean;
  /** Owns the quote or sees every quote, the scope the server applies to these actions. */
  reaches: boolean;
}

export const quoteArchiveNeedsApproval = (status: QuoteStatus) =>
  status !== "Draft" && status !== "PendingApproval" && status !== "Cancelled";

/** The viewer has an approval step to decide on this quote, so cancellation stays with the owner. */
export function isPendingApprover(
  actions: readonly QuoteAction[],
  viewer: Pick<QuoteViewer, "canApprove" | "decides">,
): boolean {
  return (
    viewer.canApprove &&
    viewer.decides &&
    actions.some((action) => action === "approve" || action === "rejectInternal")
  );
}

/**
 * The workflow buttons to draw. Without the right there is no button; with the right but no way
 * to use it on this quote, `blocked` names the reason and the button is drawn greyed.
 */
export function quoteActionButtons<T extends QuoteAction>(
  actions: readonly T[],
  viewer: QuoteViewer,
): { action: T; blocked: "notApprover" | "notOwner" | null }[] {
  const hidesCancel = isPendingApprover(actions, viewer);
  return actions.flatMap((action) => {
    if (hidesCancel && action === "cancel") return [];
    const decision = action === "approve" || action === "rejectInternal";
    const permitted = decision
      ? viewer.canApprove
      : action === "send"
        ? viewer.canSend
        : viewer.canManage;
    if (!permitted) return [];
    const usable = decision ? viewer.decides : viewer.reaches;
    const reason = decision ? ("notApprover" as const) : ("notOwner" as const);
    return [{ action, blocked: usable ? null : reason }];
  });
}
