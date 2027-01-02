import { useI18n } from "@/lib/i18n";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { BchWorkspaceShell, useBchTab } from "./BchWorkspaceShell";
import { VariationOrdersContent } from "./VariationOrdersPage";
import { QsBatchesPanel } from "./QsWorkspacePage";

export function BchQsPage() {
  const { t } = useI18n();
  const active = useBchTab("commercial");
  const variations = active === "variationOrders";

  return (
    <BchWorkspaceShell
      section="commercial"
      title={t("construction.cm.area.quantityCost")}
      description={t(
        variations ? "variationOrders.description" : "construction.bch.qs.description",
      )}
      testId={variations ? "variation-orders-page" : "qs-page"}
      touchFriendly
    >
      {(scope) =>
        variations ? (
          <VariationOrdersContent {...scope} />
        ) : scope.browse || scope.projectId == null ? (
          <ConstructionRegisterList register="qs" projectId={scope.projectId} />
        ) : (
          <QsBatchesPanel projectId={scope.projectId} scope="execute" delegated={scope.delegated} />
        )
      }
    </BchWorkspaceShell>
  );
}
