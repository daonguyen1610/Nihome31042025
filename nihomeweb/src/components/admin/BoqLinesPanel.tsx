import { useEffect, useState } from "react";
import { BoqLinesView } from "@/components/admin/BoqLinesView";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import type { ProjectBoqRevisionResponse } from "@/services/adminApi";

// The lines of one BOQ revision, loaded when the panel opens. Mount it with key={revisionId}.
export function BoqLinesPanel({
  load,
}: {
  load: () => Promise<{ data: ProjectBoqRevisionResponse }>;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [revision, setRevision] = useState<ProjectBoqRevisionResponse | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    load()
      .then(({ data }) => setRevision(data))
      .catch((reason) => setError(uiError(reason)));
    // Loads once per mount; the caller's key picks the revision.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  if (error)
    return (
      <p role="alert" className="text-sm text-destructive">
        {error}
      </p>
    );
  if (!revision) return <p className="text-sm text-muted-foreground">{t("common.loading")}</p>;
  return (
    <BoqLinesView
      lines={revision.lines}
      sheetOrder={(revision.sheets ?? []).map((sheet) => sheet.name)}
      currency={revision.currency}
    />
  );
}
