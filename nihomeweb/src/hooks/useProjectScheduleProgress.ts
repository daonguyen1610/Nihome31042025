import { useEffect, useMemo, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { adminApi, type ProjectScheduleProgressResponse } from "@/services/adminApi";

/** Loads the figures for the published revision; nothing is requested while no revision is published. */
export function useProjectScheduleProgress(projectId: number, publishedVersion: number | null) {
  const uiError = useUiError();
  const [result, setResult] = useState<{
    projectId: number;
    version: number;
    progress?: ProjectScheduleProgressResponse;
    error?: string;
  } | null>(null);

  const current =
    result?.projectId === projectId && result.version === publishedVersion ? result : null;
  const progress = current?.progress ?? null;

  useEffect(() => {
    if (publishedVersion == null) {
      setResult(null);
      return;
    }
    const controller = new AbortController();
    const scope = { projectId, version: publishedVersion };
    adminApi.getProjectScheduleProgress(projectId, controller.signal).then(
      ({ data }) => {
        if (controller.signal.aborted) return;
        setResult({
          ...scope,
          progress:
            data.status !== "NotPublished" && data.revisionVersion === publishedVersion
              ? data
              : undefined,
        });
      },
      (cause: unknown) => {
        if (controller.signal.aborted) return;
        setResult({ ...scope, error: uiError(cause) });
      },
    );
    return () => controller.abort();
  }, [projectId, publishedVersion, uiError]);

  const rowByNode = useMemo(
    () => new Map(progress?.rows.map((row) => [row.nodeId, row]) ?? []),
    [progress],
  );
  return { progress, error: current?.error ?? null, rowByNode };
}
