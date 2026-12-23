import { useQuery } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { useId, useRef, useState, type FormEvent } from "react";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { DATE_TIME_2DIGIT, formatDateTime, numberFormatter } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { adminApi, type BoqLineForecast, type ProjectBoqLineResponse } from "@/services/adminApi";

interface Props {
  projectId: number;
  line: Pick<ProjectBoqLineResponse, "itemCode" | "approvedQuantity" | "unit">;
  used: number;
  canRecord: boolean;
  onSaved: (forecast: BoqLineForecast) => void;
  onClose: (staleRevisionId?: number) => void;
}

interface ForecastError {
  code: string;
  params?: { used: number; approved: number; unit: string; revisionId: number };
}

export function BoqForecastDialog({ projectId, line, used, canRecord, onSaved, onClose }: Props) {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const hintId = useId();
  const [quantity, setQuantity] = useState("");
  const [seen, setSeen] = useState({
    seenUsed: used,
    seenApproved: line.approvedQuantity,
    seenUnit: line.unit,
  });
  const [staleRevisionId, setStaleRevisionId] = useState<number>();
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const lastAttempt = useRef<{ payload: string; key: string }>();
  const history = useQuery({
    queryKey: ["boq-forecasts", projectId, line.itemCode],
    queryFn: async () => (await adminApi.listBoqForecasts(projectId, line.itemCode)).data,
    gcTime: 0,
  });
  const number = numberFormatter({ maximumFractionDigits: 6 });
  const close = () => onClose(staleRevisionId);

  const submit = async (event: FormEvent<HTMLFormElement>) => {
    event.preventDefault();
    if (!canRecord || saving) return;
    if (!/^\d{1,12}(?:\.\d{0,6})?$/.test(quantity)) {
      setError(t("procurement.boq.forecast.error.quantity"));
      return;
    }

    const body = { itemCode: line.itemCode, quantity: Number(quantity), ...seen };
    const payload = JSON.stringify(body);
    const key = lastAttempt.current?.payload === payload ? lastAttempt.current.key : randomId();
    lastAttempt.current = { payload, key };
    setSaving(true);
    setError(null);
    try {
      const { data } = await adminApi.recordBoqForecast(projectId, body, key);
      onSaved(data);
      toast({ title: t("procurement.boq.forecast.saved") });
      close();
    } catch (reason) {
      if (isAxiosError<ForecastError>(reason)) {
        const failure = reason.response?.data;
        if (failure?.code === "BOQ_FORECAST_STALE" && failure.params) {
          const { used, approved, unit, revisionId } = failure.params;
          setSeen({ seenUsed: used, seenApproved: approved, seenUnit: unit });
          setStaleRevisionId(revisionId);
        }
      }
      setError(uiError(reason));
    } finally {
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !saving && close()}>
      <DialogContent className="break-words">
        <DialogHeader className="px-8 sm:px-0 sm:pr-6">
          <DialogTitle>
            {t(canRecord ? "procurement.boq.forecast.record" : "procurement.boq.forecast.history")}
          </DialogTitle>
          <DialogDescription className="font-mono">{line.itemCode}</DialogDescription>
        </DialogHeader>
        <form noValidate onSubmit={(event) => void submit(event)} className="space-y-4">
          {canRecord && (
            <FieldScope className="space-y-2">
              <p className="text-sm" aria-live="polite">
                {t("procurement.boq.forecast.current", {
                  used: number.format(seen.seenUsed),
                  approved: number.format(seen.seenApproved),
                  unit: seen.seenUnit,
                })}
              </p>
              <Label>{t("procurement.boq.forecast.input")}</Label>
              <Input
                type="number"
                step="any"
                value={quantity}
                onChange={(event) => setQuantity(event.target.value)}
                aria-describedby={hintId}
                disabled={saving}
                required
              />
              <p id={hintId} className="text-sm text-muted-foreground">
                {t("procurement.boq.forecast.hint")}
              </p>
              {error && (
                <p className="text-sm text-destructive" role="alert">
                  {error}
                </p>
              )}
            </FieldScope>
          )}

          <section className="space-y-2">
            {canRecord && <h3 className="font-medium">{t("procurement.boq.forecast.history")}</h3>}
            {history.isPending ? (
              <PageLoading />
            ) : history.isError ? (
              <PageError message={uiError(history.error)} onRetry={() => void history.refetch()} />
            ) : history.data.length === 0 ? (
              <p className="text-sm text-muted-foreground">{t("procurement.boq.forecast.empty")}</p>
            ) : (
              <ul className="max-h-48 divide-y overflow-y-auto rounded-lg border px-3">
                {history.data.map((entry) => (
                  <li key={entry.id} className="space-y-1 py-2 text-sm">
                    <p className="font-mono font-medium tabular-nums">
                      {number.format(entry.quantity)} {entry.unit}
                    </p>
                    <p className="text-muted-foreground">
                      {t("procurement.boq.forecast.usedAt", {
                        used: number.format(entry.usedQuantity),
                        approved: number.format(entry.approvedQuantity),
                        unit: entry.unit,
                      })}
                    </p>
                    <p className="text-muted-foreground">
                      {t("procurement.boq.forecast.recordedBy", {
                        name: entry.recordedByName,
                        date: formatDateTime(entry.createdAt, lang, DATE_TIME_2DIGIT),
                      })}
                    </p>
                  </li>
                ))}
              </ul>
            )}
          </section>
          <DialogFooter>
            <Button type="button" variant="outline" onClick={close} disabled={saving}>
              {t(canRecord ? "common.cancel" : "common.close")}
            </Button>
            {canRecord && (
              <Button type="submit" disabled={saving}>
                {t(saving ? "common.saving" : "procurement.boq.forecast.record")}
              </Button>
            )}
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
}
