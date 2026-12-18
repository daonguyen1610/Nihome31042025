import { useCallback, useEffect, useState } from "react";
import { Download, Loader2 } from "lucide-react";
import { PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { InfoTip } from "@/components/ui/info-tip";
import { useRequestGuard } from "@/hooks/useRequestGuard";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type IfcReleaseItemResponse,
  type IfcReleaseResponse,
} from "@/services/adminApi";
import { IfcApprovalPanel } from "./IfcApprovalPanel";

/** The file name the server gave the drawing, or the drawing code when it sent none. */
const downloadName = (disposition: unknown, fallback: string): string => {
  const text = typeof disposition === "string" ? disposition : "";
  const encoded = /filename\*=UTF-8''([^;]+)/i.exec(text)?.[1];
  if (encoded) {
    try {
      return decodeURIComponent(encoded);
    } catch {
      return fallback;
    }
  }
  return /filename="?([^";]+)"?/i.exec(text)?.[1] ?? fallback;
};

interface DetailProps {
  releaseId: number;
  /** "dialog" draws the header with the dialog title parts; it must sit inside a DialogContent. */
  variant: "page" | "dialog";
  /** Called after every send, decision or withdrawal, with the packet as the server now holds it. */
  onChanged?: (release: IfcReleaseResponse) => void;
}

/**
 * One IFC packet for the person it waits for: the decision first, then the drawings to read and
 * the people who receive them. Shared by the page the e-mail link opens and by the dialog opened
 * from "Chờ tôi duyệt", so it needs no access to the whole design dossier.
 */
