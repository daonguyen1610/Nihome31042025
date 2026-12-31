import { useSyncExternalStore } from "react";
import { useSearchParams } from "react-router-dom";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { AcceptanceRecordsPanel } from "./AcceptanceRecordsPage";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionWorkspaceShell } from "./ConstructionWorkspaceShell";
import { HseViolationsPanel } from "./HseViolationsPage";
import { PunchListPanel } from "./PunchListPage";
import { ProjectPhotos } from "./OfflinePunch";
import { QaQcDossiersPanel } from "./QaQcWorkspacePage";

type Tab = "dossiers" | "punchlist" | "acceptance" | "hse";

const finePointer = "(pointer: fine)";

export function BchQaQcPortal() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const listFirst = useSyncExternalStore(
    (notify) => {
      const media = window.matchMedia(finePointer);
      media.addEventListener("change", notify);
      return () => media.removeEventListener("change", notify);
    },
    () => window.matchMedia(finePointer).matches,
  );

  const allowed: { value: Tab; label: string }[] = [];
  if (has(ADMIN_PERMS.constructionQaQc))
    allowed.push({ value: "dossiers", label: t("nav.constructionQaQc") });
  if (has(ADMIN_PERMS.constructionPunch))
    allowed.push({ value: "punchlist", label: t("nav.constructionPunch") });
  if (has(ADMIN_PERMS.constructionAcceptance))
    allowed.push({ value: "acceptance", label: t("nav.constructionAcceptance") });
  if (has(ADMIN_PERMS.constructionHse))
    allowed.push({ value: "hse", label: t("nav.constructionHse") });

  const requested = searchParams.get("tab") as Tab | null;
  const active =
    requested && allowed.some((tab) => tab.value === requested) ? requested : allowed[0]?.value;

  const changeTab = (value: string) =>
    setSearchParams(
      (current) => {
        const next = new URLSearchParams(current);
        next.set("tab", value);
        // A filter opened from the home page belongs to the tab it was opened on.
        next.delete("overdue");
        next.delete("status");
        return next;
      },
      { replace: true },
    );

  return (
    <ConstructionWorkspaceShell
      title={t("construction.bch.qaQc.title")}
      description={t("construction.bch.qaQc.description")}
      testId="qa-qc-page"
      touchFriendly
    >
      {({ projectId: operationalProjectId, label, designProjectId, designProjects, browse }) => {
        const effectiveDesignProjectId = designProjectId ?? designProjects[0]?.id ?? null;
        const photos = label && has(ADMIN_PERMS.constructionPunchManage) && (
          <ProjectPhotos key={operationalProjectId} projectId={operationalProjectId} name={label} />
        );
        const list = (
          <PunchListPanel
            key="punchlist"
            designProjectId={effectiveDesignProjectId}
            designProjects={designProjects}
            operationalProjectId={operationalProjectId}
            scope="execute"
          />
        );
        return (
          <Tabs value={active} onValueChange={changeTab} className="space-y-4">
            <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
              {allowed.map((tab) => (
                <TabsTrigger key={tab.value} value={tab.value}>
                  {tab.label}
                </TabsTrigger>
              ))}
            </ScrollableTabsList>
            {has(ADMIN_PERMS.constructionQaQc) && (
              <TabsContent value="dossiers">
                {browse || operationalProjectId == null ? (
                  <ConstructionRegisterList register="dossiers" projectId={operationalProjectId} />
                ) : (
                  <QaQcDossiersPanel projectId={operationalProjectId} scope="execute" />
                )}
              </TabsContent>
            )}
            {has(ADMIN_PERMS.constructionPunch) && (
              <TabsContent value="punchlist">
                {listFirst ? [list, photos] : [photos, list]}
              </TabsContent>
            )}
            {has(ADMIN_PERMS.constructionAcceptance) && (
              <TabsContent value="acceptance">
                <AcceptanceRecordsPanel
                  designProjectId={effectiveDesignProjectId}
                  designProjects={designProjects}
                  operationalProjectId={operationalProjectId}
                  scope="execute"
                />
              </TabsContent>
            )}
            {has(ADMIN_PERMS.constructionHse) && (
              <TabsContent value="hse">
                {browse || operationalProjectId == null ? (
                  <ConstructionRegisterList register="hse" projectId={operationalProjectId} />
                ) : (
                  <HseViolationsPanel projectId={operationalProjectId} scope="execute" />
                )}
              </TabsContent>
            )}
          </Tabs>
        );
      }}
    </ConstructionWorkspaceShell>
  );
}
