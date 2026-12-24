import { History } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { type ContractTimelineEvent } from "@/services/adminApi";
import { formatDateTime } from "@/lib/displaySettings";
import { PersonChip } from "@/components/admin/PersonChip";

export const TimelineTab = ({ events }: { events: ContractTimelineEvent[] }) => {
  const { t } = useI18n();
  const actionKeys: Record<string, string> = {
    "contract.create": "contracts.timeline.action.create",
    "contract.care.create": "contracts.timeline.action.careCreate",
    "contract.update": "contracts.timeline.action.update",
    "contract.delete": "contracts.timeline.action.delete",
    "contract.transition": "contracts.timeline.action.transition",
    "contract.settle": "contracts.timeline.action.settle",
    "contract.boq_lines_removed": "contracts.timeline.action.boqLinesRemoved",
    "contract.liquidate": "contracts.timeline.action.liquidate",
    "contract.designProject.ensure": "contracts.timeline.action.designProjectEnsure",
    "contract.milestone.status": "contracts.timeline.action.milestoneStatus",
    "contract.vo.create": "contracts.timeline.action.voCreate",
    "contract.vo.update": "contracts.timeline.action.voUpdate",
    "contract.vo.submit": "contracts.timeline.action.voSubmit",
    "contract.vo.approve": "contracts.timeline.action.voApprove",
    "contract.vo.reject": "contracts.timeline.action.voReject",
    "contract.vo.delete": "contracts.timeline.action.voDelete",
    "contract.vo.archive": "contracts.timeline.action.voArchive",
    "contract.vo.restore": "contracts.timeline.action.voRestore",
    "contract.vo.purge": "contracts.timeline.action.voPurge",
    "contract.attachment.create": "contracts.timeline.action.attachmentCreate",
    "contract.attachment.delete": "contracts.timeline.action.attachmentDelete",
    "contract.review-submit": "contracts.timeline.action.reviewSubmit",
    "contract.review-approve": "contracts.timeline.action.reviewApprove",
    "contract.review-reject": "contracts.timeline.action.reviewReject",
    "contract.activate-with-legal": "contracts.timeline.action.activateWithLegal",
    "contract.cancel-signed": "contracts.timeline.action.cancelSigned",
    "contract.link-quote": "contracts.timeline.action.linkQuote",
    "contract.milestone.schedule": "contracts.timeline.action.milestoneSchedule",
    "contract.payment_demand.sent": "contracts.timeline.action.paymentDemandSent",
    "contract.reminder.schedule": "contracts.timeline.action.reminderSchedule",
    "contract.reminder.cancel": "contracts.timeline.action.reminderCancel",
    "contract.boq-ceiling-record-dropped": "contracts.timeline.action.boqCeilingDropped",
    "finance.receipt.record": "contracts.timeline.action.receiptRecord",
    "finance.receipt.verify": "contracts.timeline.action.receiptVerify",
    "finance.receipt.reverse": "contracts.timeline.action.receiptReverse",
  };
  // The audit message is for operators; only the reason someone typed belongs on screen.
  const reasonMarkers: Record<string, string> = {
    "contract.review-approve": " Lý do: ",
    "contract.review-reject": " Lý do: ",
    "contract.cancel-signed": " cancelled: ",
  };
  const reasonOf = (ev: ContractTimelineEvent) => {
    const marker = reasonMarkers[ev.action];
    const at = marker ? (ev.message?.indexOf(marker) ?? -1) : -1;
    return at < 0 ? null : ev.message!.slice(at + marker.length);
  };
  if (events.length === 0) {
    return (
      <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
        {t("contracts.timeline.empty")}
      </div>
    );
  }
  return (
    <ol className="space-y-3">
      {events.map((ev) => (
        <li
          key={ev.id}
          className="erp-surface flex gap-3 rounded-xl border border-border bg-card p-3.5"
        >
          <div className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg bg-info-soft text-info-strong ring-1 ring-info/30">
            <History className="h-4 w-4" />
          </div>
          <div className="min-w-0">
            <div className="flex flex-wrap items-baseline gap-x-2 text-sm">
              <span className="font-semibold text-foreground">
                {actionKeys[ev.action] ? t(actionKeys[ev.action]) : ev.action}
              </span>
              <span className="font-mono text-xs tabular-nums text-muted-foreground">
                {formatDateTime(ev.occurredAt)}
              </span>
            </div>
            {reasonOf(ev) ? (
              <p className="mt-0.5 break-words text-sm text-foreground">
                {t("contracts.timeline.reason", { reason: reasonOf(ev)! })}
              </p>
            ) : !actionKeys[ev.action] && ev.message ? (
              <p className="mt-0.5 text-sm text-foreground">{ev.message}</p>
            ) : null}
            {ev.userName ? (
              <div className="mt-1.5 flex items-center gap-1.5 text-xs text-muted-foreground">
                <span>{t("contracts.timeline.by")}:</span>
                <PersonChip name={ev.userName} size="xs" />
              </div>
            ) : null}
          </div>
        </li>
      ))}
    </ol>
  );
};
