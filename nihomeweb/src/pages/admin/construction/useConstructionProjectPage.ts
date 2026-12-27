import { useCallback, useState } from "react";
import { useSearchParams } from "react-router-dom";

export const constructionProjectPageSize = 20;

export function useConstructionProjectPage(recordParam: string, initialPage = 1) {
  const [params, setParams] = useSearchParams();
  const recordId = Number(params.get(recordParam)) || undefined;
  const clearRecordId = () => {
    if (!params.has(recordParam)) return;
    const next = new URLSearchParams(params);
    next.delete(recordParam);
    setParams(next, { replace: true });
  };
  const [page, setPage] = useState(initialPage);
  const [total, setTotal] = useState(0);
  const readTotal = useCallback((count: unknown) => setTotal(Number(count) || 0), []);
  // A row added without reloading the list still has to show in the footer count.
  const countAddedRow = () => setTotal((count) => count + 1);
  return { page, setPage, total, readTotal, countAddedRow, recordId, clearRecordId };
}

export interface ConstructionListFilters {
  search: string;
  status: string;
  resourceType: string;
}

export const emptyConstructionListFilters: ConstructionListFilters = {
  search: "",
  status: "",
  resourceType: "",
};
