import type { ResourceApprovalHistoryItem } from "@/services/admin/types/procurement";
import { formatDateTime } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";

export function ResourceApprovalHistory({
  entries,
  statusPrefix,
}: {
  entries?: ResourceApprovalHistoryItem[];
  statusPrefix: "construction.status" | "procurement.status";
}) {
  const { t } = useI18n();
  if (!entries?.length) return null;
  const statusLabel = (state: string) =>
    t(
      `${["PendingResourceSiteCheck", "PendingResourceApproval", "ResourceReturned", "ResourceApproved", "MaterialRequestSubmitted"].includes(state) ? "construction.status" : statusPrefix}.${state}`,
    );
  return (
    <details className="rounded-md border px-3 py-2 text-sm">
      <summary className="cursor-pointer font-medium">
        {t("procurement.request.detail.history")}
      </summary>
      <ul className="mt-2 space-y-2 text-muted-foreground">
        {entries.map((entry, index) => (
          <li key={`${entry.at}-${index}`}>
            <span>{statusLabel(entry.state)}</span> · {formatDateTime(entry.at)} · #{entry.userId}
            {entry.reason && <p className="break-words">{entry.reason}</p>}
          </li>
        ))}
      </ul>
    </details>
  );
}
