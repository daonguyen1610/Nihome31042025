import { useEffect, useMemo, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { adminApi, type ProjectScheduleProgressResponse } from "@/services/adminApi";

/** Loads the figures for the published revision; nothing is requested while no revision is published. */
export function useProjectScheduleProgress(projectId: number, publishedRevisionId: number | null) {
  const uiError = useUiError();
  const [progress, setProgress] = useState<ProjectScheduleProgressResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (publishedRevisionId == null) {
      setProgress(null);
      setError(null);
      return;
    }
    const controller = new AbortController();
    adminApi.getProjectScheduleProgress(projectId, controller.signal).then(
      ({ data }) => {
        if (controller.signal.aborted) return;
        setProgress(data.status === "NotPublished" ? null : data);
        setError(null);
      },
      (cause: unknown) => {
        if (controller.signal.aborted) return;
        setProgress(null);
        setError(uiError(cause));
      },
    );
    return () => controller.abort();
  }, [projectId, publishedRevisionId, uiError]);

  const rowByNode = useMemo(
    () => new Map(progress?.rows.map((row) => [row.nodeId, row]) ?? []),
    [progress],
  );
  return { progress, error, rowByNode };
}
