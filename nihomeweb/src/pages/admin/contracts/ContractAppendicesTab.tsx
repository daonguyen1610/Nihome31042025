import { useUiError } from "@/hooks/useUiError";
import { useAppSelector } from "@/store";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { blankVoDraft, formatInstantDate } from "./contractDetailShared";
import { getUiError } from "@/lib/apiError";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { useEffect, useMemo, useState } from "react";
import {
  Archive,
  FileText,
  Loader2,
  Pencil,
  Plus,
  RotateCcw,
  Save,
  Send,
  ShieldCheck,
  ShieldX,
  X,
} from "lucide-react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { useI18n } from "@/lib/i18n";
import { formatDateTime, formatMoney, formatNumber, toDate } from "@/lib/displaySettings";
import { MoneyInput } from "@/components/ui/money-input";
import { cn } from "@/lib/utils";
import { useToast } from "@/hooks/use-toast";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { PersonChip } from "@/components/admin/PersonChip";
import BlockedNote from "@/components/admin/BlockedNote";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { useVisibleSelection } from "@/hooks/useBulkSelection";
import { ConstructionDeletionControl } from "../construction/ConstructionDeletionControl";
import {
  adminApi,
  type ContractAppendixFileInfo,
  type ContractAppendixResponse,
  type ContractResponse,
  type UpsertContractAppendixRequest,
} from "@/services/adminApi";
import { VO_STATUS_STYLES, formatDate, formatBytes } from "./contractDetailShared";

export interface VoDraft {
  id?: number;
  title: string;
  reason: string;
  valueDelta: string;
  files: ContractAppendixFileInfo[];
  pendingFiles: File[];
}

export interface VoTabProps {
  contract: ContractResponse;
  rows: ContractAppendixResponse[];
  targetId: string | null;
  canManage: boolean;
  canDecide: boolean;
  canArchive: boolean;
  canRestore: boolean;
  canPurge: boolean;
  refresh: () => Promise<void>;
}

const appendixFiles = (vo: ContractAppendixResponse): ContractAppendixFileInfo[] => {
  if (vo.files && vo.files.length > 0) return vo.files;
  if (!vo.filePath) return [];
  return [
    {
      filePath: vo.filePath,
      originalFileName: vo.originalFileName,
      fileSize: vo.fileSize,
      contentType: vo.contentType,
    },
  ];
};

const needsApprover = (status: ContractAppendixResponse["status"] | null | undefined) =>
  status === "Submitted" || status === "Approved";

