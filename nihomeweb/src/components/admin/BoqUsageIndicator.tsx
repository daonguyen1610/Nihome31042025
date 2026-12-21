import { StatusPill } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";
import type { BoqUsageLevel } from "@/services/admin/types/operationalProjects";

export function BoqUsageIndicator({ level }: { level?: BoqUsageLevel | null }) {
  const { t } = useI18n();
  if (!level || level === "Normal") return null;

  return (
    <span className="mt-1 block">
      <StatusPill tone={level === "Red" ? "danger" : "warning"} className="whitespace-normal">
        {t(`procurement.request.usage.${level}`)}
      </StatusPill>
    </span>
  );
}
