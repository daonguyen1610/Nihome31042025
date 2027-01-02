import { useI18n } from "@/lib/i18n";
import { BchWorkspaceShell } from "./BchWorkspaceShell";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { HseViolationsPanel } from "./HseViolationsPage";

export function BchSafetyPage() {
  const { t } = useI18n();

  return (
    <BchWorkspaceShell
      section="safety"
      title={t("construction.cm.area.safety")}
      description={t("construction.bch.safety.description")}
      testId="bch-safety-page"
      touchFriendly
    >
      {({ projectId, browse }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList register="hse" projectId={projectId} />
        ) : (
          <HseViolationsPanel projectId={projectId} scope="execute" />
        )
      }
    </BchWorkspaceShell>
  );
}
