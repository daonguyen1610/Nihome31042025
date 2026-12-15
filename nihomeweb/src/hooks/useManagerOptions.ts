import { useEffect, useMemo, useState } from "react";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { adminApi } from "@/services/adminApi";

/**
 * People who can be picked as project manager: the responsible options narrowed to the holders of
 * the "be project manager" permission. The server refuses anyone else, so the list never offers them.
 */
export function useManagerOptions(includeOthers: boolean) {
  const options = useResponsibleOptions(includeOthers);
  const [holders, setHolders] = useState<Set<number> | null>(null);

  useEffect(() => {
    let cancelled = false;
    void adminApi
      .getProjectManagerCandidates()
      .then(({ data }) => {
        if (!cancelled) setHolders(new Set(data));
      })
      // No list means no one is offered; the page reports its own load errors.
      .catch(() => {
        if (!cancelled) setHolders(new Set());
      });
    return () => {
      cancelled = true;
    };
  }, []);

  return useMemo(
    () => (holders ? options.filter((option) => holders.has(Number(option.value))) : []),
    [options, holders],
  );
}
