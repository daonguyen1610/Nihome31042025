import { useState } from "react";
import { useConfirm } from "@/components/ui/confirmation";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import type { StatusTone } from "@/components/admin/StatusPill";
import {
  adminApi,
  type ProjectDocumentResponse,
  type ProjectDocumentSyncStatus,
} from "@/services/adminApi";

export const syncStatusTone: Record<ProjectDocumentSyncStatus, StatusTone> = {
  Pending: "neutral",
  Processing: "warning",
  Synced: "success",
  Failed: "danger",
  Deleted: "neutral",
  Conflict: "warning",
  Missing: "danger",
  Damaged: "warning",
};

export type DocumentAction = "retry" | "resolve" | "delete" | "verify";

export const isLostOnDrive = (document: ProjectDocumentResponse) =>
  document.syncStatus === "Missing" || document.syncStatus === "Damaged";

/** Sending again needs a copy to send: a file lost from Drive must still be on the server. */
export const canRetryDocument = (document: ProjectDocumentResponse) =>
  (document.syncStatus === "Missing" && Boolean(document.hasServerCopy)) ||
  document.syncStatus === "Failed" ||
  (document.syncStatus === "Pending" && Boolean(document.nextSyncAttemptAt));

/**
 * One place for what a person can do with a file that syncs to Drive: the calls, the confirmations,
 * the messages. Every screen that lists such files uses it, so the buttons behave the same everywhere.
 */
export function useProjectDocumentActions(
  projectId: number,
  onChanged: (document: ProjectDocumentResponse, action: DocumentAction) => void | Promise<void>,
) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const [busyId, setBusyId] = useState<number | null>(null);

  const fail = (reason: unknown) =>
    toast({ title: t("common.error"), description: uiError(reason), variant: "destructive" });

  const run = async (document: ProjectDocumentResponse, action: DocumentAction) => {
    if (
      action === "delete" &&
      !(await confirmAction(
        t("operationalProjects.documents.deleteConfirm", { name: document.originalFileName }),
      ))
    )
      return;
    if (
      action === "resolve" &&
      !(await confirmAction(
        t("operationalProjects.documents.keepBothConfirm", { name: document.originalFileName }),
        { destructive: false },
      ))
    )
      return;
    setBusyId(document.id);
    try {
      if (action === "retry") await adminApi.retryProjectDocument(projectId, document.id);
      if (action === "verify") await adminApi.verifyProjectDocument(projectId, document.id);
      if (action === "resolve")
        await adminApi.resolveProjectDocumentKeepBoth(projectId, document.id);
      if (action === "delete") await adminApi.deleteProjectDocument(projectId, document.id);
      toast({ title: t(`operationalProjects.documents.${action}Success`) });
      await onChanged(document, action);
    } catch (reason) {
      fail(reason);
    } finally {
      setBusyId(null);
    }
  };

  const fetchFile = (document: ProjectDocumentResponse) =>
    adminApi.downloadProjectDocument(projectId, document.id).then((res) => res.data);

  const download = async (document: ProjectDocumentResponse) => {
    setBusyId(document.id);
    try {
      saveBlob(await fetchFile(document), document.originalFileName);
    } catch (reason) {
      fail(reason);
    } finally {
      setBusyId(null);
    }
  };

  return { busyId, run, download, fetchFile };
}
