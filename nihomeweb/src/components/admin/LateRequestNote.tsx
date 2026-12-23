import { Clock } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import type { ResourceApprovalHistoryItem } from "@/services/admin/types/procurement";

// A request sent back is sent again later, so a note from before that no longer applies.
const SENT_BACK_STATES = ["ResourceReturned", "ReturnedForRevision", "CmRejected", "Draft"];

/** FR-052: warns that the current submission gave less notice than required, and why. */
export function LateRequestNote({ entries }: { entries?: ResourceApprovalHistoryItem[] }) {
  const { t } = useI18n();
  const states = entries?.map((entry) => entry.state) ?? [];
  const index = states.lastIndexOf("LateNotice");
  const sentBack = states.slice(index + 1).some((state) => SENT_BACK_STATES.includes(state));
  if (!entries || index < 0 || sentBack) return null;
  const note = entries[index];
  if (note.daysLeft == null || note.requiredDays == null) return null;
  return (
    <div className="min-w-0 rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-sm text-warning-strong">
      <p className="flex items-start gap-2 font-medium">
        <Clock aria-hidden="true" className="mt-0.5 h-4 w-4 shrink-0" />
        {t("procurement.request.lateNotice.title", {
          days: note.daysLeft,
          required: note.requiredDays,
        })}
      </p>
      <p className="mt-1 max-w-[75ch] whitespace-pre-wrap [overflow-wrap:anywhere]">
        {note.reason}
      </p>
    </div>
  );
}
