import { useRef, useState } from "react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { compressJpeg } from "@/lib/compressJpeg";
import { formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi, type HseViolationResponse } from "@/services/adminApi";

const evidenceExtensions = /\.(jpe?g|png|mp4|mov)$/i;
const evidenceLimit = 100 * 1024 * 1024;

/** Photos of the violation and proof of each fix. Added files cannot be removed. */
export function HseEvidence({
  projectId,
  record,
  canManage,
  onChanged,
}: {
  projectId: number;
  record: HseViolationResponse;
  canManage: boolean;
  onChanged: (next: HseViolationResponse) => void;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const input = useRef<HTMLInputElement>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const addKind =
    !canManage || record.archivedAt
      ? null
      : record.status === "Draft"
        ? "Violation"
        : record.status === "Confirmed"
          ? "Remediation"
          : null;

  async function add(files: File[]) {
    setError(null);
    if (files.some((file) => !evidenceExtensions.test(file.name) || file.size > evidenceLimit)) {
      setError(t("admin.hseViolations.evidence.hint"));
      return;
    }
    setBusy(true);
    try {
      for (const file of files) {
        const { data } = await adminApi.addHseEvidence(
          projectId,
          record.id,
          await compressJpeg(file),
          record.remediationRound,
        );
        onChanged(data);
      }
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="min-w-0 space-y-3 border-t border-border pt-4">
      <h3 className="font-semibold">{t("admin.hseViolations.evidence.title")}</h3>
      {!record.evidence.length && (
        <p className="text-sm text-muted-foreground">{t("admin.hseViolations.evidence.empty")}</p>
      )}
      <ul className="divide-y">
        {record.evidence.map((file) => (
          <li key={file.documentId} className="flex flex-wrap items-center gap-2 py-2">
            <div className="min-w-0 flex-1 basis-48 break-words">
              <p className="text-sm">{file.fileName}</p>
              <p className="text-xs text-muted-foreground">
                {t(
                  file.kind === "Violation"
                    ? "admin.hseViolations.evidence.violation"
                    : "admin.hseViolations.evidence.remediation",
                )}
                {" · "}
                {file.createdByName && `${file.createdByName} · `}
                {formatDateTime(file.createdAt, lang)}
              </p>
              {file.kind === "Remediation" && file.round !== record.remediationRound && (
                <p className="text-xs text-muted-foreground">
                  {t("admin.hseViolations.evidence.oldRound")}
                </p>
              )}
            </div>
            <AdminFilePreview
              fileName={file.fileName}
              contentType={file.contentType}
              className="min-h-11 min-w-11 shrink-0 sm:min-h-0 sm:min-w-0"
              fetchFile={async () =>
                (await adminApi.getHseEvidenceContent(projectId, record.id, file.documentId)).data
              }
            />
          </li>
        ))}
      </ul>
      {addKind && (
        <div className="space-y-2">
          <p className="text-sm text-muted-foreground">{t("admin.hseViolations.evidence.hint")}</p>
          <input
            ref={input}
            type="file"
            hidden
            multiple
            accept=".jpg,.jpeg,.png,.mp4,.mov"
            aria-label={t(`admin.hseViolations.evidence.add${addKind}`)}
            onChange={(event) => {
              const chosen = Array.from(event.target.files ?? []);
              event.target.value = "";
              if (chosen.length) void add(chosen);
            }}
          />
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-0"
            disabled={busy}
            onClick={() => input.current?.click()}
          >
            {busy ? t("common.loading") : t(`admin.hseViolations.evidence.add${addKind}`)}
          </Button>
        </div>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </section>
  );
}
