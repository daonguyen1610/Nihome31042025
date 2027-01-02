import { useUiError } from "@/hooks/useUiError";
import { useUploadLimit } from "@/hooks/useUploadLimit";
import { getUiError } from "@/lib/apiError";
import { randomId } from "@/lib/randomId";
import { useConfirm } from "@/components/ui/confirmation";
import { FieldScope } from "@/components/ui/field-scope";
import { MultiFilePicker } from "@/components/ui/multi-file-picker";
import { useMemo, useState } from "react";
import { Loader2, Trash2, Upload } from "lucide-react";
import { Link } from "react-router-dom";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import {
  adminApi,
  type ContractAppendixResponse,
  type ContractAttachmentKind,
  type ContractAttachmentResponse,
  type ContractResponse,
} from "@/services/adminApi";
import { formatBytes, formatInstantDate } from "./contractDetailShared";

export interface DocumentsTabProps {
  contract: ContractResponse;
  rows: ContractAttachmentResponse[];
  appendices: ContractAppendixResponse[];
  appendixUrl: (id: number) => string;
  canManage: boolean;
  canUpload?: boolean;
  error: string | null;
  uploadKind: ContractAttachmentKind;
  onUploadKindChange: (kind: ContractAttachmentKind) => void;
  refresh: () => Promise<void>;
}

interface AttachmentUpload {
  id: string;
  file: File;
  kind: ContractAttachmentKind;
  label: string;
}

