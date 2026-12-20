import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  AlertTriangle,
  Camera,
  CheckCircle2,
  Cloud,
  Download,
  ExternalLink,
  File,
  FileText,
  Image as ImageIcon,
  Loader2,
  LocateFixed,
  MapPin,
  RefreshCw,
  RotateCcw,
  Trash2,
  Upload,
  X,
  XCircle,
} from "lucide-react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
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
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type SurveyChecklistResultResponse,
  type SurveyChecklistStatus,
  type SurveyDriveConnectionStatusResponse,
  type SurveyMediaResponse,
  type SurveyMediaSyncStatus,
  type SurveyResponse,
  type SurveySyncLogResponse,
} from "@/services/adminApi";
import { formatDateTime, numberFormatter } from "@/lib/displaySettings";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

const MAX_FILE_SIZE = 100 * 1024 * 1024;
const ALLOWED_EXTENSIONS = new Set([
  "jpg",
  "jpeg",
  "png",
  "heic",
  "mp4",
  "mov",
  "pdf",
  "doc",
  "docx",
  "xls",
  "xlsx",
  "dwg",
  "rvt",
]);
const ACTIVE_SYNC_STATUSES = new Set<SurveyMediaSyncStatus>(["Pending", "Processing"]);

const SYNC_BADGE: Record<SurveyMediaSyncStatus, string> = {
  Pending: "border-border bg-muted/30 text-foreground",
  Processing: "border-warning/40 bg-warning-soft text-warning-strong",
  Synced: "border-success/30 bg-success-soft text-success-strong",
  Failed: "border-destructive/20 bg-destructive/10 text-destructive",
};

const CHECKLIST_BADGE: Record<SurveyChecklistStatus, string> = {
  Ok: "border-success/30 bg-success-soft text-success-strong",
  NeedsAttention: "border-warning/40 bg-warning-soft text-warning-strong",
  Failed: "border-destructive/20 bg-destructive/10 text-destructive",
};

const CONNECTION_BADGE: Record<SurveyDriveConnectionStatusResponse["status"], string> = {
  Connected: "border-success/30 bg-success-soft text-success-strong",
  ReadOnly: "border-warning/40 bg-warning-soft text-warning-strong",
  InvalidRoot: "border-destructive/20 bg-destructive/10 text-destructive",
  ReconnectRequired: "border-destructive/20 bg-destructive/10 text-destructive",
  Unavailable: "border-destructive/20 bg-destructive/10 text-destructive",
};

type Props = {
  survey: SurveyResponse;
  canManage: boolean;
  onRefresh: () => Promise<void>;
  formatDateTime: (value?: string | null) => string;
  targetMediaId?: number | null;
};

type UploadDraft = {
  files: File[];
  note: string;
  latitude: string;
  longitude: string;
};

const emptyUpload = (): UploadDraft => ({ files: [], note: "", latitude: "", longitude: "" });

const extensionOf = (fileName: string) => fileName.split(".").pop()?.toLowerCase() ?? "";

function MediaIcon({ media }: { media: SurveyMediaResponse }) {
  if (media.contentType.startsWith("image/")) return <ImageIcon className="h-6 w-6" />;
  if (media.contentType.startsWith("video/")) return <Camera className="h-6 w-6" />;
  if (media.contentType === "application/pdf") return <FileText className="h-6 w-6" />;
  return <File className="h-6 w-6" />;
}

function SurveyMediaThumbnail({
  surveyId,
  media,
}: {
  surveyId: number;
  media: SurveyMediaResponse;
}) {
  const [url, setUrl] = useState<string | null>(null);
  const [failed, setFailed] = useState(false);

  useEffect(() => {
    if (!media.contentType.startsWith("image/")) return;
    let active = true;
    let objectUrl: string | null = null;
    void adminApi
      .getSurveyMediaContent(surveyId, media.id)
      .then((response) => {
        if (!active) return;
        objectUrl = URL.createObjectURL(response.data);
        setUrl(objectUrl);
      })
      .catch(() => {
        if (active) setFailed(true);
      });
    return () => {
      active = false;
      if (objectUrl) URL.revokeObjectURL(objectUrl);
    };
  }, [media.contentType, media.id, surveyId]);

  if (!url || failed) {
    return <MediaIcon media={media} />;
  }
  return (
    <img
      loading="lazy"
      decoding="async"
      src={url}
      alt={media.originalFileName}
      className="h-full w-full object-cover"
      onError={() => setFailed(true)}
    />
  );
}

