import { useEffect, useMemo, useState } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useUiError } from "@/hooks/useUiError";
import { formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type PunchEvidenceFile,
  type PunchItemResponse,
  type PunchPin,
} from "@/services/adminApi";
import type { ConstructionDrawingResponse } from "@/services/admin/types/constructionTasks";
import { PunchPlan } from "./PunchPlan";
import { PhotoInput, PhotoQueue } from "./PunchPhotos";

function drawingName(drawing: ConstructionDrawingResponse) {
  return `${drawing.drawingCode} · R${drawing.revisionNumber}`;
}

export function PunchEvidence({
  item,
  canManage,
}: {
  item: PunchItemResponse;
  canManage: boolean;
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const client = useQueryClient();
  const queryKey = useMemo(() => ["punch-evidence", item.id], [item.id]);
  const evidence = useQuery({
    queryKey,
    queryFn: async ({ signal }) => (await adminApi.getPunchEvidence(item.id, signal)).data,
    staleTime: 0,
    gcTime: 0,
    retry: false,
  });
  useEffect(() => {
    void client.invalidateQueries({ queryKey });
  }, [client, queryKey, item.status, item.reopenCount]);

  const [drawingId, setDrawingId] = useState("");
  const [openedPin, setOpenedPin] = useState<number | null>(null);
  const [pinSaved, setPinSaved] = useState(false);

  const data = evidence.data;
  const editable =
    canManage && data && !data.locked && item.status !== "Verified" && item.status !== "Cancelled";
  const [currentPin, ...history] = data?.pins ?? [];
  const drawing = editable
    ? data.drawings.find((entry) => String(entry.ifcReleaseItemId) === drawingId)
    : undefined;
  const groups = new Map<number, PunchEvidenceFile[]>();
  for (const entry of data?.files ?? []) {
    const group = groups.get(entry.reopenCycle);
    if (group) group.push(entry);
    else groups.set(entry.reopenCycle, [entry]);
  }

  const refresh = () => client.invalidateQueries({ queryKey });

  function pinRow(entry: PunchPin) {
    return (
      <li key={entry.id} className="space-y-1 text-sm">
        <p className="break-words">
          {entry.drawing ? drawingName(entry.drawing) : t("punch.evidence.drawingUnavailable")}
          {" · "}
          {t("punch.evidence.page", { page: entry.page })}
        </p>
        <p className="text-xs text-muted-foreground">
          {cycleLabel(entry.reopenCycle)} · {formatDateTime(entry.createdAt, lang)}
        </p>
        {entry.drawing?.supersededAt && (
          <p className="text-muted-foreground">{t("punch.evidence.replaced")}</p>
        )}
        {entry.drawing && (
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-0"
            aria-expanded={openedPin === entry.id}
            onClick={() => {
              setDrawingId("");
              setOpenedPin(openedPin === entry.id ? null : entry.id);
            }}
          >
            {t(openedPin === entry.id ? "common.close" : "punch.evidence.openPin")}
          </Button>
        )}
        {openedPin === entry.id && entry.drawing && (
          <PunchPlan key={entry.id} punchId={item.id} drawing={entry.drawing} pin={entry} />
        )}
      </li>
    );
  }

  function cycleLabel(cycle: number) {
    return cycle === 0
      ? t("punch.evidence.firstCycle")
      : t("punch.evidence.reopenCycle", { cycle });
  }

  return (
    <section className="min-w-0 space-y-4 border-t border-border pt-4 [overflow-wrap:anywhere]">
      <h3 className="font-semibold">{t("punch.evidence.title")}</h3>
      {evidence.isPending && <p role="status">{t("common.loading")}</p>}
      {evidence.isError && (
        <div className="space-y-2">
          <p role="alert" className="text-sm text-destructive">
            {uiError(evidence.error)}
          </p>
          <Button
            type="button"
            variant="outline"
            className="min-h-11 sm:min-h-0"
            disabled={evidence.isFetching}
            onClick={() => void evidence.refetch()}
          >
            {t("common.retry")}
          </Button>
        </div>
      )}
      {data && (
        <>
          <div className="space-y-3">
            <h4 className="text-sm font-semibold">{t("punch.evidence.media")}</h4>
            {!groups.size && (
              <p className="text-sm text-muted-foreground">{t("punch.evidence.noMedia")}</p>
            )}
            {[...groups]
              .sort(([a], [b]) => b - a)
              .map(([cycle, files]) => (
                <div key={cycle} className="space-y-1">
                  <h5 className="text-xs font-medium text-muted-foreground">{cycleLabel(cycle)}</h5>
                  <ul className="divide-y">
                    {files.map((entry) => (
                      <li
                        key={entry.id}
                        className="flex flex-wrap items-center justify-between gap-2 py-2"
                      >
                        <div className="min-w-0 break-words">
                          <p className="text-sm">{entry.fileName}</p>
                          <p className="text-xs text-muted-foreground">
                            {entry.createdByName && `${entry.createdByName} · `}
                            {formatDateTime(entry.createdAt, lang)}
                          </p>
                          {entry.syncStatus === "Failed" && (
                            <p className="text-xs font-medium text-danger-strong">
                              {t("punch.evidence.syncFailed")}
                            </p>
                          )}
                        </div>
                        <AdminFilePreview
                          fileName={entry.fileName}
                          contentType={entry.contentType}
                          className="min-h-11 min-w-11 shrink-0 sm:min-h-0 sm:min-w-0"
                          fetchFile={async () =>
                            (await adminApi.getPunchEvidenceContent(item.id, entry.id)).data
                          }
                        />
                      </li>
                    ))}
                  </ul>
                </div>
              ))}
            {editable && (
              <PhotoInput
                projectId={item.operationalProjectId}
                target={item}
                onUploaded={() => void refresh()}
              />
            )}
            {canManage && <PhotoQueue projectId={item.operationalProjectId} itemId={item.id} />}
          </div>
          <div className="space-y-3 border-t pt-3">
            <h4 className="text-sm font-semibold">{t("punch.evidence.plan")}</h4>
            {currentPin ? (
              <div className="space-y-2">
                <h5 className="text-sm font-medium">{t("punch.evidence.currentPin")}</h5>
                <ul>{pinRow(currentPin)}</ul>
              </div>
            ) : (
              <p className="text-sm text-muted-foreground">{t("punch.evidence.noPin")}</p>
            )}
            {editable && data.drawings.length > 0 && (
              <div className="space-y-2">
                <Label htmlFor="punch-drawing">{t("punch.evidence.chooseDrawing")}</Label>
                <Select
                  value={drawing?.ifcReleaseItemId.toString() ?? ""}
                  onValueChange={(value) => {
                    setOpenedPin(null);
                    setPinSaved(false);
                    setDrawingId(value);
                  }}
                >
                  <SelectTrigger
                    id="punch-drawing"
                    className="min-h-11 w-full text-left sm:min-h-0"
                  >
                    <SelectValue placeholder={t("punch.evidence.chooseDrawing")} />
                  </SelectTrigger>
                  <SelectContent className="max-w-[calc(100vw-2rem)]">
                    {data.drawings.map((entry) => (
                      <SelectItem
                        key={entry.ifcReleaseItemId}
                        value={String(entry.ifcReleaseItemId)}
                        className="min-h-11 break-words sm:min-h-0 [&>span:last-child]:min-w-0"
                      >
                        {drawingName(entry)} · {entry.title}
                      </SelectItem>
                    ))}
                  </SelectContent>
                </Select>
                {drawing && (
                  <PunchPlan
                    key={`${drawing.ifcReleaseItemId}-${item.reopenCount}`}
                    punchId={item.id}
                    drawing={drawing}
                    save={{
                      reopenCycle: item.reopenCount,
                      lastPinId: data.pins[0]?.id,
                      onSaving: () => setPinSaved(false),
                      onSaved: async () => {
                        setPinSaved(true);
                        await refresh();
                      },
                    }}
                  />
                )}
              </div>
            )}
            {!data.locked && data.drawings.length === 0 && (
              <p className="text-sm text-muted-foreground">{t("punch.evidence.noDrawings")}</p>
            )}
            {data.locked && canManage && (
              <p className="text-sm text-muted-foreground">{t("punch.evidence.locked")}</p>
            )}
            {pinSaved && (
              <p role="status" className="text-sm">
                {t("punch.evidence.pinSaved")}
              </p>
            )}
            {history.length > 0 && (
              <div className="space-y-2">
                <h5 className="text-sm font-medium">{t("punch.evidence.history")}</h5>
                <ul className="space-y-3">{history.map(pinRow)}</ul>
              </div>
            )}
          </div>
        </>
      )}
    </section>
  );
}
