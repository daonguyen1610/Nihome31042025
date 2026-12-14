export type QuoteAction =
  | "submit"
  | "approve"
  | "rejectInternal"
  | "send"
  | "customerApprove"
  | "customerReject"
  | "cancel";

export interface QuoteViewer {
  /** Holds the approve right and this step waits for them (or for someone they stand in for). */
  decides: boolean;
  canManage: boolean;
  canSend: boolean;
  /** Owns the quote or sees every quote, the scope the server applies to these actions. */
  reaches: boolean;
}

/** The workflow buttons this person can actually use; the others are not drawn at all. */
export function allowedQuoteActions<T extends QuoteAction>(
  actions: readonly T[],
  viewer: QuoteViewer,
): T[] {
  return actions.filter((action) => {
    if (action === "approve" || action === "rejectInternal") return viewer.decides;
    return viewer.reaches && (action === "send" ? viewer.canSend : viewer.canManage);
  });
}
