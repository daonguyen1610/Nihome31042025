import { useEffect, useState } from "react";
import { Badge } from "@/components/ui/badge";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import {
  approvalDelegationsApi,
  type ApprovalDelegationRecordUse,
} from "@/services/admin/approvalDelegationsApi";

/** Shown next to the decide buttons when the user decides for an away approver. */
export function OnBehalfBadge({ name }: { name: string | null }) {
  const { t } = useI18n();
  if (!name) return null;
  return (
    <Badge variant="outline" className="self-center">
      {t("delegation.onBehalfOf", { name })}
    </Badge>
  );
}

/**
 * The "duyệt thay" decisions of one record: who decided, for whom, what and when. Shows nothing
 * when a delegate never decided it. `version` reloads the list after the record changes.
 */
export function DelegatedDecisionHistory({
  source,
  recordId,
  version,
  className,
}: {
  source: string;
  recordId: number;
  version?: string | number | null;
  className?: string;
}) {
  const { t, lang } = useI18n();
  const [uses, setUses] = useState<ApprovalDelegationRecordUse[]>([]);

  useEffect(() => {
    let cancelled = false;
    approvalDelegationsApi
      .uses(source, recordId)
      .then((response) => {
        if (!cancelled) setUses(response.data);
      })
      .catch(() => {
        if (!cancelled) setUses([]);
      });
    return () => {
      cancelled = true;
    };
  }, [source, recordId, version]);

  if (uses.length === 0) return null;
  const isComplaint = source === "Complaint";
  return (
    <section
      aria-label={t(isComplaint ? "complaints.handledOnBehalfTitle" : "delegation.history.title")}
      className={`text-sm text-muted-foreground ${className ?? ""}`}
    >
      <ul className="space-y-1">
        {uses.map((use) => (
          <li key={`${use.decidedAt}-${use.action}`}>
            {t(isComplaint ? "complaints.handledOnBehalf" : "delegation.decidedOnBehalf", {
              delegate: use.delegateName,
              delegator: use.delegatorName,
            })}
            {" · "}
            {t(`delegation.action.${use.action}`)}
            {" · "}
            {formatDate(use.decidedAt, lang)}
          </li>
        ))}
      </ul>
    </section>
  );
}
