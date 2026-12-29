import { TriangleAlert } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { formatDate, formatMoney } from "@/lib/displaySettings";
import type { CmMailPreview, CmVariationOrder } from "@/services/admin/cmScheduleApi";
import { Label } from "@/components/ui/label";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogTitle,
  DialogDescription,
  DialogHeader,
  DialogFooter,
} from "@/components/ui/dialog";

export const NO_VO = "none";

function orderLabel(order: CmVariationOrder) {
  return [order.code, order.title, order.contractNumber].join(" · ");
}

function ConfirmationWarning() {
  const { t } = useI18n();
  return (
    <p
      role="status"
      className="flex items-start gap-2 rounded-md bg-warning-soft p-2 text-sm text-warning-strong"
    >
      <TriangleAlert aria-hidden className="mt-0.5 size-4 shrink-0" />
      {t("cmSchedule.confirmationMissing")}
    </p>
  );
}

export function OrderSummary({
  order,
  scheduleVersion,
  preparationVersion,
}: {
  order: CmVariationOrder;
  scheduleVersion?: number;
  preparationVersion?: number;
}) {
  const { t, lang } = useI18n();
  const schedules = order.scheduleVersions.filter((x) => x !== scheduleVersion);
  const preparations = order.preparationVersions.filter((x) => x !== preparationVersion);
  return (
    <div className="space-y-1 text-sm [overflow-wrap:anywhere]">
      <p className="font-medium">{orderLabel(order)}</p>
      <p>
        {t("cmSchedule.voValue", { value: formatMoney(order.value) })}
        {order.approvedAt && (
          <> · {t("cmSchedule.voApproved", { date: formatDate(order.approvedAt, lang) })}</>
        )}
      </p>
      {order.clientConfirmationMissing ? (
        <ConfirmationWarning />
      ) : (
        <p>
          {order.clientConfirmedOn
            ? t("cmChange.confirmed", {
                date: formatDate(order.clientConfirmedOn, lang, { timeZone: "UTC" }),
              })
            : t("cmChange.noConfirmation")}
        </p>
      )}
      {schedules.length > 0 && (
        <p>{t("cmChange.scheduleVersions", { versions: schedules.join(", ") })}</p>
      )}
      {preparations.length > 0 && (
        <p>{t("cmChange.preparationVersions", { versions: preparations.join(", ") })}</p>
      )}
    </div>
  );
}

export function OrderPicker({
  id,
  orders,
  value,
  onChange,
  hint,
}: {
  id: string;
  orders: CmVariationOrder[];
  value: string;
  onChange: (value: string) => void;
  hint: string;
}) {
  const { t } = useI18n();
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{t("cmSchedule.variationOrder")}</Label>
      <Select value={value} onValueChange={onChange}>
        <SelectTrigger id={id} aria-describedby={id + "-hint"} className="w-full">
          <SelectValue />
        </SelectTrigger>
        <SelectContent>
          <SelectItem value={NO_VO}>{t("cmSchedule.noVo")}</SelectItem>
          {orders.map((order) => (
            <SelectItem key={order.id} value={String(order.id)}>
              {orderLabel(order)}
            </SelectItem>
          ))}
        </SelectContent>
      </Select>
      <p id={id + "-hint"} className="text-sm text-muted-foreground">
        {hint}
      </p>
      {orders.find((x) => String(x.id) === value)?.clientConfirmationMissing && (
        <ConfirmationWarning />
      )}
    </div>
  );
}

export function ApprovalPreview({
  preview,
  title,
  busy,
  error,
  close,
  submit,
}: {
  preview: CmMailPreview;
  title: string;
  busy: boolean;
  error: string | null;
  close: () => void;
  submit: () => void;
}) {
  const { t } = useI18n();
  return (
    <Dialog open onOpenChange={(open) => !open && !busy && close()}>
      <DialogContent className="max-h-[calc(100dvh-2rem)] grid-rows-[auto_minmax(0,1fr)_auto] overflow-hidden sm:max-w-3xl">
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription>{t("cmSchedule.emailPreviewHint")}</DialogDescription>
        </DialogHeader>
        <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain pr-1 [overflow-wrap:anywhere]">
          {preview.emails.map((email) => (
            <div key={email.toEmail} className="space-y-2">
              <p>{email.toEmail}</p>
              {!!email.ccEmails?.length && (
                <p>{t("approvalQueue.queue.cc", { emails: email.ccEmails.join(", ") })}</p>
              )}
              <p className="font-medium">{email.subject}</p>
              <iframe
                className="h-[32rem] w-full border"
                sandbox=""
                title={title}
                srcDoc={email.body}
              />
            </div>
          ))}
          {preview.emailEnabled === false && (
            <p role="status">{t("approvalEmail.disabledNotice")}</p>
          )}
        </div>
        <DialogFooter className="flex-col sm:flex-col sm:items-end [overflow-wrap:anywhere]">
          {error && (
            <p role="alert" className="w-full text-sm text-destructive">
              {error}
            </p>
          )}
          <Button disabled={busy} onClick={submit}>
            {title}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