export const DocumentsTab = ({
  contract,
  rows,
  appendices,
  appendixUrl,
  canManage,
  canUpload = canManage,
  error,
  uploadKind,
  onUploadKindChange,
  refresh,
}: DocumentsTabProps) => {
  const uiError = useUiError();
  const confirmAction = useConfirm();
  const { t } = useI18n();
  // The per-file limit from Settings, so the picker refuses what the server would.
  const uploadLimitMb = useUploadLimit("contracts");
  const { toast } = useToast();
  const [label, setLabel] = useState("");
  const [uploading, setUploading] = useState(false);
  const [deletingId, setDeletingId] = useState<number | null>(null);
  const [pendingFiles, setPendingFiles] = useState<File[]>([]);
  const [uploadResults, setUploadResults] = useState<
    (AttachmentUpload & { error: string | null })[]
  >([]);

  const visibleIds = useMemo(() => rows.map((a) => a.id), [rows]);
  const bulk = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => adminApi.deleteContractAttachment(contract.id, id),
    onAfter: () => refresh(),
  });

  const upload = async (files: AttachmentUpload[]) => {
    if (files.length === 0 || uploading) return;

    setUploading(true);
    const results: typeof uploadResults = [];
    for (const entry of files) {
      try {
        await adminApi.uploadContractAttachment(
          contract.id,
          entry.file,
          entry.kind,
          entry.label || undefined,
        );
        results.push({ ...entry, error: null });
      } catch (err) {
        results.push({ ...entry, error: uiError(err) });
      }
    }
    const attempted = new Set(results.map((entry) => entry.id));
    setUploadResults((current) => [
      ...current.filter((entry) => entry.error && !attempted.has(entry.id)),
      ...results,
    ]);

    try {
      if (results.some((entry) => entry.error === null)) await refresh();
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setUploading(false);
    }
  };

  const handleDelete = async (id: number) => {
    if (!(await confirmAction(t("contracts.documents.confirmDelete")))) return;
    setDeletingId(id);
    try {
      await adminApi.deleteContractAttachment(contract.id, id);
      await refresh();
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setDeletingId(null);
    }
  };

  return (
    <div className="space-y-4">
      {canUpload ? (
        <div className="erp-surface rounded-xl border border-border bg-card p-5">
          <div className="grid gap-3 md:grid-cols-3">
            <FieldScope>
              <Label>{t("contracts.documents.typeLabel")}</Label>
              <Select
                value={uploadKind}
                onValueChange={(v) => onUploadKindChange(v as ContractAttachmentKind)}
                disabled={uploading}
              >
                <SelectTrigger>
                  <SelectValue />
                </SelectTrigger>
                <SelectContent>
                  <SelectItem value="SignedScan">
                    {t("contracts.documents.kind.SignedScan")}
                  </SelectItem>
                  <SelectItem value="Supporting">
                    {t("contracts.documents.kind.Supporting")}
                  </SelectItem>
                  <SelectItem value="SettlementMinutes">
                    {t("contracts.documents.kind.SettlementMinutes")}
                  </SelectItem>
                  <SelectItem value="LiquidationMinutes">
                    {t("contracts.documents.kind.LiquidationMinutes")}
                  </SelectItem>
                </SelectContent>
              </Select>
            </FieldScope>
            <FieldScope>
              <Label>{t("contracts.documents.label")}</Label>
              <Input
                value={label}
                onChange={(e) => setLabel(e.target.value)}
                disabled={uploading}
              />
            </FieldScope>
            <div className="space-y-2 sm:col-span-2">
              <MultiFilePicker
                files={pendingFiles}
                onChange={setPendingFiles}
                accept=".pdf,.doc,.docx,.xls,.xlsx,.png,.jpg,.jpeg"
                maxSizeMb={uploadLimitMb}
                disabled={uploading}
                testId="contract-attachment-files"
              />
              <Button
                className="w-full sm:w-auto"
                disabled={uploading || pendingFiles.length === 0}
                onClick={() => {
                  void upload(
                    pendingFiles.map((file) => ({
                      id: randomId(),
                      file,
                      kind: uploadKind,
                      label: label.trim(),
                    })),
                  );
                  setPendingFiles([]);
                  setLabel("");
                }}
              >
                {uploading ? (
                  <Loader2 className="mr-1 h-4 w-4 animate-spin" />
                ) : (
                  <Upload className="mr-1 h-4 w-4" />
                )}
                {t("contracts.documents.upload")}
              </Button>
            </div>
          </div>
          {uploadResults.length > 0 && (
            <ul
              className="mt-3 space-y-2 text-sm"
              aria-live="polite"
              data-testid="contract-attachment-upload-results"
            >
              {uploadResults.map((result) => (
                <li key={result.id} className="flex flex-wrap items-center gap-x-2">
                  <span className="break-all font-medium">{result.file.name}</span>
                  {result.error ? (
                    <>
                      <span className="text-destructive">{result.error}</span>
                      <Button
                        type="button"
                        variant="outline"
                        size="sm"
                        disabled={uploading}
                        onClick={() => void upload([result])}
                      >
                        {t("common.retry")}
                      </Button>
                    </>
                  ) : (
                    <span className="text-muted-foreground">
                      {t("contracts.documents.uploaded")}
                    </span>
                  )}
                </li>
              ))}
            </ul>
          )}
        </div>
      ) : null}

      {appendices.length > 0 && (
        <section className="erp-surface space-y-2 rounded-xl border border-border bg-card p-4">
          <h3 className="text-sm font-semibold">{t("contracts.documents.linkedAppendices")}</h3>
          <ul className="space-y-2">
            {appendices.map((appendix) => (
              <li key={appendix.id} className="flex flex-wrap items-center gap-2 text-sm">
                <Link
                  className="min-w-0 break-words text-primary underline"
                  to={appendixUrl(appendix.id)}
                >
                  #{appendix.voNumber} · {appendix.title}
                </Link>
                <Badge variant="outline">{t(`contracts.appendix.status.${appendix.status}`)}</Badge>
              </li>
            ))}
          </ul>
        </section>
      )}

      {error ? (
        <div className="flex flex-col items-center gap-3 rounded-lg border border-destructive/40 p-6 text-center text-sm text-destructive">
          <p>{error}</p>
          <Button type="button" variant="outline" size="sm" onClick={() => void refresh()}>
            {t("common.retry")}
          </Button>
        </div>
      ) : rows.length === 0 ? (
        <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
          {t("contracts.documents.empty")}
        </div>
      ) : (
        <>
          {canManage ? (
            <div className="flex items-center gap-3">
              <label className="inline-flex items-center gap-2 text-xs text-muted-foreground">
                <Checkbox
                  checked={
                    bulk.allVisibleSelected
                      ? true
                      : bulk.someVisibleSelected
                        ? "indeterminate"
                        : false
                  }
                  onCheckedChange={(v) => bulk.toggleAllVisible(v === true)}
                  aria-label={t("common.selectAll")}
                />
                {t("common.selectAll")}
              </label>
            </div>
          ) : null}
          {canManage ? (
            <BulkActionBar
              selectedCount={bulk.selectedIds.size}
              bulkDeleting={bulk.bulkDeleting}
              onClear={bulk.clearSelection}
              onBulkDelete={bulk.handleBulkDelete}
            />
          ) : null}
          <div className="space-y-2.5" data-testid="contract-attachment-saved-files">
            {rows.map((att) => (
              <div
                key={att.id}
                className="erp-surface erp-surface-interactive flex flex-wrap items-center justify-between gap-2 rounded-xl border border-border bg-card p-3.5"
              >
                <div className="flex min-w-0 gap-3">
                  {canManage ? (
                    <div className="pt-1" onClick={(e) => e.stopPropagation()}>
                      <Checkbox
                        checked={bulk.selectedIds.has(att.id)}
                        onCheckedChange={(v) => bulk.toggleOne(att.id, v === true)}
                        aria-label={`${t("common.selectItem")} · ${att.originalFileName}`}
                      />
                    </div>
                  ) : null}
                  <div className="min-w-0">
                    <div className="flex flex-wrap items-center gap-2">
                      <Badge variant="outline">{t(`contracts.documents.kind.${att.kind}`)}</Badge>
                      <span className="truncate font-mono text-xs font-medium text-foreground">
                        {att.originalFileName}
                      </span>
                    </div>
                    <div className="mt-1.5 flex flex-wrap gap-x-3 text-xs text-muted-foreground">
                      <span className="font-mono tabular-nums">{formatBytes(att.fileSize)}</span>
                      <span className="font-mono tabular-nums">
                        {formatInstantDate(att.createdAt)}
                      </span>
                      {att.uploadedByName ? (
                        <span>
                          {t("contracts.documents.uploadedBy")}: {att.uploadedByName}
                        </span>
                      ) : null}
                      {att.label ? <span>“{att.label}”</span> : null}
                    </div>
                  </div>
                </div>
                <div className="flex flex-wrap gap-2">
                  <AdminFilePreview
                    url={att.filePath}
                    fileName={att.originalFileName}
                    contentType={att.contentType}
                    showLabel
                    fetchFile={async () =>
                      (await adminApi.getContractAttachmentContent(contract.id, att.id)).data
                    }
                  />
                  <OwnedFileDriveActions
                    projectId={contract.operationalProjectId}
                    entityType="ContractAttachment"
                    recordId={att.id}
                    path={att.filePath}
                    fileName={att.originalFileName}
                  />
                  {canManage ? (
                    <Button
                      size="sm"
                      variant="ghost"
                      disabled={deletingId === att.id}
                      onClick={() => handleDelete(att.id)}
                      className="text-destructive hover:bg-destructive/10"
                      aria-label={`${t("common.delete")} · ${att.originalFileName}`}
                    >
                      {deletingId === att.id ? (
                        <Loader2 className="h-3 w-3 animate-spin" />
                      ) : (
                        <Trash2 className="h-3 w-3" />
                      )}
                    </Button>
                  ) : null}
                </div>
              </div>
            ))}
          </div>
        </>
      )}
    </div>
  );
};
