import { useEffect, useMemo, useState } from "react";
import { usePermissions } from "@/hooks/usePermissions";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi } from "@/services/adminApi";

/**
 * People who can be picked as project manager: the responsible options narrowed to the holders of
 * the "be project manager" permission. The server refuses anyone else, so the list never offers them.
 */
export function useManagerOptions(includeOthers: boolean, enabled = true) {
  const { has } = usePermissions();
  const canRead = enabled && has(ADMIN_PERMS.operationalProjects);
  const options = useResponsibleOptions(includeOthers && canRead);
  const [holders, setHolders] = useState<Set<number> | null>(null);

  useEffect(() => {
    if (!canRead) return;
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
  }, [canRead]);

  return useMemo(
    () => (canRead && holders ? options.filter((option) => holders.has(Number(option.value))) : []),
    [canRead, options, holders],
  );
}
