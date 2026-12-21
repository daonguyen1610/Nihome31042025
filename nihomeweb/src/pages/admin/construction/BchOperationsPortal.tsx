import { useSearchParams } from "react-router-dom";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { ResourceRequestsPanel } from "./BchResourceRequestsPage";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";
import { RollingPlanPanel } from "./RollingPlanPanel";
import { SiteDiaryPanel } from "./SiteDiaryPage";

type Tab = "resources" | "diary" | "rollingPlan";

export function BchOperationsPortal() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();

  const canResources = has(ADMIN_PERMS.constructionResourceRequests);
  const canDiary = has(ADMIN_PERMS.constructionDiary);
  const canRollingPlan = has(ADMIN_PERMS.rollingPlans);
  const tabs: Tab[] = [
    ...(canResources ? (["resources"] as const) : []),
    ...(canDiary ? (["diary"] as const) : []),
    ...(canRollingPlan ? (["rollingPlan"] as const) : []),
  ];
  const requested = searchParams.get("tab") as Tab | null;
  const active = requested && tabs.includes(requested) ? requested : tabs[0];

  const changeTab = (value: string) =>
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.set("tab", value);
        return next;
      },
      { replace: true },
    );

  const resourceId = Number(searchParams.get("resourceId"));
  const showsResource = canResources && Number.isSafeInteger(resourceId) && resourceId > 0;
  const backParams = new URLSearchParams(searchParams);
  backParams.delete("resourceId");
  backParams.set("tab", "resources");
  backParams.set("browse", "1");

  return (
    <ConstructionWorkspaceShell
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
    >
      {({ projectId: operationalProjectId, designProjectId, browse }) => {
        return (
          <Tabs value={active} onValueChange={changeTab} className="space-y-4">
            <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
              {canResources && (
                <TabsTrigger value="resources">{t("nav.constructionResourceRequests")}</TabsTrigger>
              )}
              {canDiary && <TabsTrigger value="diary">{t("nav.constructionDiary")}</TabsTrigger>}
              {canRollingPlan && (
                <TabsTrigger value="rollingPlan">{t("nav.rollingPlans")}</TabsTrigger>
              )}
            </ScrollableTabsList>
            {canResources && (
              <TabsContent value="resources">
                {browse || operationalProjectId == null ? (
                  <ConstructionRegisterList
                    key={operationalProjectId}
                    register="resources"
                    projectId={operationalProjectId}
                  />
                ) : (
                  <ResourceRequestsPanel projectId={operationalProjectId} scope="execute" />
                )}
              </TabsContent>
            )}
            {canDiary && (
              <TabsContent value="diary">
                <SiteDiaryPanel
                  designProjectId={designProjectId}
                  operationalProjectId={operationalProjectId}
                />
              </TabsContent>
            )}
            {canRollingPlan && (
              <TabsContent value="rollingPlan">
                {browse || operationalProjectId == null ? (
                  <ConstructionRegisterList
                    key={operationalProjectId}
                    register="rollingPlan"
                    projectId={operationalProjectId}
                  />
                ) : (
                  <RollingPlanPanel projectId={operationalProjectId} />
                )}
              </TabsContent>
            )}
          </Tabs>
        );
      }}
    </ConstructionWorkspaceShell>
  );
}
