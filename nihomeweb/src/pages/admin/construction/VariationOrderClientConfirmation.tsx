import { FormEvent, useState } from "react";
import { Download } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { formatDate, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { variationOrdersApi, type VariationOrder } from "@/services/variationOrdersApi";

const MIN_REASON_LENGTH = 3;

interface Props {
  projectId: number;
  order: VariationOrder;
  canRecord: boolean;
  busy: boolean;
  error: string | null;
  /** Drops the error of an earlier action before a dialog opens. */
  onOpen: () => void;
  run: (action: () => Promise<{ data: VariationOrder }>, message: string) => Promise<boolean>;
}

/** The client's (chủ đầu tư) signed confirmation of a price-changing VO: it opens the added quantity for upstream QS. */
export function VariationOrderClientConfirmation({
  projectId,
  order,
  canRecord,
  busy,
  error,
  onOpen,
  run,
}: Props) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [dialog, setDialog] = useState<"record" | "withdraw" | null>(null);
  const [file, setFile] = useState<File | null>(null);
  const [confirmedOn, setConfirmedOn] = useState("");
  const [reason, setReason] = useState("");
  const [downloadError, setDownloadError] = useState<string | null>(null);

  const open = (next: "record" | "withdraw") => {
    setFile(null);
    setConfirmedOn(order.clientConfirmedOn ?? todayIsoDate());
    setReason("");
    onOpen();
    setDialog(next);
  };

  const download = async () => {
    setDownloadError(null);
    try {
      const { data } = await variationOrdersApi.clientConfirmationFile(projectId, order.id);
      saveBlob(data, order.clientConfirmationFileName ?? order.code);
    } catch (cause) {
      setDownloadError(uiError(cause));
    }
  };

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const ok =
      dialog === "record" && file
        ? await run(
            () =>
              variationOrdersApi.confirmByClient(
                projectId,
                order.id,
                file,
                confirmedOn,
                order.rowVersion,
              ),
            t("variationOrders.client.saved"),
          )
        : await run(
            () =>
              variationOrdersApi.withdrawClientConfirmation(
                projectId,
                order.id,
                reason.trim(),
                order.rowVersion,
              ),
            t("variationOrders.client.withdrawn"),
          );
    if (ok) setDialog(null);
  };

  return (
    <div className="space-y-2 rounded-md border p-3 text-sm" data-testid="vo-client-confirmation">
      <p className={order.clientConfirmedOn ? "" : "text-muted-foreground"}>
        {order.clientConfirmedOn
          ? t("variationOrders.client.confirmed", {
              date: formatDate(order.clientConfirmedOn, lang),
              name: order.clientConfirmedByName ?? "",
            })
          : t("variationOrders.client.missing")}
      </p>
      <div className="flex flex-wrap gap-2">
        {order.clientConfirmedOn ? (
          <Button type="button" variant="outline" size="sm" onClick={() => void download()}>
            <Download className="mr-2 h-4 w-4" />
            {t("variationOrders.client.download")}
          </Button>
        ) : null}
        {canRecord ? (
          <Button
            type="button"
            variant={order.clientConfirmedOn ? "outline" : "default"}
            size="sm"
            disabled={busy}
            onClick={() => open("record")}
          >
            {t(
              order.clientConfirmedOn
                ? "variationOrders.client.recordAgain"
                : "variationOrders.client.record",
            )}
          </Button>
        ) : null}
        {canRecord && order.clientConfirmedOn ? (
          <Button
            type="button"
            variant="outline"
            size="sm"
            disabled={busy}
            onClick={() => open("withdraw")}
          >
            {t("variationOrders.client.withdraw")}
          </Button>
        ) : null}
      </div>
      {downloadError ? (
        <p role="alert" className="text-danger-strong">
          {downloadError}
        </p>
      ) : null}

      <Dialog open={dialog !== null} onOpenChange={(next) => !next && setDialog(null)}>
        <DialogContent>
          <DialogHeader>
            <DialogTitle>
              {t(
                dialog === "withdraw"
                  ? "variationOrders.client.withdraw"
                  : "variationOrders.client.record",
              )}
            </DialogTitle>
            <DialogDescription>
              {t(
                dialog === "withdraw"
                  ? "variationOrders.client.withdrawHint"
                  : "variationOrders.client.recordHint",
              )}
            </DialogDescription>
          </DialogHeader>
          <form className="space-y-3" onSubmit={(event) => void submit(event)}>
            {dialog === "withdraw" ? (
              <>
                <div className="space-y-1.5">
                  <Label htmlFor="vo-client-reason">{t("variationOrders.client.reason")}</Label>
                  <Textarea
                    id="vo-client-reason"
                    value={reason}
                    maxLength={1000}
                    required
                    onChange={(event) => setReason(event.target.value)}
                  />
                </div>
              </>
            ) : (
              <>
                <div className="space-y-1.5">
                  <Label htmlFor="vo-client-date">{t("variationOrders.client.date")}</Label>
                  <Input
                    id="vo-client-date"
                    type="date"
                    value={confirmedOn}
                    max={todayIsoDate()}
                    required
                    onChange={(event) => setConfirmedOn(event.target.value)}
                  />
                </div>
                <div className="space-y-1.5">
                  <Label htmlFor="vo-client-file">{t("variationOrders.client.file")}</Label>
                  <Input
                    id="vo-client-file"
                    type="file"
                    required
                    onChange={(event) => setFile(event.target.files?.[0] ?? null)}
                  />
                </div>
              </>
            )}
            {error ? (
              <p role="alert" className="text-sm text-danger-strong">
                {error}
              </p>
            ) : null}
            <DialogFooter>
              <Button type="button" variant="outline" onClick={() => setDialog(null)}>
                {t("common.cancel")}
              </Button>
              <Button
                type="submit"
                disabled={
                  busy ||
                  (dialog === "withdraw"
                    ? reason.trim().length < MIN_REASON_LENGTH
                    : !file || !confirmedOn)
                }
              >
                {t("common.confirm")}
              </Button>
            </DialogFooter>
          </form>
        </DialogContent>
      </Dialog>
    </div>
  );
}
