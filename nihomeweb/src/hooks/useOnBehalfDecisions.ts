import { useCallback, useEffect, useState } from "react";
import {
  approvalDelegationsApi,
  type ApprovalDelegationOnBehalf,
} from "@/services/admin/approvalDelegationsApi";

/**
 * Ủy quyền duyệt on a decision page: the records the signed-in user decides today for an away
 * approver. `onBehalfOf(source, recordId)` gives that approver's name, or null when the user decides
 * the record themselves or not at all. The server checks every decision again.
 */
export function useOnBehalfDecisions() {
  const [items, setItems] = useState<ApprovalDelegationOnBehalf[]>([]);

  useEffect(() => {
    let cancelled = false;
    approvalDelegationsApi
      .onBehalf()
      .then((response) => {
        if (!cancelled) setItems(response.data);
      })
      // Without the list the page shows the user's own decisions only.
      .catch(() => {
        if (!cancelled) setItems([]);
      });
    return () => {
      cancelled = true;
    };
  }, []);

  return useCallback(
    (source: string, recordId: number | null | undefined) =>
      items.find((item) => item.source === source && item.recordId === recordId)?.delegatorName ??
      null,
    [items],
  );
}
