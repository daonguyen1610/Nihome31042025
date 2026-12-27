import { useCallback, useEffect, useRef, useState } from "react";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { myWorkApi, type PendingApprovalItem } from "@/services/admin/myWorkApi";

/** Records waiting for the caller's decision; the server applies each flow's own decide rule. */
export function usePendingApprovals() {
  const { t } = useI18n();
  const [items, setItems] = useState<PendingApprovalItem[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const latest = useRef(0);
  const load = useCallback(() => {
    const request = ++latest.current;
    const current = () => request === latest.current;
    setLoading(true);
    setError(null);
    myWorkApi
      .approvals()
      .then((response) => current() && setItems(response.data.items))
      .catch(
        (err) => current() && setError(extractApiError(err, t("myWork.approvals.loadError"), t)),
      )
      .finally(() => current() && setLoading(false));
  }, [t]);
  useEffect(load, [load]);
  return { data: items, error, loading, reload: load };
}
