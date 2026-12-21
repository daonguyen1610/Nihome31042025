import { useCallback, useState } from "react";
import { useSearchParams } from "react-router-dom";

export const constructionProjectPageSize = 20;

export function useConstructionProjectPage(recordParam: string, initialPage = 1) {
  const [params] = useSearchParams();
  const recordId = Number(params.get(recordParam)) || undefined;
  const [page, setPage] = useState(initialPage);
  const [total, setTotal] = useState(0);
  const readTotal = useCallback((count: unknown) => setTotal(Number(count) || 0), []);
  return { page, setPage, total, readTotal, recordId };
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
