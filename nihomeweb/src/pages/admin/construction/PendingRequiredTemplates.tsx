import { useEffect, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { localizedName } from "@/lib/category";
import { useI18n } from "@/lib/i18n";
import { adminApi, type RequiredQaQcTemplateResponse } from "@/services/adminApi";

/** What starting construction approves along with the preparation (005 FR-024). */
export function PendingRequiredTemplates({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [rows, setRows] = useState<RequiredQaQcTemplateResponse[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let active = true;
    setError(null);
    adminApi
      .listRequiredQaQcTemplates(projectId)
      .then(({ data }) => active && setRows(data.filter((row) => !row.approvedAt)))
      .catch(
        (cause) =>
          active && setError(uiError(cause, t("construction.requiredTemplates.loadError"))),
      );
    return () => {
      active = false;
    };
  }, [projectId, t, uiError]);

  if (error) return <p className="text-sm text-destructive">{error}</p>;
  if (rows.length === 0) return null;

  return (
    <div className="text-sm" data-testid="cm-preparation-pending-templates">
      <p className="font-medium">
        {t("construction.requiredTemplates.approvedByStart", { count: rows.length })}
      </p>
      <ul className="max-h-32 list-disc overflow-y-auto pl-5 text-muted-foreground">
        {rows.map((row) => (
          <li key={row.id}>
            {row.code} v{row.version} · {localizedName(row, lang)}
          </li>
        ))}
      </ul>
    </div>
  );
}
