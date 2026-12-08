import { useEffect, useState } from "react";
import { adminApi } from "@/services/adminApi";

/**
 * Ids of the people who can see the Project, the only ones a construction record can be given to.
 * Null while unknown; the server checks the choice again.
 */
export function useConstructionAssignees(
  module: "construction-tasks" | "punch-items" | "handover-records",
  operationalProjectId: number | null | undefined,
  designProjectId: number | null | undefined,
  enabled: boolean,
) {
  const [ids, setIds] = useState<Set<number> | null>(null);

  useEffect(() => {
    let cancelled = false;
    setIds(null);
    if (!enabled || (operationalProjectId == null && designProjectId == null)) return;
    adminApi
      .getConstructionAssigneeIds(module, operationalProjectId, designProjectId)
      .then(({ data }) => {
        if (!cancelled) setIds(new Set(data));
      })
      .catch(() => {
        /* the server still validates the choice */
      });
    return () => {
      cancelled = true;
    };
  }, [module, operationalProjectId, designProjectId, enabled]);

  return ids;
}
