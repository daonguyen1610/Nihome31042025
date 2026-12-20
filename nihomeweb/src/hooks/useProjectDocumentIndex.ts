import { useEffect, useState } from "react";
import { adminApi, type ProjectDocumentResponse } from "@/services/adminApi";

// Rows of one page ask for the same project at once; one request serves them all.
const FRESH_MS = 15_000;
const cache = new Map<number, { at: number; request: Promise<ProjectDocumentResponse[]> }>();
const listeners = new Set<() => void>();

export const refreshProjectDocumentIndex = (projectId: number) => {
  cache.delete(projectId);
  listeners.forEach((listener) => listener());
};

const load = (projectId: number) => {
  const cached = cache.get(projectId);
  if (cached && Date.now() - cached.at < FRESH_MS) return cached.request;
  // A user without the right to list the project's documents just sees no Drive state.
  const request = adminApi
    .listProjectDocuments(projectId)
    .then((response) => response.data)
    .catch(() => [] as ProjectDocumentResponse[]);
  cache.set(projectId, { at: Date.now(), request });
  return request;
};

/** The documents of one project, shared by every row that asks for them. */
export function useProjectDocumentIndex(projectId: number | null | undefined) {
  const [documents, setDocuments] = useState<ProjectDocumentResponse[]>([]);
  const [version, setVersion] = useState(0);

  useEffect(() => {
    const onRefresh = () => setVersion((value) => value + 1);
    listeners.add(onRefresh);
    return () => {
      listeners.delete(onRefresh);
    };
  }, []);

  useEffect(() => {
    if (!projectId) return;
    let active = true;
    void load(projectId).then((items) => active && setDocuments(items));
    return () => {
      active = false;
    };
  }, [projectId, version]);

  return documents;
}
