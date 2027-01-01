import { useEffect, useMemo, useState } from "react";
import { collectLookupPages } from "@/lib/pagination";
import { adminApi, type ContractResponse } from "@/services/adminApi";

export function useDesignProjectContracts(contracts: ContractResponse[], projectId: number | null) {
  const [scoped, setScoped] = useState<{ projectId: number; contracts: ContractResponse[] }>();

  useEffect(() => {
    if (projectId == null) return;
    let current = true;
    void collectLookupPages((page) =>
      adminApi.listContracts({
        page,
        pageSize: 100,
        direction: "Upstream",
        operationalProjectId: projectId,
      }),
    )
      .then(({ data }) => {
        if (current) setScoped({ projectId, contracts: data.items });
      })
      .catch(() => {
        if (current) setScoped(undefined);
      });
    return () => {
      current = false;
    };
  }, [projectId]);

  return useMemo(() => {
    if (!scoped || scoped.projectId !== projectId) return contracts;
    return Array.from(
      new Map([...contracts, ...scoped.contracts].map((item) => [item.id, item])).values(),
    );
  }, [contracts, projectId, scoped]);
}