export default function SurveyMediaPanel({
  survey,
  canManage,
  onRefresh,
  formatDateTime,
  targetMediaId,
}: Props) {
  const uiError = useUiError();
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const fileInputRef = useRef<HTMLInputElement>(null);
  const cameraInputRef = useRef<HTMLInputElement>(null);
  const [upload, setUpload] = useState<UploadDraft>(emptyUpload);
  const [uploading, setUploading] = useState(false);
  const [locating, setLocating] = useState(false);
  const [deleting, setDeleting] = useState<SurveyMediaResponse | null>(null);
  const [busyMediaId, setBusyMediaId] = useState<number | null>(null);
  const [syncLog, setSyncLog] = useState<SurveySyncLogResponse[]>([]);
  const [syncLogLoading, setSyncLogLoading] = useState(false);
  const [driveConnection, setDriveConnection] =
    useState<SurveyDriveConnectionStatusResponse | null>(null);
  const [driveConnectionLoading, setDriveConnectionLoading] = useState(false);
  const [checklistSavingId, setChecklistSavingId] = useState<number | null>(null);
  const [checklistDrafts, setChecklistDrafts] = useState<
    Record<number, SurveyChecklistResultResponse>
  >({});
  const [exporting, setExporting] = useState(false);
  const [highlightedMediaId, setHighlightedMediaId] = useState<number | null>(null);

  const hasActiveSync = survey.media.some((media) => ACTIVE_SYNC_STATUSES.has(media.syncStatus));

  const checkDriveConnection = useCallback(async () => {
    setDriveConnectionLoading(true);
    try {
      setDriveConnection((await adminApi.getSurveyDriveConnection()).data);
    } catch (error) {
      setDriveConnection({
        status: "Unavailable",
        syncMode: "PushOnly",
        error: uiError(error),
      });
    } finally {
      setDriveConnectionLoading(false);
    }
  }, [uiError]);

  useEffect(() => {
    void checkDriveConnection();
  }, [checkDriveConnection]);

  useEffect(() => {
    setChecklistDrafts(Object.fromEntries(survey.checklistResults.map((item) => [item.id, item])));
  }, [survey.checklistResults]);

  useEffect(() => {
    if (!hasActiveSync) return;
    const timer = window.setInterval(() => void onRefresh(), 10_000);
    return () => window.clearInterval(timer);
  }, [hasActiveSync, onRefresh]);

  useEffect(() => {
    if (targetMediaId == null) return;
    const frame = window.requestAnimationFrame(() => {
      document.getElementById(`survey-media-${targetMediaId}`)?.scrollIntoView({
        behavior: "smooth",
        block: "center",
      });
      setHighlightedMediaId(targetMediaId);
    });
    const timer = window.setTimeout(() => setHighlightedMediaId(null), 2_500);
    return () => {
      window.cancelAnimationFrame(frame);
      window.clearTimeout(timer);
    };
  }, [targetMediaId]);

  const totalSize = useMemo(
    () => survey.media.reduce((total, media) => total + media.size, 0),
    [survey.media],
  );
  const formatSize = (bytes: number) => {
    if (bytes < 1024 * 1024)
      return `${numberFormatter({ maximumFractionDigits: 1 }).format(bytes / 1024)} KB`;
    return `${numberFormatter({ maximumFractionDigits: 1 }).format(bytes / 1024 / 1024)} MB`;
  };

  const addFiles = (selected: File[]) => {
    if (selected.length === 0) return;
    const accepted: File[] = [];
    for (const file of selected) {
      if (!ALLOWED_EXTENSIONS.has(extensionOf(file.name))) {
        toast({
          title: t("common.error"),
          description: t("surveys.media.validation.format"),
          variant: "destructive",
        });
        continue;
      }
      if (file.size > MAX_FILE_SIZE) {
        toast({
          title: t("common.error"),
          description: t("surveys.media.validation.size"),
          variant: "destructive",
        });
        continue;
      }
      accepted.push(file);
    }
    if (accepted.length === 0) return;
    setUpload((current) => ({
      ...current,
      files: [
        ...current.files,
        ...accepted.filter(
          (file) =>
            !current.files.some(
              (existing) =>
                existing.name === file.name &&
                existing.size === file.size &&
                existing.lastModified === file.lastModified,
            ),
        ),
      ],
    }));
  };

  const requestLocation = () => {
    if (!navigator.geolocation) {
      toast({
        title: t("common.error"),
        description: t("surveys.media.locationUnavailable"),
        variant: "destructive",
      });
      return;
    }
    setLocating(true);
    navigator.geolocation.getCurrentPosition(
      ({ coords }) => {
        setUpload((current) => ({
          ...current,
          latitude: coords.latitude.toFixed(6),
          longitude: coords.longitude.toFixed(6),
        }));
        setLocating(false);
      },
      () => {
        setLocating(false);
        toast({
          title: t("common.error"),
          description: t("surveys.media.locationDenied"),
          variant: "destructive",
        });
      },
      { enableHighAccuracy: true, timeout: 10_000 },
    );
  };

  const submitUpload = async () => {
    if (upload.files.length === 0) {
      toast({
        title: t("common.error"),
        description: t("surveys.media.validation.fileRequired"),
        variant: "destructive",
      });
      return;
    }
    const latitude = upload.latitude.trim() === "" ? undefined : Number(upload.latitude);
    const longitude = upload.longitude.trim() === "" ? undefined : Number(upload.longitude);
    if (
      (latitude == null) !== (longitude == null) ||
      (latitude != null && (!Number.isFinite(latitude) || latitude < -90 || latitude > 90)) ||
      (longitude != null && (!Number.isFinite(longitude) || longitude < -180 || longitude > 180))
    ) {
      toast({
        title: t("common.error"),
        description: t("surveys.media.validation.coordinates"),
        variant: "destructive",
      });
      return;
    }

    setUploading(true);
    try {
      const failedFiles: File[] = [];
      let uploadedCount = 0;
      for (const file of upload.files) {
        try {
          await adminApi.uploadSurveyMedia(survey.id, {
            file,
            note: upload.note.trim() || undefined,
            capturedAt: new Date(file.lastModified).toISOString(),
            latitude,
            longitude,
          });
          uploadedCount += 1;
        } catch {
          failedFiles.push(file);
        }
      }
      if (failedFiles.length === 0) {
        setUpload(emptyUpload());
        if (fileInputRef.current) fileInputRef.current.value = "";
        if (cameraInputRef.current) cameraInputRef.current.value = "";
        toast({ title: t("surveys.media.uploaded") });
      } else {
        setUpload((current) => ({ ...current, files: failedFiles }));
        toast({
          title: t("common.error"),
          description: t("surveys.media.validation.uploadFailed")
            .replace("{failed}", groupNumber(failedFiles.length))
            .replace("{total}", groupNumber(upload.files.length)),
          variant: "destructive",
        });
      }
      if (uploadedCount > 0) await onRefresh();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setUploading(false);
    }
  };

  const confirmDelete = async () => {
    if (!deleting) return;
    setBusyMediaId(deleting.id);
    try {
      await adminApi.deleteSurveyMedia(survey.id, deleting.id);
      toast({ title: t("surveys.media.deleted") });
      setDeleting(null);
      await onRefresh();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusyMediaId(null);
    }
  };

  const retrySync = async (media: SurveyMediaResponse) => {
    setBusyMediaId(media.id);
    try {
      await adminApi.retrySurveyMediaSync(survey.id, media.id);
      toast({ title: t("surveys.media.retryQueued") });
      await onRefresh();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusyMediaId(null);
    }
  };

  const loadSyncLog = async () => {
    setSyncLogLoading(true);
    try {
      setSyncLog((await adminApi.getSurveySyncLog(survey.id)).data);
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setSyncLogLoading(false);
    }
  };

  const updateChecklistDraft = (id: number, update: Partial<SurveyChecklistResultResponse>) => {
    setChecklistDrafts((current) => ({ ...current, [id]: { ...current[id], ...update } }));
  };

  const saveChecklist = async (id: number) => {
    const draft = checklistDrafts[id];
    if (!draft?.status) {
      toast({
        title: t("common.error"),
        description: t("surveys.checklist.validation.status"),
        variant: "destructive",
      });
      return;
    }
    setChecklistSavingId(id);
    try {
      await adminApi.updateSurveyChecklist(survey.id, id, {
        status: draft.status,
        note: draft.note?.trim() || null,
        sortOrder: draft.sortOrder,
      });
      toast({ title: t("surveys.checklist.saved") });
      await onRefresh();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setChecklistSavingId(null);
    }
  };

  const exportPdf = async () => {
    setExporting(true);
    try {
      const blob = (await adminApi.exportSurveyPdf(survey.id, lang)).data;
      const url = URL.createObjectURL(blob);
      const link = document.createElement("a");
      link.href = url;
      link.download = `survey-${survey.code}.pdf`;
      link.click();
      URL.revokeObjectURL(url);
      toast({ title: t("surveys.media.pdfExported") });
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setExporting(false);
    }
  };

  return (
    <div className="space-y-4" data-testid="survey-media-panel">
      <section className="rounded-lg border border-border bg-card p-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-semibold text-foreground">{t("surveys.media.title")}</h2>
            <p className="mt-1 text-xs text-muted-foreground">
              {groupNumber(survey.media.length)} · {formatSize(totalSize)} / 2 GB
            </p>
          </div>
          <div className="flex flex-wrap gap-2">
            {survey.driveFolderLink ? (
              <Button asChild size="sm" variant="outline">
                <a href={survey.driveFolderLink} target="_blank" rel="noreferrer noopener">
                  <Cloud className="mr-1.5 h-4 w-4" />
                  {t("surveys.media.openDrive")}
                </a>
              </Button>
            ) : null}
            <Button
              size="sm"
              variant="outline"
              onClick={() => void exportPdf()}
              disabled={exporting}
            >
              {exporting ? (
                <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
              ) : (
                <Download className="mr-1.5 h-4 w-4" />
              )}
              {t("surveys.media.exportPdf")}
            </Button>
          </div>
        </div>

        <div
          className="mt-4 rounded-lg border border-border bg-muted/70 p-3"
          data-testid="survey-drive-connection"
        >
          <div className="flex flex-wrap items-start justify-between gap-3">
            <div className="min-w-0">
              <div className="flex flex-wrap items-center gap-2">
                <p className="text-sm font-medium text-foreground">
                  {t("surveys.driveConnection.title")}
                </p>
                {driveConnection ? (
                  <Badge variant="outline" className={CONNECTION_BADGE[driveConnection.status]}>
                    {driveConnection.status === "Connected" ? (
                      <Cloud className="mr-1 h-3.5 w-3.5" />
                    ) : (
                      <AlertTriangle className="mr-1 h-3.5 w-3.5" />
                    )}
                    {t(`surveys.driveConnection.status.${driveConnection.status}`)}
                  </Badge>
                ) : null}
                <Badge variant="outline">{t("surveys.driveConnection.pushOnly")}</Badge>
              </div>
              <p className="mt-1 text-xs text-muted-foreground">
                {driveConnection
                  ? t(`surveys.driveConnection.description.${driveConnection.status}`)
                  : t("surveys.driveConnection.checking")}
              </p>
              {driveConnection?.accountEmail ? (
                <p className="mt-1 break-all text-xs text-muted-foreground">
                  {t("surveys.driveConnection.authenticatedAccount")}:{" "}
                  {driveConnection.accountEmail}
                </p>
              ) : null}
              {driveConnection?.storageType ? (
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("surveys.driveConnection.storageType")}:{" "}
                  {t(`surveys.driveConnection.storage.${driveConnection.storageType}`)}
                </p>
              ) : null}
              {driveConnection?.rootFolderName ? (
                <p className="mt-1 text-xs text-muted-foreground">
                  {t("surveys.driveConnection.folder")}: {driveConnection.rootFolderName}
                </p>
              ) : null}
              {driveConnection?.error ? (
                <p className="mt-2 rounded bg-destructive/10 p-2 text-xs text-destructive">
                  {driveConnection.error}
                </p>
              ) : null}
            </div>
            <div className="flex flex-wrap gap-2">
              {driveConnection?.rootFolderLink ? (
                <Button asChild size="sm" variant="outline">
                  <a
                    href={driveConnection.rootFolderLink}
                    target="_blank"
                    rel="noreferrer noopener"
                  >
                    <ExternalLink className="mr-1.5 h-4 w-4" />
                    {t("surveys.driveConnection.openRoot")}
                  </a>
                </Button>
              ) : null}
              <Button
                size="sm"
                variant="outline"
                onClick={() => void checkDriveConnection()}
                disabled={driveConnectionLoading}
              >
                {driveConnectionLoading ? (
                  <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                ) : (
                  <RefreshCw className="mr-1.5 h-4 w-4" />
                )}
                {t("surveys.driveConnection.check")}
              </Button>
            </div>
          </div>
        </div>

        {canManage ? (
          <div className="mt-4 rounded-lg border border-dashed border-input bg-muted/60 p-3">
            <div className="flex flex-wrap gap-2">
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => fileInputRef.current?.click()}
                data-testid="survey-media-choose-file"
              >
                <Upload className="mr-1.5 h-4 w-4" />
                {t("surveys.media.chooseFile")}
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={() => cameraInputRef.current?.click()}
                data-testid="survey-media-camera"
              >
                <Camera className="mr-1.5 h-4 w-4" />
                {t("surveys.media.takePhoto")}
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                onClick={requestLocation}
                disabled={locating}
              >
                {locating ? (
                  <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                ) : (
                  <LocateFixed className="mr-1.5 h-4 w-4" />
                )}
                {t("surveys.media.useLocation")}
              </Button>
              <input
                ref={fileInputRef}
                type="file"
                className="hidden"
                multiple
                accept=".jpg,.jpeg,.png,.heic,.mp4,.mov,.pdf,.doc,.docx,.xls,.xlsx,.dwg,.rvt"
                onChange={(event) => {
                  addFiles(Array.from(event.target.files ?? []));
                  event.target.value = "";
                }}
              />
              <input
                ref={cameraInputRef}
                type="file"
                className="hidden"
                accept="image/*"
                capture="environment"
                onChange={(event) => {
                  addFiles(Array.from(event.target.files ?? []));
                  event.target.value = "";
                }}
              />
            </div>
            {upload.files.length > 0 ? (
              <div className="mt-3 space-y-3">
                <ul className="space-y-1.5">
                  {upload.files.map((file, index) => (
                    <li
                      key={`${file.name}-${file.lastModified}-${index}`}
                      className="flex items-center gap-2 rounded-md border bg-background px-2.5 py-1.5 text-sm"
                    >
                      <File className="h-4 w-4 shrink-0 text-muted-foreground" aria-hidden />
                      <span className="min-w-0 flex-1 break-all">{file.name}</span>
                      <span className="shrink-0 text-xs tabular-nums text-muted-foreground">
                        {formatSize(file.size)}
                      </span>
                      <button
                        type="button"
                        disabled={uploading}
                        onClick={() =>
                          setUpload((current) => ({
                            ...current,
                            files: current.files.filter((_, i) => i !== index),
                          }))
                        }
                        aria-label={`${t("common.filePicker.remove")}: ${file.name}`}
                        className="flex h-8 w-8 shrink-0 items-center justify-center rounded text-muted-foreground transition-colors hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 disabled:opacity-50"
                      >
                        <X className="h-4 w-4" />
                      </button>
                    </li>
                  ))}
                </ul>
                <div className="grid gap-3 lg:grid-cols-[minmax(0,1fr)_180px_180px_auto] lg:items-end">
                  <Textarea
                    aria-label={t("a11yUi.note")}
                    value={upload.note}
                    maxLength={2000}
                    rows={2}
                    placeholder={t("surveys.media.notePlaceholder")}
                    onChange={(event) =>
                      setUpload((current) => ({ ...current, note: event.target.value }))
                    }
                  />
                  <Input
                    inputMode="decimal"
                    value={upload.latitude}
                    placeholder={t("surveys.media.latitude")}
                    aria-label={t("surveys.media.latitude")}
                    onChange={(event) =>
                      setUpload((current) => ({ ...current, latitude: event.target.value }))
                    }
                  />
                  <Input
                    inputMode="decimal"
                    value={upload.longitude}
                    placeholder={t("surveys.media.longitude")}
                    aria-label={t("surveys.media.longitude")}
                    onChange={(event) =>
                      setUpload((current) => ({ ...current, longitude: event.target.value }))
                    }
                  />
                  <Button
                    onClick={() => void submitUpload()}
                    disabled={uploading}
                    data-testid="survey-media-upload"
                  >
                    {uploading ? (
                      <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
                    ) : (
                      <Upload className="mr-1.5 h-4 w-4" />
                    )}
                    {t("surveys.media.upload")}
                  </Button>
                </div>
              </div>
            ) : (
              <p className="mt-2 text-xs text-muted-foreground">{t("surveys.media.uploadHint")}</p>
            )}
          </div>
        ) : null}

        {survey.media.length === 0 ? (
          <div className="mt-4 rounded-lg border border-dashed p-8 text-center text-sm text-muted-foreground">
            <ImageIcon className="mx-auto mb-2 h-7 w-7 text-muted-foreground" />
            {t("surveys.media.empty")}
          </div>
        ) : (
          <div className="mt-4 grid gap-3 sm:grid-cols-2 xl:grid-cols-3">
            {survey.media.map((media) => (
              <article
                key={media.id}
                id={`survey-media-${media.id}`}
                className={cn(
                  "overflow-hidden rounded-lg border border-border bg-card transition-shadow duration-300",
                  highlightedMediaId === media.id && "ring-2 ring-info ring-offset-2",
                )}
                data-testid="survey-media-card"
                data-highlighted={highlightedMediaId === media.id ? "true" : undefined}
              >
                <div className="flex h-36 items-center justify-center bg-muted text-muted-foreground">
                  <SurveyMediaThumbnail surveyId={survey.id} media={media} />
                </div>
                <div className="p-3">
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p
                        className="truncate text-sm font-medium text-foreground"
                        title={media.originalFileName}
                      >
                        {media.originalFileName}
                      </p>
                      <p className="text-xs text-muted-foreground">
                        {formatSize(media.size)} ·{" "}
                        {formatDateTime(media.capturedAt ?? media.createdAt)}
                      </p>
                    </div>
                    <Badge
                      variant="outline"
                      className={cn("shrink-0", SYNC_BADGE[media.syncStatus])}
                    >
                      {media.syncStatus === "Processing" ? (
                        <Loader2 className="mr-1 h-3 w-3 animate-spin" />
                      ) : null}
                      {t(`surveys.media.syncStatus.${media.syncStatus}`)}
                    </Badge>
                  </div>
                  {media.note ? (
                    <p className="mt-2 line-clamp-2 text-xs text-muted-foreground">{media.note}</p>
                  ) : null}
                  {media.latitude != null && media.longitude != null ? (
                    <a
                      className="mt-2 inline-flex items-center gap-1 text-xs text-info-strong hover:underline"
                      href={`https://www.openstreetmap.org/?mlat=${media.latitude}&mlon=${media.longitude}#map=18/${media.latitude}/${media.longitude}`}
                      target="_blank"
                      rel="noreferrer noopener"
                    >
                      <MapPin className="h-3 w-3" />
                      {t("surveys.media.viewMap")} <ExternalLink className="h-3 w-3" />
                    </a>
                  ) : null}
                  {media.syncError ? (
                    <p className="mt-2 rounded bg-destructive/10 p-2 text-xs text-destructive">
                      {t(media.syncError)}
                    </p>
                  ) : null}
                  <div className="mt-3 flex flex-wrap gap-1.5">
                    <AdminFilePreview
                      url={media.contentUrl}
                      fileName={media.originalFileName}
                      contentType={media.contentType}
                      fetchFile={async () =>
                        (await adminApi.getSurveyMediaContent(survey.id, media.id)).data
                      }
                      showLabel
                      size="sm"
                      label={t("surveys.media.preview")}
                    />
                    <OwnedFileDriveActions
                      projectId={survey.operationalProjectId}
                      entityType="SurveyMedia"
                      recordId={media.id}
                      fileName={media.originalFileName}
                      allowRetry={false}
                      showStatus={false}
                    />
                    {canManage &&
                    media.syncAttemptCount < media.maxSyncAttempts &&
                    ((media.syncStatus === "Pending" && media.syncAttemptCount > 0) ||
                      media.syncStatus === "Failed") ? (
                      <Button
                        size="sm"
                        variant="outline"
                        onClick={() => void retrySync(media)}
                        disabled={busyMediaId === media.id}
                      >
                        <RotateCcw className="mr-1 h-3.5 w-3.5" />
                        {t("surveys.media.retry")}
                      </Button>
                    ) : null}
                    {canManage ? (
                      <Button
                        size="sm"
                        variant="outline"
                        className="text-destructive hover:text-danger-strong"
                        onClick={() => setDeleting(media)}
                        disabled={busyMediaId === media.id}
                      >
                        <Trash2 className="mr-1 h-3.5 w-3.5" />
                        {t("surveys.media.delete")}
                      </Button>
                    ) : null}
                  </div>
                  <p className="mt-2 text-xs text-muted-foreground">
                    {t("surveys.media.attempts")}: {groupNumber(media.syncAttemptCount)}/
                    {groupNumber(media.maxSyncAttempts)}
                  </p>
                </div>
              </article>
            ))}
          </div>
        )}
      </section>

      <section
        className="rounded-lg border border-border bg-card p-4"
        data-testid="survey-checklist"
      >
        <div className="flex items-center justify-between gap-2">
          <div>
            <h2 className="font-semibold text-foreground flex items-center gap-2">
              {t("surveys.checklist.title")}
              <InfoTip>{t("surveys.checklist.hint")}</InfoTip>
            </h2>
          </div>
          <ClipboardStatus checklist={survey.checklistResults} />
        </div>
        {survey.checklistResults.length === 0 ? (
          <p className="mt-4 text-sm text-muted-foreground">{t("surveys.checklist.empty")}</p>
        ) : (
          <div className="mt-4 space-y-2">
            {survey.checklistResults.map((item) => {
              const draft = checklistDrafts[item.id] ?? item;
              return (
                <div
                  key={item.id}
                  className="grid gap-2 rounded-lg border border-border p-3 md:grid-cols-[minmax(160px,1fr)_180px_minmax(220px,1fr)_auto] md:items-center"
                >
                  <p className="text-sm font-medium text-foreground">
                    {localizedChecklistTitle(item, t)}
                  </p>
                  <Select
                    value={draft.status ?? ""}
                    disabled={!canManage}
                    onValueChange={(value) =>
                      updateChecklistDraft(item.id, { status: value as SurveyChecklistStatus })
                    }
                  >
                    <SelectTrigger aria-label={t("common.status")}>
                      <SelectValue placeholder={t("surveys.checklist.selectStatus")} />
                    </SelectTrigger>
                    <SelectContent>
                      <SelectItem value="Ok">{t("surveys.checklist.status.Ok")}</SelectItem>
                      <SelectItem value="NeedsAttention">
                        {t("surveys.checklist.status.NeedsAttention")}
                      </SelectItem>
                      <SelectItem value="Failed">{t("surveys.checklist.status.Failed")}</SelectItem>
                    </SelectContent>
                  </Select>
                  <Input
                    aria-label={t("a11yUi.note")}
                    value={draft.note ?? ""}
                    disabled={!canManage}
                    maxLength={2000}
                    placeholder={t("surveys.checklist.notePlaceholder")}
                    onChange={(event) =>
                      updateChecklistDraft(item.id, { note: event.target.value })
                    }
                  />
                  {canManage ? (
                    <Button
                      size="sm"
                      onClick={() => void saveChecklist(item.id)}
                      disabled={checklistSavingId === item.id}
                    >
                      {checklistSavingId === item.id ? (
                        <Loader2 className="mr-1 h-4 w-4 animate-spin" />
                      ) : null}
                      {t("common.save")}
                    </Button>
                  ) : null}
                </div>
              );
            })}
          </div>
        )}
      </section>

      <section
        className="rounded-lg border border-border bg-card p-4"
        data-testid="survey-sync-log"
      >
        <div className="flex flex-wrap items-center justify-between gap-2">
          <div>
            <h2 className="font-semibold text-foreground flex items-center gap-2">
              {t("surveys.syncLog.title")}
              <InfoTip>{t("surveys.syncLog.hint")}</InfoTip>
            </h2>
          </div>
          <Button
            size="sm"
            variant="outline"
            onClick={() => void loadSyncLog()}
            disabled={syncLogLoading}
          >
            {syncLogLoading ? (
              <Loader2 className="mr-1.5 h-4 w-4 animate-spin" />
            ) : (
              <RefreshCw className="mr-1.5 h-4 w-4" />
            )}
            {t("surveys.syncLog.refresh")}
          </Button>
        </div>
        {syncLog.length === 0 ? (
          <p className="mt-4 text-sm text-muted-foreground">{t("surveys.syncLog.empty")}</p>
        ) : (
          <div className="mt-3 overflow-x-auto">
            <table className="w-full min-w-[640px] text-left text-sm">
              <thead className="border-b text-xs text-muted-foreground">
                <tr>
                  <th className="py-2 pr-3">{t("surveys.syncLog.file")}</th>
                  <th className="py-2 pr-3">{t("surveys.syncLog.status")}</th>
                  <th className="py-2 pr-3">{t("surveys.syncLog.attempt")}</th>
                  <th className="py-2">{t("surveys.syncLog.lastAttempt")}</th>
                </tr>
              </thead>
              <tbody className="divide-y">
                {syncLog.map((entry) => (
                  <tr key={entry.mediaId}>
                    <td className="py-2 pr-3">
                      <p className="max-w-xs truncate">{entry.fileName}</p>
                      {entry.error ? (
                        <p className="max-w-md text-xs text-destructive">{entry.error}</p>
                      ) : null}
                    </td>
                    <td className="py-2 pr-3">{t(`surveys.media.syncStatus.${entry.status}`)}</td>
                    <td className="py-2 pr-3">
                      {groupNumber(entry.attemptCount)}/{groupNumber(entry.maxAttempts)}
                    </td>
                    <td className="py-2">{formatDateTime(entry.lastAttemptAt)}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>

      <AlertDialog
        open={Boolean(deleting)}
        onOpenChange={(open) => {
          if (!open) setDeleting(null);
        }}
      >
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>{t("surveys.media.deleteTitle")}</AlertDialogTitle>
            <AlertDialogDescription>{t("surveys.media.deleteDescription")}</AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>{t("common.cancel")}</AlertDialogCancel>
            <AlertDialogAction
              className="bg-destructive hover:bg-destructive"
              onClick={() => void confirmDelete()}
            >
              {t("surveys.media.delete")}
            </AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}

function ClipboardStatus({ checklist }: { checklist: SurveyChecklistResultResponse[] }) {
  const completed = checklist.filter((item) => item.status).length;
  const failed = checklist.filter((item) => item.status === "Failed").length;
  const needsAttention = checklist.filter((item) => item.status === "NeedsAttention").length;
  const status: SurveyChecklistStatus =
    failed > 0 ? "Failed" : needsAttention > 0 ? "NeedsAttention" : "Ok";
  const Icon = status === "Ok" ? CheckCircle2 : status === "Failed" ? XCircle : RefreshCw;
  return (
    <Badge variant="outline" className={cn("gap-1", CHECKLIST_BADGE[status])}>
      <Icon className="h-3.5 w-3.5" />
      {groupNumber(completed)}/{groupNumber(checklist.length)}
    </Badge>
  );
}

function localizedChecklistTitle(item: SurveyChecklistResultResponse, t: (key: string) => string) {
  const key = `masterData.survey_checklist_default.${item.templateCode}.label`;
  const translated = t(key);
  return translated === key ? item.templateTitle : translated;
}
