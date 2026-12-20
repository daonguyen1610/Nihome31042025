import { Download, ExternalLink, RefreshCcw, RotateCcw, Trash2 } from "lucide-react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { Button } from "@/components/ui/button";
import { InfoTip } from "@/components/ui/info-tip";
import {
  canRetryDocument,
  isLostOnDrive,
  type useProjectDocumentActions,
} from "@/hooks/useProjectDocumentActions";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import type { ProjectDocumentResponse } from "@/services/adminApi";

type Controller = ReturnType<typeof useProjectDocumentActions>;

type ButtonsProps = {
  document: ProjectDocumentResponse;
  controller: Controller;
  /** Sending again, keeping both copies and deleting need the manage permission. */
  canManage: boolean;
  /** Checking a lost file only needs the manage permission, not managing the project. */
  canVerify?: boolean;
  variant?: "ghost" | "outline";
};

/** Check again and send again: what to do with a file that failed or went missing. */
export function DocumentRecoveryButtons({
  document,
  controller,
  canManage,
  canVerify = canManage,
  allowRetry = true,
}: Omit<ButtonsProps, "variant"> & {
  /** False where the owner's screen already has its own send-again button. */
  allowRetry?: boolean;
}) {
  const { t } = useI18n();
  const busy = controller.busyId === document.id;
  return (
    <>
      {canVerify && isLostOnDrive(document) && (
        <Button
          size="sm"
          variant="outline"
          onClick={() => void controller.run(document, "verify")}
          disabled={busy}
          aria-label={t("operationalProjects.documents.verifyAria", {
            name: document.originalFileName,
          })}
        >
          <RefreshCcw className="mr-1.5 h-4 w-4" />
          {t("operationalProjects.documents.verify")}
        </Button>
      )}
      {canManage && allowRetry && canRetryDocument(document) && (
        <Button
          size="sm"
          variant="outline"
          onClick={() => void controller.run(document, "retry")}
          disabled={busy}
          aria-label={t("operationalProjects.documents.retryAria", {
            name: document.originalFileName,
          })}
        >
          <RotateCcw className="mr-1.5 h-4 w-4" />
          {t("operationalProjects.documents.retry")}
        </Button>
      )}
    </>
  );
}

/**
 * Every action of a file that syncs to Drive: preview, download, open in Drive, check again,
 * send again, keep both and delete. A file owned by another record is deleted at its source.
 */
export function SyncedFileActions({
  document,
  controller,
  canManage,
  canVerify = canManage,
  variant = "outline",
  showRecovery = true,
  allowDelete = true,
  showFile = true,
  allowRetry = true,
}: ButtonsProps & {
  allowRetry?: boolean;
  /** False where the row already has its own preview and download for the same file. */
  showFile?: boolean;
  /** False when the caller shows the recovery buttons beside the sync notice. */
  showRecovery?: boolean;
  /** False where the file is evidence for another record and is removed there. */
  allowDelete?: boolean;
}) {
  const { t } = useI18n();
  const busy = controller.busyId === document.id;
  const ownedByAnotherRecord = document.sourceType === "ExistingManagedFile";
  const canOpenFile =
    showFile &&
    document.isDownloadable &&
    (document.syncStatus !== "Missing" || document.hasServerCopy);
  return (
    <div
      className={cn(
        "flex items-center gap-1",
        variant === "ghost" && "[&_a]:px-2 [&_button]:px-2",
        variant === "outline" ? "flex-wrap" : "flex-nowrap",
      )}
      data-testid={`project-document-actions-${document.id}`}
    >
      {canOpenFile && (
        <>
          <AdminFilePreview
            fileName={document.originalFileName}
            contentType={document.contentType}
            label={t("common.previewFile")}
            showLabel={variant === "outline"}
            variant={variant}
            size="sm"
            fetchFile={() => controller.fetchFile(document)}
          />
          <Button
            size="sm"
            variant={variant}
            onClick={() => void controller.download(document)}
            disabled={busy}
            aria-label={t("operationalProjects.documents.downloadAria", {
              name: document.originalFileName,
            })}
          >
            <Download className="mr-1.5 h-4 w-4" />
            {t("operationalProjects.documents.download")}
          </Button>
        </>
      )}
      {document.driveWebViewLink && (
        <Button size="sm" variant={variant} asChild>
          <a
            href={document.driveWebViewLink}
            target="_blank"
            rel="noreferrer noopener"
            aria-label={t("operationalProjects.documents.openDriveAria", {
              name: document.originalFileName,
            })}
          >
            <ExternalLink className="mr-1.5 h-4 w-4" />
            {t("operationalProjects.documents.openDrive")}
          </a>
        </Button>
      )}
      {showRecovery && (
        <DocumentRecoveryButtons
          document={document}
          controller={controller}
          canManage={canManage}
          canVerify={canVerify}
          allowRetry={allowRetry}
        />
      )}
      {canManage && document.conflictState === "PendingConfirmation" && (
        <Button
          size="sm"
          variant="outline"
          onClick={() => void controller.run(document, "resolve")}
          disabled={busy}
        >
          {t("operationalProjects.documents.keepBoth")}
        </Button>
      )}
      {canManage && allowDelete && !ownedByAnotherRecord && (
        <Button
          size="sm"
          variant={variant}
          className="text-destructive hover:bg-destructive/10 hover:text-destructive"
          onClick={() => void controller.run(document, "delete")}
          disabled={busy}
          aria-label={t("operationalProjects.documents.deleteAria", {
            name: document.originalFileName,
          })}
        >
          <Trash2 className="mr-1.5 h-4 w-4" />
          {t("common.delete")}
        </Button>
      )}
      {canManage && allowDelete && ownedByAnotherRecord && (
        <InfoTip>{t("operationalProjects.documents.deleteAtSource")}</InfoTip>
      )}
    </div>
  );
}
