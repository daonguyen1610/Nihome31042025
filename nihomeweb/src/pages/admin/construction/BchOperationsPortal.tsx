import { useSearchParams } from "react-router-dom";
import { PageEmpty } from "@/components/PageState";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { ResourceRequestsPanel } from "./BchResourceRequestsPage";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { BchWorkspaceShell, useBchTab } from "./BchWorkspaceShell";
import { RollingPlanPanel } from "./RollingPlanPanel";
import { SiteDiaryPanel } from "./SiteDiaryPage";
import { SitePreparationPanel } from "./SitePreparationPanel";
import { SitePaymentsPanel } from "./SitePaymentsPanel";

export function BchOperationsPortal() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [searchParams] = useSearchParams();
  const active = useBchTab("operations");

  const resourceId = Number(searchParams.get("resourceId"));
  const showsResource =
    active === "resources" &&
    has(ADMIN_PERMS.constructionResourceRequests) &&
    Number.isSafeInteger(resourceId) &&
    resourceId > 0;
  const backParams = new URLSearchParams(searchParams);
  backParams.delete("resourceId");
  backParams.set("tab", "resources");
  backParams.set("browse", "1");

  return (
    <BchWorkspaceShell
      section="operations"
      title={t("construction.bch.operations.title")}
      description={t("construction.bch.operations.description")}
      recordView={
        showsResource
          ? ({ projectId }, projectLabel) =>
              projectId != null && (
                <ResourceRequestsPanel
                  key={projectId + "-" + resourceId}
                  projectId={projectId}
                  scope="execute"
                  detail={{ backUrl: `?${backParams.toString()}`, projectLabel }}
                />
              )
          : undefined
      }
      testId="bch-resource-page"
      touchFriendly
      showProjectPickerInBrowse={active === "payments"}
      paymentProjects={active === "payments" && !has(ADMIN_PERMS.operationalProjects)}
    >
      {({ projectId, designProjectId, browse }) => {
        if (active === "payments") {
          return projectId == null ? (
            <PageEmpty message={t("construction.common.selectProject")} />
          ) : (
            <SitePaymentsPanel key={projectId} projectId={projectId} />
          );
        }
        if (active === "organization") {
          return browse || projectId == null ? (
            <ConstructionRegisterList register="projects" projectId={projectId} />
          ) : (
            <SitePreparationPanel key={projectId} projectId={projectId} kind="site-organization" />
          );
        }
        if (active === "resources") {
          return browse || projectId == null ? (
            <ConstructionRegisterList register="resources" projectId={projectId} />
          ) : (
            <ResourceRequestsPanel projectId={projectId} scope="execute" />
          );
        }
        if (active === "diary") {
          return (
            <SiteDiaryPanel designProjectId={designProjectId} operationalProjectId={projectId} />
          );
        }
        return browse || projectId == null ? (
          <ConstructionRegisterList register="rollingPlan" projectId={projectId} />
        ) : (
          <RollingPlanPanel projectId={projectId} />
        );
      }}
    </BchWorkspaceShell>
  );
}
