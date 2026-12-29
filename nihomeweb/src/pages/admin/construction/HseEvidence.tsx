import { useId, useRef, useState } from "react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { compressJpeg } from "@/lib/compressJpeg";
import { formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type HseViolationEvidence,
  type HseViolationResponse,
} from "@/services/adminApi";

const evidenceExtensions = /\.(jpe?g|png|mp4|mov)$/i;
const paperExtensions = /\.(pdf|jpe?g|png|mp4|mov)$/i;
const evidenceLimit = 100 * 1024 * 1024;

/** Picks files and attaches them; without a kind the server takes it from the record status. */
export function HseUpload({
  projectId,
  record,
  kind,
  multiple = true,
  label,
  onChanged,
}: {
  projectId: number;
  record: HseViolationResponse;
  kind?: HseViolationEvidence["kind"];
  multiple?: boolean;
  label: string;
  onChanged: (next: HseViolationResponse) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const input = useRef<HTMLInputElement>(null);
  const inputId = useId();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  // Declarations and investigation minutes are papers, so they may also come as PDF.
  const paper = !!kind && kind !== "Violation" && kind !== "Remediation";

  async function add(files: File[]) {
    setError(null);
    const allowed = paper ? paperExtensions : evidenceExtensions;
    if (files.some((file) => !allowed.test(file.name) || file.size > evidenceLimit)) {
      setError(t(paper ? "hse.duty.fileHint" : "admin.hseViolations.evidence.hint"));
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
          kind,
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
    <div className="space-y-2">
      <label htmlFor={inputId} className="sr-only">
        {label}
      </label>
      <input
        id={inputId}
        ref={input}
        type="file"
        hidden
        multiple={multiple}
        accept={paper ? ".pdf,.jpg,.jpeg,.png,.mp4,.mov" : ".jpg,.jpeg,.png,.mp4,.mov"}
        onChange={(event) => {
          const chosen = Array.from(event.target.files ?? []);
          event.target.value = "";
          if (chosen.length) void add(chosen);
        }}
      />
      <Button
        type="button"
        variant="outline"
        className="h-auto min-h-11 whitespace-normal sm:min-h-9"
        disabled={busy}
        onClick={() => input.current?.click()}
      >
        {busy ? t("common.loading") : label}
      </Button>
      {kind === "FineDocument" && !error && (
        <p className="text-xs text-muted-foreground">{t("hse.duty.fileHint")}</p>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
    </div>
  );
}

const kindLabelKey = (kind: HseViolationEvidence["kind"]) =>
  kind === "Violation"
    ? "admin.hseViolations.evidence.violation"
    : kind === "Remediation"
      ? "admin.hseViolations.evidence.remediation"
      : kind === "FineDocument"
        ? "hse.fine.document"
        : `hse.duty.${kind}`;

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
  const canAdd = canManage && !record.archivedAt;
  const addKind = !canAdd
    ? null
    : record.status === "Draft"
      ? "Violation"
      : record.status === "Confirmed"
        ? "Remediation"
        : null;
  // A serious incident never waits as a draft, so its scene photos arrive after it is reported.
  const addScene =
    canAdd &&
    record.incidentKinds.length > 0 &&
    ["Reported", "Confirmed", "Remediated"].includes(record.status);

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
                {t(kindLabelKey(file.kind))}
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
      {(addKind || addScene) && (
        <div className="space-y-2">
          <p className="text-sm text-muted-foreground">{t("admin.hseViolations.evidence.hint")}</p>
          <div className="flex flex-wrap gap-2">
            {addKind && (
              <HseUpload
                projectId={projectId}
                record={record}
                label={t(`admin.hseViolations.evidence.add${addKind}`)}
                onChanged={onChanged}
              />
            )}
            {addScene && (
              <HseUpload
                projectId={projectId}
                record={record}
                kind="Violation"
                label={t("hse.incident.addScenePhoto")}
                onChanged={onChanged}
              />
            )}
          </div>
        </div>
      )}
    </section>
  );
}
