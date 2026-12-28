import { useState, type ComponentProps } from "react";
import { Archive, ArchiveRestore } from "lucide-react";
import { ConstructionDeletionControl } from "@/pages/admin/construction/ConstructionDeletionControl";
import { ConstructionStatusBadge } from "@/pages/admin/construction/constructionUi";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { usePermissions } from "@/hooks/usePermissions";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { archiveFailureLine } from "@/lib/apiError";
import { formatDateTime, toDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import type { RecordArchiveApi, RecordArchiveFields } from "@/services/admin/recordArchiveApi";

/** Archive fields every archivable record exposes. */
export interface ArchivableRecord extends RecordArchiveFields {
  id: number;
  rowVersion?: string;
}

const MIN_REASON = 3;
const MAX_REASON = 500;

const restoreOpen = (record: ArchivableRecord) =>
  ((record.restoreUntil && toDate(record.restoreUntil)?.getTime()) || 0) > Date.now();

export function RecordArchiveViews({
  archived,
  onChange,
}: {
  archived: boolean;
  onChange: (archived: boolean) => void;
}) {
  const { t } = useI18n();
  return (
    <div className="flex flex-wrap gap-2">
      {[false, true].map((view) => (
        <Button
          key={String(view)}
          variant={archived === view ? "secondary" : "ghost"}
          size="sm"
          aria-pressed={archived === view}
          onClick={() => {
            if (archived !== view) onChange(view);
          }}
          data-testid={view ? "record-archived-view" : "record-active-view"}
        >
          {t(view ? "recordArchive.viewArchived" : "recordArchive.viewActive")}
        </Button>
      ))}
    </div>
  );
}

export function ArchivedBadge({
  record,
  archived = Boolean(record?.archivedAt),
}: {
  record?: RecordArchiveFields;
  archived?: boolean;
}) {
  const { t } = useI18n();
  if (!archived) return null;
  return (
    <>
      {/* Keeps the badge off a name it follows inline; flex rows drop the space. */}{" "}
      <ConstructionStatusBadge tone="muted">
        {t("recordArchive.status.archived")}
      </ConstructionStatusBadge>
    </>
  );
}

export function RecordArchiveInfo({
  record,
  restoreWithoutDeadline = false,
}: {
  record: ArchivableRecord;
  restoreWithoutDeadline?: boolean;
}) {
  const { t, lang } = useI18n();
  if (!record.archivedAt) return null;
  return (
    <p className="flex min-w-0 basis-full items-start gap-1.5 text-xs text-muted-foreground">
      <Archive aria-hidden="true" className="mt-0.5 h-3 w-3 shrink-0" />
      <span className="[overflow-wrap:anywhere]">
        {t("recordArchive.reasonValue", { reason: record.archiveReason ?? "" })}
        {" · "}
        {restoreWithoutDeadline
          ? t("customers.archive.restoreAnytime")
          : t("recordArchive.restoreUntil", { date: formatDateTime(record.restoreUntil, lang) })}
        {!restoreWithoutDeadline && !restoreOpen(record) && (
          <>
            {" · "}
            {t("recordArchive.error.restoreExpired")}
          </>
        )}
      </span>
    </p>
  );
}

interface NamedRecord {
  id: number;
  name: string;
}

/** What the reason dialog archives: one record, or the selected rows. */
export type ArchiveTarget = NamedRecord | NamedRecord[] | null;

export function ArchiveRecordDialog({
  target,
  api,
  onClose,
  onArchived,
  note,
  restoreWithoutDeadline = false,
}: {
  target: ArchiveTarget;
  api: Pick<RecordArchiveApi<unknown>, "archive" | "bulkArchive">;
  onClose: () => void;
  onArchived: () => void;
  note?: string;
  restoreWithoutDeadline?: boolean;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [failures, setFailures] = useState<string[]>([]);
  if (!target) return null;
  const trimmed = reason.trim();
  const valid = trimmed.length >= MIN_REASON && trimmed.length <= MAX_REASON;

  const close = () => {
    setReason("");
    setError(null);
    setFailures([]);
    onClose();
  };

  const submit = async () => {
    if (!valid || busy) return;
    setBusy(true);
    setError(null);
    try {
      if (Array.isArray(target)) {
        const { data } = await api.bulkArchive(
          target.map((record) => record.id),
          trimmed,
        );
        toast({
          title: t("recordArchive.bulkArchived", {
            archived: groupNumber(data.archivedIds.length),
            requested: groupNumber(data.requested),
          }),
        });
        onArchived();
        // Keep the dialog open to say which rows stayed, and why.
        if (data.failures.length > 0) {
          setFailures(
            data.failures.map((failure) =>
              archiveFailureLine(
                target.find((record) => record.id === failure.id)?.name ?? `#${failure.id}`,
                failure,
                t,
              ),
            ),
          );
          return;
        }
      } else {
        await api.archive(target.id, trimmed);
        toast({ title: t("recordArchive.archived") });
        onArchived();
      }
      close();
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !busy && close()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t("recordArchive.action.archive")}</DialogTitle>
          <DialogDescription>
            {Array.isArray(target)
              ? t("recordArchive.confirmBulkArchive", { count: groupNumber(target.length) })
              : t(
                  restoreWithoutDeadline
                    ? "recordArchive.confirmArchiveAnyTime"
                    : "recordArchive.confirmArchive",
                  { name: target.name },
                )}
          </DialogDescription>
        </DialogHeader>
        {note && <p className="text-sm text-muted-foreground">{note}</p>}
        {failures.length > 0 ? (
          <>
            <ul role="alert" className="space-y-1 text-sm text-destructive">
              {failures.map((failure, index) => (
                <li key={index}>{failure}</li>
              ))}
            </ul>
            <DialogFooter>
              <Button type="button" variant="outline" onClick={close}>
                {t("common.close")}
              </Button>
            </DialogFooter>
          </>
        ) : (
          <form
            className="space-y-4"
            onSubmit={(event) => {
              event.preventDefault();
              void submit();
            }}
          >
            <div className="space-y-2">
              <Label htmlFor="record-archive-reason">{t("recordArchive.reason")}</Label>
              <Textarea
                id="record-archive-reason"
                value={reason}
                onChange={(event) => setReason(event.target.value)}
                maxLength={MAX_REASON}
                required
                disabled={busy}
                aria-describedby="record-archive-reason-hint"
              />
              <p id="record-archive-reason-hint" className="text-sm text-muted-foreground">
                {t("recordArchive.reasonHint")}
              </p>
              {error && (
                <p role="alert" className="whitespace-pre-line text-destructive">
                  {error}
                </p>
              )}
            </div>
            <DialogFooter>
              <Button type="button" variant="outline" disabled={busy} onClick={close}>
                {t("common.cancel")}
              </Button>
              <Button type="submit" disabled={busy || !valid} data-testid="record-archive-confirm">
                <Archive className="mr-2 h-4 w-4" />
                {t(busy ? "common.saving" : "recordArchive.action.archive")}
              </Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  );
}

/** Restore and permanent delete of one archived record. */
export type ArchiveChange = "archived" | "restored" | "purged";

export function ArchivedRecordActions({
  record,
  name,
  api,
  canRestore,
  canPurge,
  onChanged,
  restoreWithoutDeadline = false,
}: {
  record: ArchivableRecord;
  name: string;
  api: Pick<RecordArchiveApi<unknown>, "restore" | "deletionImpact" | "purge">;
  canRestore: boolean;
  canPurge: boolean;
  restoreWithoutDeadline?: boolean;
  onChanged: (change: ArchiveChange) => void;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  if (!record.archivedAt) return null;

  const restore = async () => {
    setConfirming(false);
    setBusy(true);
    try {
      await api.restore(record.id);
      toast({ title: t("recordArchive.restored") });
      onChanged("restored");
    } catch (cause) {
      toast({ title: uiError(cause), variant: "destructive" });
    } finally {
      setBusy(false);
    }
  };

  return (
    <>
      {canRestore && (restoreWithoutDeadline || restoreOpen(record)) && (
        <Button
          size="sm"
          variant="outline"
          className="self-start"
          disabled={busy}
          onClick={() => setConfirming(true)}
          data-testid="record-restore"
        >
          <ArchiveRestore className="mr-2 h-4 w-4" />
          {t("recordArchive.action.restore")}
        </Button>
      )}
      {canPurge && (
        <ConstructionDeletionControl
          label={t("deletionImpact.confirm")}
          successMessage={t("recordArchive.purged")}
          rowVersion={record.rowVersion}
          getImpact={() => api.deletionImpact(record.id)}
          deleteRecord={(request) => api.purge(record.id, request)}
          onDeleted={() => onChanged("purged")}
        />
      )}
      <AlertDialog open={confirming} onOpenChange={setConfirming}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("recordArchive.action.restore")}</AlertDialogTitle>
            <AlertDialogDescription>
              {t("recordArchive.confirmRestore", { name })}
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction onClick={() => void restore()} data-testid="record-restore-confirm">
              {t("recordArchive.action.restore")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </>
  );
}

export function RecordArchiveActions({
  record,
  name,
  api,
  canArchive,
  canRestore,
  canPurge,
  onChanged,
  note,
  showArchivedInfo = true,
  restoreWithoutDeadline = false,
}: {
  record: ArchivableRecord;
  name: string;
  api: RecordArchiveApi<unknown>;
  canArchive: boolean;
  canRestore: boolean;
  canPurge: boolean;
  onChanged: (change: ArchiveChange) => void;
  note?: string;
  showArchivedInfo?: boolean;
  restoreWithoutDeadline?: boolean;
}) {
  const { t } = useI18n();
  const [target, setTarget] = useState<ArchiveTarget>(null);
  if (record.archivedAt) {
    return (
      <>
        {showArchivedInfo && (
          <RecordArchiveInfo record={record} restoreWithoutDeadline={restoreWithoutDeadline} />
        )}
        <ArchivedRecordActions
          record={record}
          name={name}
          api={api}
          canRestore={canRestore}
          restoreWithoutDeadline={restoreWithoutDeadline}
          canPurge={canPurge}
          onChanged={onChanged}
        />
      </>
    );
  }
  if (!canArchive) return null;
  return (
    <>
      <Button
        size="sm"
        variant="outline"
        onClick={() => setTarget({ id: record.id, name })}
        data-testid="record-archive"
      >
        <Archive className="mr-2 h-4 w-4" />
        {t("recordArchive.action.archive")}
      </Button>
      <ArchiveRecordDialog
        target={target}
        api={api}
        note={note}
        restoreWithoutDeadline={restoreWithoutDeadline}
        onClose={() => setTarget(null)}
        onArchived={() => onChanged("archived")}
      />
    </>
  );
}

export function SiteRecordArchiveActions({
  module,
  ...props
}: Omit<ComponentProps<typeof RecordArchiveActions>, "canArchive" | "canRestore" | "canPurge"> & {
  module: string;
}) {
  const { has } = usePermissions();
  return (
    <RecordArchiveActions
      {...props}
      canArchive={has(`${module}.archive`)}
      canRestore={has(`${module}.restore`)}
      canPurge={has(`${module}.purge`)}
    />
  );
}
