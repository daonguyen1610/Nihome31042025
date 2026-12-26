import { Link } from "react-router-dom";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import type { MaterialSampleWarning } from "@/services/materialSamplesApi";

export interface WarnedLine {
  /** Shown before the sample, so a request with many lines says which line is affected. */
  label?: string;
  warnings?: MaterialSampleWarning[] | null;
}

/**
 * NICON PH-06: a request line whose BOQ item has a sample that is not approved yet. It only warns;
 * the request can still be sent. The link shows only to people who may open the slips.
 */
export function MaterialSampleWarnings({
  projectId,
  lines,
}: {
  projectId: number;
  lines: WarnedLine[];
}) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const rows = lines.flatMap((line, requestIndex) =>
    (line.warnings ?? []).map((warning) => ({ line, warning, requestIndex })),
  );
  if (rows.length === 0) return null;
  const canOpen = has(ADMIN_PERMS.materialSamples);
  return (
    <div
      role="status"
      className="space-y-1 rounded-md border border-warning/40 p-3 text-sm"
      data-testid="material-sample-warnings"
    >
      <p className="font-medium text-warning-strong">{t("materialSamples.warning.title")}</p>
      <ul className="space-y-0.5">
        {rows.map(({ line, warning, requestIndex }) => (
          <li
            className="[overflow-wrap:anywhere]"
            key={`${requestIndex}-${warning.sampleId}-${warning.lineId}`}
          >
            {line.label ? <span className="font-medium">{line.label}: </span> : null}
            {t("materialSamples.warning.item", {
              code: warning.code,
              name: [
                t("materialSamples.lineNumber", { number: warning.lineNumber }),
                warning.materialCode,
                warning.name,
              ]
                .filter(Boolean)
                .join(" · "),
              status: t(`materialSamples.status.${warning.status}`),
            })}
            {warning.latestResult && (
              <>
                {" "}
                · {t("materialSamples.field.result")} ·{" "}
                {t(`materialSamples.result.${warning.latestResult}`)}
              </>
            )}
            {canOpen ? (
              <>
                {" · "}
                <Link
                  className="underline"
                  to={`/admin/construction/material-samples?projectId=${projectId}&id=${warning.sampleId}`}
                >
                  {t("materialSamples.warning.open")}
                </Link>
              </>
            ) : null}
          </li>
        ))}
      </ul>
      <p className="text-xs text-muted-foreground">{t("materialSamples.warning.hint")}</p>
    </div>
  );
}
