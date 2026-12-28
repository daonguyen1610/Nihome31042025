import { useI18n } from "@/lib/i18n";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";
import { QsBatchesPanel } from "./QsWorkspacePage";

export function BchQsPage() {
  const { t } = useI18n();

  return (
    <ConstructionWorkspaceShell
      title={t("construction.bch.qs.title")}
      description={t("construction.bch.qs.description")}
      testId="qs-page"
      touchFriendly
    >
      {({ projectId, browse, delegated }) =>
        browse || projectId == null ? (
          <ConstructionRegisterList register="qs" projectId={projectId} />
        ) : (
          <QsBatchesPanel projectId={projectId} scope="execute" delegated={delegated} />
        )
      }
    </ConstructionWorkspaceShell>
  );
}
