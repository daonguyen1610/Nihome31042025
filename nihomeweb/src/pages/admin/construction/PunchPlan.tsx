import { useEffect, useRef, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { MapPin } from "lucide-react";
import type { PDFDocumentLoadingTask, PDFDocumentProxy, RenderTask } from "pdfjs-dist";
import pdfWorkerUrl from "pdfjs-dist/build/pdf.worker.min.mjs?url";
import { Button } from "@/components/ui/button";
import { useUiError } from "@/hooks/useUiError";
import { extractDownloadError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import { adminApi, type PunchPin } from "@/services/adminApi";
import type { ConstructionDrawingResponse } from "@/services/admin/types/constructionTasks";

type Point = Pick<PunchPin, "x" | "y">;
type RenderState = "loading" | "ready" | "error";
const center: Point = { x: 0.5, y: 0.5 };

function pageFraction(offset: number, length: number) {
  return Number(Math.max(0, Math.min(1, offset / length)).toFixed(6));
}

export function PunchPlan({
  punchId,
  drawing,
  pin,
  save,
}: {
  punchId: number;
  drawing: ConstructionDrawingResponse;
  pin?: PunchPin;
  /** Given when the viewer may place a pin. */
  save?: {
    reopenCycle: number;
    lastPinId?: number;
    onSaving: () => void;
    onSaved: () => Promise<void>;
  };
}) {
  const { t } = useI18n();
  const { ifcReleaseItemId, fileName } = drawing;
  const plan = useQuery({
    queryKey: ["punch-plan", punchId, ifcReleaseItemId],
    queryFn: async ({ signal }) => {
      try {
        return (await adminApi.getPunchPlan(punchId, ifcReleaseItemId, signal)).data;
      } catch (error) {
        throw new Error(await extractDownloadError(error, t("common.previewUnavailable"), t));
      }
    },
    staleTime: 0,
    gcTime: 0,
    retry: false,
    refetchOnWindowFocus: false,
    refetchOnReconnect: false,
  });
  return (
    <div className="min-w-0 space-y-2">
      {plan.isPending && (
        <p role="status" className="text-sm">
          {t("common.loading")}
        </p>
      )}
      {plan.isError && (
        <>
          <p role="alert" className="text-sm text-destructive">
            {plan.error.message}
          </p>
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-0"
            disabled={plan.isFetching}
            onClick={() => void plan.refetch()}
          >
            {t("common.retry")}
          </Button>
        </>
      )}
      {plan.data && (
        <PlanPreview
          blob={plan.data}
          fileName={fileName || drawing.drawingCode}
          pin={pin}
          lastPinId={save?.lastPinId}
          onSave={
            save &&
            (async (page, point, lastPinId) => {
              save.onSaving();
              await adminApi.setPunchPin(punchId, {
                ifcReleaseItemId,
                reopenCycle: save.reopenCycle,
                lastPinId,
                page,
                ...point,
              });
              await save.onSaved();
            })
          }
        />
      )}
    </div>
  );
}

function PlanPreview({
  blob,
  fileName,
  pin,
  lastPinId,
  onSave,
}: {
  blob: Blob;
  fileName: string;
  pin?: PunchPin;
  /** The newest saved pin the screen shows. */
  lastPinId?: number;
  onSave?: (page: number, point: Point, lastPinId?: number) => Promise<void>;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const isPdf = blob.type === "application/pdf" || /\.pdf$/i.test(fileName);
  const isImage = blob.type.startsWith("image/") || /\.(jpe?g|png|webp|gif|bmp)$/i.test(fileName);
  const [url, setUrl] = useState<string>();
  const [pdf, setPdf] = useState<PDFDocumentProxy>();
  const [pdfFailed, setPdfFailed] = useState(false);
  const [page, setPage] = useState(pin?.page ?? 1);
  const [point, setPoint] = useState<Point | null>(pin ?? null);
  // Kept from when the spot was chosen, so a retry after the list refreshed is still a resend.
  const [seenPinId, setSeenPinId] = useState(lastPinId);
  const [ready, setReady] = useState(false);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const href = URL.createObjectURL(blob);
    setUrl(href);
    return () => URL.revokeObjectURL(href);
  }, [blob]);

  useEffect(() => {
    if (!isPdf) return;
    let active = true;
    let task: PDFDocumentLoadingTask | undefined;
    void (async () => {
      try {
        const pdfjs = await import("pdfjs-dist");
        pdfjs.GlobalWorkerOptions.workerSrc = pdfWorkerUrl;
        const bytes = await blob.arrayBuffer();
        if (!active) return;
        task = pdfjs.getDocument({ data: bytes });
        const loaded = await task.promise;
        if (active) setPdf(loaded);
      } catch {
        if (active) setPdfFailed(true);
      }
    })();
    return () => {
      active = false;
      void task?.destroy();
    };
  }, [blob, isPdf]);

  function place(next: Point) {
    setSeenPinId(lastPinId);
    setPoint(next);
  }

  function changePage(next: number) {
    setReady(false);
    setPage(next);
    setPoint(null);
    setError(null);
  }

  async function save() {
    if (!onSave || !point || !ready || saving) return;
    setSaving(true);
    setError(null);
    try {
      await onSave(page, point, seenPinId);
      setPoint(null);
    } catch (failure) {
      setError(uiError(failure));
    } finally {
      setSaving(false);
    }
  }

  const supported = isPdf || isImage;
  const pageReady = !pdfFailed && (isPdf ? !!pdf : isImage && !!url && page === 1);
  const failed = pdfFailed || (!isPdf && isImage && page !== 1);
  const canPlace = !!onSave && !saving;

  return (
    <div className="space-y-2">
      {!supported && (
        <p className="text-sm text-muted-foreground">{t("punch.evidence.planDownloadOnly")}</p>
      )}
      {failed && (
        <p role="alert" className="text-sm text-destructive">
          {t("common.previewUnavailable")}
        </p>
      )}
      {supported && !failed && !pageReady && <p role="status">{t("common.loading")}</p>}
      {pdf && onSave && (
        <div className="flex flex-wrap items-center gap-2">
          <Button
            type="button"
            variant="outline"
            disabled={saving || page <= 1}
            onClick={() => changePage(page - 1)}
          >
            {t("common.prev")}
          </Button>
          <span className="text-sm">{t("common.pdf.page", { page, total: pdf.numPages })}</span>
          <Button
            type="button"
            variant="outline"
            disabled={saving || page >= pdf.numPages}
            onClick={() => changePage(page + 1)}
          >
            {t("common.next")}
          </Button>
        </div>
      )}
      {onSave && ready && (
        <p className="text-sm text-muted-foreground">{t("punch.evidence.placeHint")}</p>
      )}
      {pageReady && (
        <PlanPage
          key={page}
          pdf={pdf}
          imageUrl={isPdf ? undefined : url}
          page={page}
          label={fileName}
          point={point}
          onReady={setReady}
          onPlace={canPlace ? place : undefined}
        />
      )}
      {onSave && ready && (
        <div className="space-y-2">
          <div className="grid gap-2 sm:grid-cols-2">
            {(["x", "y"] as const).map((axis) => (
              <label key={axis} className="min-w-0 space-y-1 text-sm">
                <span>
                  {t(axis === "x" ? "punch.evidence.horizontal" : "punch.evidence.vertical")}
                </span>
                <input
                  type="range"
                  className="block min-h-11 w-full accent-primary sm:min-h-8"
                  min={0}
                  max={100}
                  value={Math.round((point ?? center)[axis] * 100)}
                  disabled={saving}
                  onChange={(event) =>
                    place({ ...(point ?? center), [axis]: Number(event.target.value) / 100 })
                  }
                />
              </label>
            ))}
          </div>
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-0"
            disabled={!point || saving}
            onClick={() => void save()}
          >
            {t(saving ? "common.saving" : "punch.evidence.savePin")}
          </Button>
        </div>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {url && (
        <Button asChild variant="outline" className="min-h-11 sm:min-h-0">
          <a href={url} download={fileName}>
            {t("common.downloadFile")}
          </a>
        </Button>
      )}
    </div>
  );
}

function PlanPage({
  pdf,
  imageUrl,
  page,
  label,
  point,
  onReady,
  onPlace,
}: {
  pdf?: PDFDocumentProxy;
  imageUrl?: string;
  page: number;
  label: string;
  point: Point | null;
  onReady: (ready: boolean) => void;
  onPlace?: (point: Point) => void;
}) {
  const { t } = useI18n();
  const canvasRef = useRef<HTMLCanvasElement>(null);
  const [state, setState] = useState<RenderState>("loading");

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!pdf || !canvas) return;
    let active = true;
    let render: RenderTask | undefined;
    void (async () => {
      try {
        const sheet = await pdf.getPage(page);
        if (!active) return;
        const natural = sheet.getViewport({ scale: 1 });
        const viewport = sheet.getViewport({
          scale: 1600 / Math.max(natural.width, natural.height),
        });
        canvas.width = Math.ceil(viewport.width);
        canvas.height = Math.ceil(viewport.height);
        const canvasContext = canvas.getContext("2d");
        if (!canvasContext) throw new Error("Canvas is unavailable");
        render = sheet.render({ canvas, canvasContext, viewport });
        await render.promise;
        if (active) {
          setState("ready");
          onReady(true);
        }
      } catch {
        if (active) {
          setState("error");
          onReady(false);
        }
      }
    })();
    return () => {
      active = false;
      render?.cancel();
    };
  }, [pdf, page, onReady]);

  return (
    <>
      {state === "loading" && <p role="status">{t("common.loading")}</p>}
      {state === "error" && (
        <p role="alert" className="text-sm text-destructive">
          {t("common.previewUnavailable")}
        </p>
      )}
      <div
        className={
          state === "ready"
            ? "relative w-full overflow-hidden bg-muted"
            : "relative h-0 overflow-hidden"
        }
        style={{ cursor: onPlace ? "crosshair" : undefined }}
        onClick={
          onPlace &&
          ((event) => {
            if (state !== "ready") return;
            const rect = event.currentTarget.getBoundingClientRect();
            onPlace({
              x: pageFraction(event.clientX - rect.left, rect.width),
              y: pageFraction(event.clientY - rect.top, rect.height),
            });
          })
        }
      >
        {imageUrl ? (
          <img
            src={imageUrl}
            alt={label}
            className="block h-auto w-full"
            onLoad={() => {
              setState("ready");
              onReady(true);
            }}
            onError={() => {
              setState("error");
              onReady(false);
            }}
          />
        ) : (
          <canvas ref={canvasRef} role="img" aria-label={label} className="block h-auto w-full" />
        )}
        {point && state === "ready" && (
          <span
            role="img"
            aria-label={t("punch.evidence.pinPosition", {
              x: Math.round(point.x * 100),
              y: Math.round(point.y * 100),
            })}
            className="pointer-events-none absolute -translate-x-1/2 -translate-y-1/2 rounded-full bg-primary p-1 text-primary-foreground shadow ring-2 ring-white"
            style={{ left: `${point.x * 100}%`, top: `${point.y * 100}%` }}
          >
            <MapPin aria-hidden="true" className="h-4 w-4" />
          </span>
        )}
      </div>
    </>
  );
}
