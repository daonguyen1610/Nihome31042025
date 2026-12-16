import { useCallback, useEffect, useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ArrowLeft, Download, Loader2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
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
import { IfcApprovalPanel } from "./design/IfcApprovalPanel";
import { InfoTip } from "@/components/ui/info-tip";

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

/**
 * One IFC packet for the person it waits for: read the drawings and the recipients, then decide.
 * The "Chờ tôi duyệt" link opens this page, so it needs no access to the whole design dossier.
 */
export default function IfcReleaseApproval() {
  const { id } = useParams();
  const releaseId = Number(id);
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

  return (
    <AdminLayout>
      <div className="mx-auto w-full max-w-4xl space-y-4" data-testid="ifc-release-page">
        <Button asChild variant="ghost" size="sm" className="-ml-2">
          <Link to="/admin/my-work">
            <ArrowLeft className="mr-1 h-4 w-4" aria-hidden />
            {t("ifcRelease.page.back")}
          </Link>
        </Button>

        {loading ? (
          <p className="flex items-center gap-2 text-sm text-muted-foreground">
            <Loader2 className="h-4 w-4 animate-spin" aria-hidden /> {t("common.loading")}
          </p>
        ) : notFound ? (
          <p
            role="alert"
            className="text-sm text-muted-foreground"
            data-testid="ifc-page-not-found"
          >
            {t("ifcRelease.page.notFound")}
          </p>
        ) : error || !release ? (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        ) : (
          <>
            <header className="space-y-1">
              <p className="flex flex-wrap items-center gap-2">
                <span className="font-mono text-sm text-muted-foreground">
                  {release.releaseNumber}
                </span>
                <Badge variant="outline">{t(`ifcRelease.status.${release.status}`)}</Badge>
                {release.designProjectCode ? (
                  <span className="text-sm text-muted-foreground">{release.designProjectCode}</span>
                ) : null}
              </p>
              <h1 className="text-xl font-semibold text-foreground flex items-center gap-2">
                {release.title}
                <InfoTip>{t("ifcRelease.page.hint")}</InfoTip>
              </h1>
            </header>

            <section className="space-y-1.5">
              <h2 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                {t("ifcRelease.field.items")}
              </h2>
              <ul className="divide-y divide-border rounded-md border border-border">
                {release.items.map((item) => (
                  <li
                    key={item.id}
                    className="flex flex-wrap items-center justify-between gap-2 p-3"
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
              <h2 className="text-xs font-semibold uppercase tracking-wide text-muted-foreground">
                {t("ifcRelease.field.recipients")}
              </h2>
              <ul className="divide-y divide-border rounded-md border border-border">
                {release.recipients.map((r) => (
                  <li key={r.id} className="p-3 text-sm">
                    <span className="text-foreground">{r.name}</span>
                    <span className="text-muted-foreground">
                      {" "}
                      · {r.recipientTypeLabel ?? r.recipientTypeCode}
                    </span>
                  </li>
                ))}
              </ul>
            </section>

            <IfcApprovalPanel release={release} canSend={false} onChanged={setRelease} />
          </>
        )}
      </div>
    </AdminLayout>
  );
}
