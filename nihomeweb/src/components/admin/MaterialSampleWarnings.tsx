import { Link } from "react-router-dom";
import { InlineWarning } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatNumber } from "@/lib/displaySettings";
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
    <div data-testid="material-sample-warnings">
      <InlineWarning
        message={
          <span className="block space-y-1 [overflow-wrap:anywhere]">
            <span className="block font-medium">{t("materialSamples.warning.title")}</span>
            <span className="block">{t("materialSamples.warning.hint")}</span>
          </span>
        }
      />
      <ul className="space-y-0.5">
        {rows.map(({ line, warning, requestIndex }) => (
          <li
            className="px-3 py-1 text-sm [overflow-wrap:anywhere]"
            key={`${requestIndex}-${warning.sampleId}-${warning.lineId}`}
          >
            {line.label ? <span className="font-medium">{line.label}: </span> : null}
            {t("materialSamples.warning.item", {
              code: warning.code,
              name: [
                t("materialSamples.lineNumber", { number: formatNumber(warning.lineNumber) }),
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
                  className="inline-flex items-center underline underline-offset-2 pointer-coarse:min-h-11"
                  to={`/admin/construction/material-samples?projectId=${projectId}&id=${warning.sampleId}`}
                >
                  {t("materialSamples.warning.open")}
                </Link>
              </>
            ) : null}
          </li>
        ))}
      </ul>
    </div>
  );
}