export function IfcReleaseDetail({ releaseId, variant, onChanged }: DetailProps) {
  const validId = Number.isSafeInteger(releaseId) && releaseId > 0;
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const guard = useRequestGuard();
  const [release, setRelease] = useState<IfcReleaseResponse | null>(null);
  const [loading, setLoading] = useState(validId);
  const [notFound, setNotFound] = useState(!validId);
  const [error, setError] = useState<string | null>(null);
  const [downloading, setDownloading] = useState<number | null>(null);

  const load = useCallback(async () => {
    if (!validId) return;
    const current = guard();
    setError(null);
    try {
      const { data } = await adminApi.getIfcRelease(releaseId);
      if (!current()) return;
      setRelease(data);
      setNotFound(false);
    } catch (err) {
      if (!current()) return;
      const status = (err as { response?: { status?: number } }).response?.status;
      if (status === 404) setNotFound(true);
      else setError(uiError(err));
    } finally {
      if (current()) setLoading(false);
    }
  }, [guard, releaseId, uiError, validId]);

  useEffect(() => {
    void load();
  }, [load]);

  const changed = (data: IfcReleaseResponse) => {
    setRelease(data);
    onChanged?.(data);
  };

  const download = async (item: IfcReleaseItemResponse) => {
    if (!release) return;
    setDownloading(item.id);
    try {
      const response = await adminApi.getIfcReleaseItemContent(release.id, item.id);
      const fallback = item.drawingCode ?? `ifc-${item.id}`;
      saveBlob(response.data, downloadName(response.headers?.["content-disposition"], fallback));
    } catch (err) {
      toast({
        title: t("common.error"),
        description: await extractDownloadError(err, t("common.error"), t),
        variant: "destructive",
      });
    } finally {
      setDownloading(null);
    }
  };

  const hiddenTitle =
    variant === "dialog" ? (
      <DialogTitle className="sr-only">{t("ifcRelease.approval.title")}</DialogTitle>
    ) : null;

  if (loading) {
    return (
      <>
        {hiddenTitle}
        <PageLoading />
      </>
    );
  }
  if (notFound) {
    return (
      <>
        {hiddenTitle}
        <p role="alert" className="text-sm text-muted-foreground" data-testid="ifc-page-not-found">
          {t("ifcRelease.page.notFound")}
        </p>
      </>
    );
  }
  if (error || !release) {
    return (
      <>
        {hiddenTitle}
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      </>
    );
  }

  const meta = (
    <p className="flex flex-wrap items-center gap-x-2 gap-y-1">
      <span className="font-mono text-sm text-muted-foreground">{release.releaseNumber}</span>
      <Badge variant="outline">{t(`ifcRelease.status.${release.status}`)}</Badge>
      {release.designProjectCode ? (
        <span className="text-sm text-muted-foreground">{release.designProjectCode}</span>
      ) : null}
    </p>
  );

  return (
    <div className="space-y-5" data-testid="ifc-release-detail">
      {variant === "dialog" ? (
        <DialogHeader className="space-y-1.5 text-left">
          {meta}
          <DialogTitle className="text-xl leading-snug">{release.title}</DialogTitle>
          <DialogDescription>{t("ifcRelease.page.hint")}</DialogDescription>
        </DialogHeader>
      ) : (
        <header className="space-y-1.5">
          {meta}
          <h1 className="flex items-center gap-2 text-xl font-semibold tracking-tight text-foreground sm:text-2xl">
            {release.title}
            <InfoTip>{t("ifcRelease.page.hint")}</InfoTip>
          </h1>
        </header>
      )}

      <IfcApprovalPanel release={release} canSend={false} onChanged={changed} />

      <section className="space-y-1.5">
        <h2 className="text-sm font-semibold text-foreground">{t("ifcRelease.field.items")}</h2>
        <ul className="divide-y divide-border rounded-md border border-border">
          {release.items.map((item) => (
            <li
              key={item.id}
              className="flex flex-wrap items-center justify-between gap-2 px-3 py-2.5"
              data-testid={`ifc-page-item-${item.id}`}
            >
              <div className="min-w-0">
                <p className="font-mono text-xs text-muted-foreground">{item.drawingCode}</p>
                <p className="break-words text-sm text-foreground">{item.title}</p>
                <p className="text-xs text-muted-foreground">
                  {item.disciplineLabel ?? item.disciplineCode}
                </p>
              </div>
              <Button
                variant="outline"
                size="sm"
                onClick={() => void download(item)}
                disabled={downloading === item.id}
                data-testid={`ifc-page-download-${item.id}`}
              >
                {downloading === item.id ? (
                  <Loader2 className="mr-1 h-4 w-4 animate-spin" aria-hidden />
                ) : (
                  <Download className="mr-1 h-4 w-4" aria-hidden />
                )}
                {t("ifcRelease.action.download")}
              </Button>
            </li>
          ))}
        </ul>
      </section>

      <section className="space-y-1.5">
        <h2 className="text-sm font-semibold text-foreground">
          {t("ifcRelease.field.recipients")}
        </h2>
        <ul className="divide-y divide-border rounded-md border border-border">
          {release.recipients.map((r) => (
            <li key={r.id} className="px-3 py-2.5 text-sm">
              <span className="text-foreground">{r.name}</span>
              <span className="text-muted-foreground">
                {" "}
                · {r.recipientTypeLabel ?? r.recipientTypeCode}
              </span>
            </li>
          ))}
        </ul>
      </section>
    </div>
  );
}

interface DialogProps {
  /** The packet to open, or null while the dialog is closed. */
  releaseId: number | null;
  onClose: () => void;
  /** Called after a decision, so the list behind the dialog can refresh. */
  onChanged: () => void;
}

/** The packet in a dialog over the list it was opened from, so the person never leaves the list. */
export function IfcReleaseDialog({ releaseId, onClose, onChanged }: DialogProps) {
  return (
    <Dialog open={releaseId !== null} onOpenChange={(open) => (open ? undefined : onClose())}>
      <DialogContent
        className="max-h-[90vh] max-w-3xl overflow-y-auto"
        data-testid="ifc-release-dialog"
      >
        {releaseId !== null ? (
          <IfcReleaseDetail releaseId={releaseId} variant="dialog" onChanged={onChanged} />
        ) : null}
      </DialogContent>
    </Dialog>
  );
}
