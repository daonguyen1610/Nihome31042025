import { StatusPill } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";

export function WaitingForVariationBadge({ sourceCode }: { sourceCode: string | null }) {
  const { t } = useI18n();
  return (
    <span className="inline-flex flex-wrap items-center gap-x-2 gap-y-1">
      <StatusPill tone="warning">{t("procurement.boqExcess.waitingBadge")}</StatusPill>
      {sourceCode && (
        <span className="break-words text-xs text-muted-foreground">
          {t("procurement.boqExcess.splitFrom", { code: sourceCode })}
        </span>
      )}
    </span>
  );
}