export const VoTab = ({
  contract,
  rows,
  targetId,
  canManage,
  canDecide,
  canArchive,
  canRestore,
  canPurge,
  refresh,
}: VoTabProps) => {
  const currentUserId = useAppSelector((state) => state.auth.user?.userId);
  useEffect(() => {
    if (!targetId) return;
    document.getElementById(`contract-appendix-${targetId}`)?.focus();
  }, [targetId]);
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const { t } = useI18n();
  // The per-file limit from Settings, so the picker refuses what the server would.
  const uploadLimitMb = useUploadLimit("contracts");
  const { toast } = useToast();
  const [draft, setDraft] = useState<VoDraft | null>(null);
  const [saving, setSaving] = useState(false);
  const [pendingActionId, setPendingActionId] = useState<number | null>(null);
  const [rejectingVo, setRejectingVo] = useState<ContractAppendixResponse | null>(null);
  const [rejectNote, setRejectNote] = useState("");
  const [archiveTargets, setArchiveTargets] = useState<ContractAppendixResponse[]>([]);
  const [archiveReason, setArchiveReason] = useState("");
  const [archiveErrors, setArchiveErrors] = useState<string[]>([]);
  const [archiving, setArchiving] = useState(false);
  const trimmedReason = archiveReason.trim();
  const reasonIsValid = trimmedReason.length >= 3 && trimmedReason.length <= 500;

  const archivableRows = useMemo(
    () =>
      canArchive
        ? rows.filter(
            (row) => row.status !== "Archived" && (canDecide || !needsApprover(row.status)),
          )
        : [],
    [canArchive, canDecide, rows],
  );
  const archivableIds = useMemo(() => archivableRows.map((row) => row.id), [archivableRows]);
  const bulk = useVisibleSelection(archivableIds);
  const selectedRows = archivableRows.filter((row) => bulk.selectedIds.has(row.id));

  const openArchive = (targets: ContractAppendixResponse[]) => {
    setArchiveTargets(targets);
    setArchiveReason("");
    setArchiveErrors([]);
  };

  const confirmArchive = async () => {
    if (!reasonIsValid || archiving) return;
    setArchiving(true);
    try {
      const failedRows = [];
      const errors = [];
      for (const row of archiveTargets) {
        try {
          await adminApi.archiveContractAppendix(contract.id, row.id, trimmedReason);
          bulk.toggleOne(row.id, false);
        } catch (err) {
          failedRows.push(row);
          errors.push(`#${row.voNumber} ${row.title} · ${uiError(err)}`);
        }
      }
      const count = archiveTargets.length - failedRows.length;
      setArchiveTargets(failedRows);
      setArchiveErrors(errors);
      if (count > 0) toast({ title: t("contracts.appendix.archiveSuccess", { count }) });
      await refresh();
    } finally {
      setArchiving(false);
    }
  };

  const openCreate = () => setDraft(blankVoDraft());
  const openEdit = (vo: ContractAppendixResponse) =>
    setDraft({
      id: vo.id,
      title: vo.title,
      reason: vo.reason,
      valueDelta: String(vo.valueDelta),
      files: appendixFiles(vo),
      pendingFiles: [],
    });

  const submitDraft = async () => {
    if (!draft) return;
    const delta = Number(draft.valueDelta);
    if (!Number.isFinite(delta) || delta === 0) {
      toast({ variant: "destructive", title: t("contracts.appendix.mustBeNonZero") });
      return;
    }
    if (!draft.title.trim() || !draft.reason.trim()) {
      toast({ variant: "destructive", title: t("contracts.documents.missingFields") });
      return;
    }
    setSaving(true);
    const uploaded: ContractAppendixFileInfo[] = [];
    try {
      for (const file of draft.pendingFiles) {
        const { data } = await adminApi.uploadContractAppendixFile(contract.id, file);
        uploaded.push(data);
      }
      const files = [...draft.files, ...uploaded];
      const primary = files[0];
      const body: UpsertContractAppendixRequest = {
        title: draft.title.trim(),
        reason: draft.reason.trim(),
        valueDelta: delta,
        files,
        filePath: primary?.filePath ?? null,
        originalFileName: primary?.originalFileName ?? null,
        fileSize: primary?.fileSize ?? null,
        contentType: primary?.contentType ?? null,
      };
      if (draft.id) {
        await adminApi.updateContractAppendix(contract.id, draft.id, body);
      } else {
        await adminApi.createContractAppendix(contract.id, body);
      }
      setDraft(null);
      await refresh();
    } catch (err) {
      if (uploaded.length > 0) {
        setDraft((current) =>
          current
            ? {
                ...current,
                files: [...current.files, ...uploaded],
                pendingFiles: current.pendingFiles.slice(uploaded.length),
              }
            : current,
        );
      }
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setSaving(false);
    }
  };

  const runAction = async (
    vo: ContractAppendixResponse,
    kind: "submit" | "approve" | "restore",
  ) => {
    setPendingActionId(vo.id);
    try {
      if (kind === "submit") await adminApi.submitContractAppendix(contract.id, vo.id);
      else if (kind === "approve") await adminApi.approveContractAppendix(contract.id, vo.id);
      else {
        const confirmed = await confirmAction(
          t("contracts.appendix.confirmRestore", { title: vo.title }),
          { destructive: false, confirmLabel: t("contracts.appendix.restore") },
        );
        if (!confirmed) return;
        await adminApi.restoreContractAppendix(contract.id, vo.id);
        toast({ title: t("contracts.appendix.restored") });
      }
      await refresh();
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setPendingActionId(null);
    }
  };

  const openReject = (vo: ContractAppendixResponse) => {
    setRejectingVo(vo);
    setRejectNote("");
  };

  const confirmReject = async () => {
    if (!rejectingVo) return;
    if (!rejectNote.trim()) {
      toast({ variant: "destructive", title: t("contracts.appendix.rejectReasonRequired") });
      return;
    }
    setPendingActionId(rejectingVo.id);
    try {
      await adminApi.rejectContractAppendix(contract.id, rejectingVo.id, rejectNote.trim());
      setRejectingVo(null);
      setRejectNote("");
      await refresh();
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setPendingActionId(null);
    }
  };

  return (
    <div className="space-y-4">
      <div className="erp-surface rounded-xl border border-info/35 bg-info-soft/80 p-4 text-sm text-info-strong">
        <div className="flex items-start gap-2">
          <FileText className="mt-0.5 h-4 w-4 shrink-0" />
          <div>
            <p className="font-semibold">{t("contracts.appendix.guide.title")}</p>
            <p className="mt-1 text-info-strong">{t("contracts.appendix.guide.purpose")}</p>
            <p className="mt-1 text-info-strong">{t("contracts.appendix.guide.workflow")}</p>
            <p className="mt-1 text-info-strong">{t("contracts.appendix.guide.impact")}</p>
            <p className="mt-1 text-info-strong">{t("contracts.appendix.guide.archive")}</p>
          </div>
        </div>
      </div>
      <div className="flex flex-wrap items-center justify-between gap-2">
        {archivableIds.length > 0 ? (
          <label className="inline-flex items-center gap-2 text-xs text-muted-foreground">
            <Checkbox
              checked={
                bulk.allVisibleSelected ? true : bulk.someVisibleSelected ? "indeterminate" : false
              }
              onCheckedChange={(v) => bulk.toggleAllVisible(v === true)}
              aria-label={t("common.selectAll")}
            />
            {t("common.selectAll")}
          </label>
        ) : (
          <span />
        )}
        {canManage ? (
          <Button size="sm" variant="outline" onClick={openCreate}>
            <Plus className="mr-1 h-4 w-4" />
            {t("contracts.appendix.new")}
          </Button>
        ) : null}
      </div>

      <BulkActionBar
        selectedCount={selectedRows.length}
        bulkDeleting={archiving}
        onClear={bulk.clearSelection}
        onBulkDelete={() => openArchive(selectedRows)}
        actionLabel={t("contracts.appendix.archiveSelected")}
        actionIcon={<Archive className="mr-1.5 h-3.5 w-3.5" />}
      />

      {rows.length === 0 ? (
        <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
          {t("contracts.appendix.empty")}
        </div>
      ) : (
        <div className="space-y-3">
          {rows.map((vo) => {
            const editable = canManage && (vo.status === "Draft" || vo.status === "Rejected");
            const canSubmit = canManage && vo.status === "Draft";
            const canReview = canDecide && vo.status === "Submitted";
            // The sender never decides their own appendix.
            const ownSubmission = vo.submittedByUserId === currentUserId;
            const archived = vo.status === "Archived";
            const canArchiveRow = archivableIds.includes(vo.id);
            const deadline = vo.restoreUntil ? toDate(vo.restoreUntil) : null;
            const canRestoreRow =
              archived && canRestore && (canDecide || !needsApprover(vo.archivedFromStatus));
            const expired = deadline === null || deadline.getTime() <= Date.now();
            return (
              <div
                key={vo.id}
                id={`contract-appendix-${vo.id}`}
                tabIndex={-1}
                className={cn(
                  "erp-surface rounded-xl border border-border p-4",
                  archived ? "bg-muted" : "erp-surface-interactive bg-card",
                )}
              >
                <div className="flex flex-wrap items-start justify-between gap-2">
                  <div className="flex min-w-0 gap-3">
                    {canArchiveRow ? (
                      <div className="pt-1" onClick={(e) => e.stopPropagation()}>
                        <Checkbox
                          checked={bulk.selectedIds.has(vo.id)}
                          onCheckedChange={(v) => bulk.toggleOne(vo.id, v === true)}
                          aria-label={`${t("common.selectItem")} · VO#${vo.voNumber}`}
                        />
                      </div>
                    ) : null}
                    <div className="min-w-0">
                      <div className="flex flex-wrap items-center gap-2">
                        <span className="rounded-md border border-border bg-workspace px-2 py-0.5 font-mono text-xs font-semibold text-foreground">
                          {t("contracts.appendix.number")} #{vo.voNumber}
                        </span>
                        <span className="truncate text-base font-semibold text-foreground">
                          {vo.title}
                        </span>
                        <Badge className={cn("border", VO_STATUS_STYLES[vo.status])}>
                          {t(`contracts.appendix.status.${vo.status}`)}
                        </Badge>
                      </div>
                      <p className="mt-1.5 whitespace-pre-wrap text-sm text-muted-foreground">
                        {vo.reason}
                      </p>
                      <div className="mt-2.5 flex flex-wrap items-center gap-x-4 gap-y-1.5 text-xs text-muted-foreground">
                        <span
                          className={cn(
                            "rounded-md border px-2 py-0.5 font-mono font-semibold tabular-nums",
                            vo.valueDelta > 0
                              ? "border-success/30 bg-success-soft text-success-strong"
                              : "border-danger/30 bg-danger-soft text-danger-strong",
                          )}
                        >
                          {vo.valueDelta > 0 ? "+" : ""}
                          {formatMoney(vo.valueDelta, contract.currency)} (
                          {t(
                            vo.valueDelta > 0
                              ? "contracts.appendix.deltaPositive"
                              : "contracts.appendix.deltaNegative",
                          )}
                          )
                        </span>
                        {vo.submittedByName ? (
                          <span className="inline-flex items-center gap-1.5">
                            <span>{t("contracts.appendix.submittedBy")}:</span>
                            <PersonChip name={vo.submittedByName} size="xs" />
                            <span className="font-mono tabular-nums">
                              • {formatInstantDate(vo.submittedAt)}
                            </span>
                          </span>
                        ) : null}
                        {vo.decidedByName ? (
                          <span className="inline-flex items-center gap-1.5">
                            <span>{t("contracts.appendix.decidedBy")}:</span>
                            <PersonChip name={vo.decidedByName} size="xs" />
                            <span className="font-mono tabular-nums">
                              • {formatInstantDate(vo.decidedAt)}
                            </span>
                          </span>
                        ) : null}
                      </div>
                      {vo.decisionNote ? (
                        <p className="mt-1 text-xs italic text-muted-foreground">
                          {t("contracts.appendix.decisionNote")}: {vo.decisionNote}
                        </p>
                      ) : null}
                      {archived && (
                        <div className="mt-2 space-y-1 break-words text-sm text-muted-foreground">
                          <p>
                            {t("siteDiary.archiveReasonValue", { reason: vo.archiveReason ?? "" })}
                          </p>
                          <p>
                            {t("siteDiary.restoreUntil", { date: formatDateTime(vo.restoreUntil) })}
                          </p>
                          {canRestoreRow && expired && (
                            <p>{t("contracts.appendix.error.restoreExpired")}</p>
                          )}
                        </div>
                      )}
                      {appendixFiles(vo).length > 0 ? (
                        <ul className="mt-2 space-y-1">
                          {appendixFiles(vo).map((file) => (
                            <li key={file.filePath} className="flex flex-wrap items-center gap-2">
                              <AdminFilePreview
                                url={file.filePath}
                                fileName={file.originalFileName}
                                showLabel
                                label={file.originalFileName ?? t("common.previewFile")}
                                variant="ghost"
                                fetchFile={async () =>
                                  (
                                    await adminApi.getContractAppendixContent(
                                      contract.id,
                                      file.filePath,
                                    )
                                  ).data
                                }
                              />
                              <OwnedFileDriveActions
                                projectId={contract.operationalProjectId}
                                entityType="ContractAppendix"
                                recordId={vo.id}
                                path={file.filePath}
                                fileName={file.originalFileName}
                              />
                            </li>
                          ))}
                        </ul>
                      ) : null}
                    </div>
                  </div>
                  <div className="flex flex-wrap gap-2">
                    {editable ? (
                      <Button size="sm" variant="outline" onClick={() => openEdit(vo)}>
                        <Pencil className="mr-1 h-3 w-3" />
                        {t("common.edit")}
                      </Button>
                    ) : null}
                    {canSubmit ? (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={pendingActionId === vo.id}
                        onClick={() => runAction(vo, "submit")}
                      >
                        {pendingActionId === vo.id ? (
                          <Loader2 className="mr-1 h-3 w-3 animate-spin" />
                        ) : (
                          <Send className="mr-1 h-3 w-3" />
                        )}
                        {t("contracts.appendix.submit")}
                      </Button>
                    ) : null}
                    {canReview ? (
                      <>
                        <Button
                          size="sm"
                          disabled={ownSubmission || pendingActionId === vo.id}
                          onClick={() => runAction(vo, "approve")}
                          className="bg-success-strong hover:bg-success-strong/90"
                        >
                          <ShieldCheck className="mr-1 h-3 w-3" />
                          {t("contracts.appendix.approve")}
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          disabled={ownSubmission || pendingActionId === vo.id}
                          onClick={() => openReject(vo)}
                          className="border-destructive/20 text-destructive hover:bg-destructive/10"
                        >
                          <ShieldX className="mr-1 h-3 w-3" />
                          {t("contracts.appendix.reject")}
                        </Button>
                        {ownSubmission && <BlockedNote reason="ownRecord" />}
                      </>
                    ) : null}
                    {canArchiveRow && (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={archiving || pendingActionId === vo.id}
                        onClick={() => openArchive([vo])}
                      >
                        <Archive className="mr-1 h-4 w-4" />
                        {t("contracts.appendix.archive")}
                      </Button>
                    )}
                    {canRestoreRow && !expired && (
                      <Button
                        size="sm"
                        variant="outline"
                        disabled={pendingActionId === vo.id}
                        onClick={() => void runAction(vo, "restore")}
                      >
                        <RotateCcw className="mr-1 h-4 w-4" />
                        {t("contracts.appendix.restore")}
                      </Button>
                    )}
                    {archived && canPurge && (
                      <ConstructionDeletionControl
                        label={t("deletionImpact.confirm")}
                        disabled={pendingActionId === vo.id}
                        getImpact={() =>
                          adminApi.getContractAppendixDeletionImpact(contract.id, vo.id)
                        }
                        deleteRecord={(request) =>
                          adminApi.purgeContractAppendix(contract.id, vo.id, request)
                        }
                        onDeleted={() => void refresh()}
                      />
                    )}
                  </div>
                </div>
              </div>
            );
          })}
        </div>
      )}

      <Dialog
        open={archiveTargets.length > 0}
        onOpenChange={(open) => !open && !archiving && setArchiveTargets([])}
      >
        <DialogContent className="w-[95vw] max-w-lg">
          <DialogHeader>
            <DialogTitle>{t("contracts.appendix.archive")}</DialogTitle>
            <DialogDescription>
              {archiveTargets.length === 1
                ? t("contracts.appendix.confirmArchive", { title: archiveTargets[0].title })
                : t("contracts.appendix.confirmBulkArchive", { count: archiveTargets.length })}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-2">
            <Label htmlFor="appendix-archive-reason">{t("siteDiary.archiveReason")}</Label>
            <Textarea
              id="appendix-archive-reason"
              aria-describedby="appendix-archive-reason-help"
              value={archiveReason}
              disabled={archiving}
              maxLength={500}
              required
              onChange={(event) => setArchiveReason(event.target.value)}
            />
            <p id="appendix-archive-reason-help" className="text-sm text-muted-foreground">
              {t("siteDiary.error.archiveReasonInvalid")}
            </p>
            {archiveErrors.length > 0 && (
              <ul
                role="alert"
                className="max-h-40 space-y-1 overflow-y-auto text-sm text-destructive"
              >
                {archiveErrors.map((message) => (
                  <li key={message}>{message}</li>
                ))}
              </ul>
            )}
          </div>
          <DialogFooter>
            <Button variant="outline" disabled={archiving} onClick={() => setArchiveTargets([])}>
              {t("common.cancel")}
            </Button>
            <Button disabled={!reasonIsValid || archiving} onClick={() => void confirmArchive()}>
              {archiving && <Loader2 className="mr-1 h-4 w-4 animate-spin" />}
              {t("contracts.appendix.archive")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog open={draft !== null} onOpenChange={(open) => (!open ? setDraft(null) : null)}>
        <DialogContent className="w-[95vw] max-w-lg">
          <DialogHeader>
            <DialogTitle>{draft?.id ? t("common.edit") : t("contracts.appendix.new")}</DialogTitle>
            <DialogDescription>{t("contracts.appendix.mustBeNonZero")}</DialogDescription>
          </DialogHeader>
          {draft ? (
            <div className="space-y-3">
              <FieldScope>
                <Label>{t("contracts.appendix.title")} *</Label>
                <Input
                  value={draft.title}
                  onChange={(e) => setDraft({ ...draft, title: e.target.value })}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("contracts.appendix.reason")} *</Label>
                <Textarea
                  rows={3}
                  value={draft.reason}
                  onChange={(e) => setDraft({ ...draft, reason: e.target.value })}
                />
              </FieldScope>
              <FieldScope>
                <Label>
                  {t("contracts.appendix.valueDelta")} ({contract.currency}) *
                </Label>
                <MoneyInput
                  allowNegative
                  value={Number(draft.valueDelta) || 0}
                  onChange={(value) =>
                    setDraft({ ...draft, valueDelta: value ? String(value) : "" })
                  }
                  placeholder={formatNumber(45_000_000)}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("contracts.appendix.file")}</Label>
                <MultiFilePicker
                  files={draft.pendingFiles}
                  onChange={(pendingFiles) =>
                    setDraft((current) => (current ? { ...current, pendingFiles } : current))
                  }
                  accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                  maxSizeMb={uploadLimitMb}
                  disabled={saving}
                  testId="contract-appendix-files"
                />
              </FieldScope>
              {draft.files.length > 0 ? (
                <ul className="space-y-1.5">
                  {draft.files.map((file, index) => (
                    <li
                      key={file.filePath}
                      className="flex items-center gap-2 rounded-md border bg-background px-2.5 py-1.5 text-sm"
                    >
                      <FileText className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
                      <span className="min-w-0 flex-1 break-all">
                        {file.originalFileName ?? file.filePath}
                      </span>
                      <span className="shrink-0 text-xs tabular-nums text-muted-foreground">
                        {formatBytes(file.fileSize)}
                      </span>
                      <button
                        type="button"
                        disabled={saving}
                        onClick={() =>
                          setDraft((current) =>
                            current
                              ? {
                                  ...current,
                                  files: current.files.filter((_, i) => i !== index),
                                }
                              : current,
                          )
                        }
                        aria-label={`${t("common.filePicker.remove")}: ${file.originalFileName ?? file.filePath}`}
                        className="flex h-8 w-8 shrink-0 items-center justify-center rounded text-muted-foreground transition-colors hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:opacity-50"
                      >
                        <X className="h-4 w-4" />
                      </button>
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
          ) : null}
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={() => setDraft(null)}>
              {t("common.cancel")}
            </Button>
            <Button onClick={submitDraft} disabled={saving}>
              {saving ? (
                <Loader2 className="mr-1 h-4 w-4 animate-spin" />
              ) : (
                <Save className="mr-1 h-4 w-4" />
              )}
              {t("common.save")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>

      <Dialog
        open={rejectingVo !== null}
        onOpenChange={(open) => (!open ? setRejectingVo(null) : null)}
      >
        <DialogContent className="w-[95vw] max-w-md">
          <DialogHeader>
            <DialogTitle>{t("contracts.appendix.reject")}</DialogTitle>
            <DialogDescription>{t("contracts.appendix.rejectReasonRequired")}</DialogDescription>
          </DialogHeader>
          <Textarea
            aria-label={t("contracts.appendix.reason")}
            rows={3}
            value={rejectNote}
            onChange={(e) => setRejectNote(e.target.value)}
            placeholder={t("contracts.appendix.rejectReasonRequired")}
          />
          <DialogFooter className="flex-col-reverse gap-2 sm:flex-row">
            <Button variant="outline" onClick={() => setRejectingVo(null)}>
              {t("common.cancel")}
            </Button>
            <Button
              onClick={confirmReject}
              className="bg-destructive hover:bg-destructive"
              disabled={pendingActionId !== null}
            >
              {t("contracts.appendix.reject")}
            </Button>
          </DialogFooter>
        </DialogContent>
      </Dialog>
    </div>
  );
};
