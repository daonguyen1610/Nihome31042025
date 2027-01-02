import { Link, useSearchParams } from "react-router-dom";
import { Button } from "@/components/ui/button";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { BchWorkspaceShell, useBchTab } from "./BchWorkspaceShell";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { HseViolationsPanel } from "./HseViolationsPage";
import { SitePreparationPanel } from "./SitePreparationPanel";

export function BchSafetyPage() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  const active = useBchTab("safety");

  return (
    <BchWorkspaceShell
      section="safety"
      title={t("construction.cm.area.safety")}
      description={t("construction.bch.safety.description")}
      testId="bch-safety-page"
      touchFriendly
      safetyProjects={!has(ADMIN_PERMS.operationalProjects)}
    >
      {({ projectId, browse }) => {
        if (browse || projectId == null) {
          if (
            active === "hse" &&
            (projectId != null || params.has("status") || params.has("violationId"))
          ) {
            return <ConstructionRegisterList register="hse" projectId={projectId} />;
          }
          return (
            <ConstructionRegisterList register="projects" projectId={projectId} safetyProjects />
          );
        }
        return active === "safetyPlan" ? (
          <SitePreparationPanel key={projectId} projectId={projectId} kind="safety-plan" />
        ) : (
          <div className="space-y-4">
            <Button variant="outline" asChild>
              <Link to="?tab=hse">{t("siteDiary.filter.allProjects")}</Link>
            </Button>
            <HseViolationsPanel projectId={projectId} scope="execute" />
          </div>
        );
      }}
    </BchWorkspaceShell>
  );
}
