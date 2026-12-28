import { StatusPill } from "@/components/admin/StatusPill";
import { SyncedFileActions } from "@/components/admin/SyncedFileActions";
import { useProjectDocumentActions, syncStatusTone } from "@/hooks/useProjectDocumentActions";
import {
  refreshProjectDocumentIndex,
  useProjectDocumentIndex,
} from "@/hooks/useProjectDocumentIndex";
import { usePermissions } from "@/hooks/usePermissions";
import { useI18n } from "@/lib/i18n";
import { ADMIN_PERMS } from "@/lib/adminPermissions";

type Props = {
  /** Operational project the file belongs to; nothing shows until it is known. */
  projectId: number | null | undefined;
  /** The owner's entity name and record id, as the document was filed with. */
  entityType: string;
  recordId: number;
  /** Stored path of the file in the owner's record; the file name is used when the path is not shown. */
  path?: string | null;
  fileName?: string | null;
  /** False where the owner's screen already has its own send-again button. */
  allowRetry?: boolean;
  /** False where the owner's screen already shows the sync status. */
  showStatus?: boolean;
};

const normalize = (path: string) => path.trim().replace(/^\/+/, "").toLowerCase();

/**
 * The Drive state of a file that another record owns (acceptance, handover, contract, drawing...):
 * its sync status, a link to Drive, and check again / send again. The owner's row keeps its own
 * preview, download and delete.
 */
export function OwnedFileDriveActions({
  projectId,
  entityType,
  recordId,
  path,
  fileName,
  allowRetry = true,
  showStatus = true,
}: Props) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const documents = useProjectDocumentIndex(projectId);
  const controller = useProjectDocumentActions(projectId ?? 0, () =>
    refreshProjectDocumentIndex(projectId ?? 0),
  );
  const owned = documents.filter(
    (item) => item.sourceEntityType === entityType && item.sourceRecordId === recordId,
  );
  const document =
    (path
      ? owned.find((item) => item.managedPath && normalize(item.managedPath) === normalize(path))
      : null) ??
    (fileName ? owned.find((item) => item.originalFileName === fileName) : null) ??
    (!path && !fileName && owned.length === 1 ? owned[0] : null);
  if (!document) return null;
  return (
    <div className="flex flex-wrap items-center gap-1.5" data-testid="owned-file-drive-actions">
      {showStatus && (
        <StatusPill tone={syncStatusTone[document.syncStatus]}>
          {t(`operationalProjects.documents.syncStatus.${document.syncStatus}`)}
        </StatusPill>
      )}
      <SyncedFileActions
        document={document}
        controller={controller}
        canManage={has(ADMIN_PERMS.operationalProjectsManage)}
        showFile={false}
        allowDelete={false}
        allowRetry={allowRetry}
      />
    </div>
  );
}
