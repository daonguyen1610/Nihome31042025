import { useState } from "react";
import { useI18n } from "@/lib/i18n";
import { BchWorkspaceShell, useBchTab } from "./BchWorkspaceShell";
import { CmScheduleWorkspace } from "./CmScheduleWorkspace";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { ConstructionTasksPanel } from "./ConstructionTasksPage";
import { ScheduleExtensionsContent } from "./ScheduleExtensionsPage";

export function BchSchedulePage() {
  const { t } = useI18n();
  const active = useBchTab("schedule");
  const [scheduleVersion, setScheduleVersion] = useState(0);
  const onChanged = () => setScheduleVersion((version) => version + 1);

  const extensions = active === "scheduleExtensions";

  return (
    <BchWorkspaceShell
      section="schedule"
      title={t("nav.constructionProgress")}
      description={t(extensions ? "scheduleExtension.description" : "cmAreas.scheduleGuideSite")}
      testId={extensions ? "schedule-extensions-page" : "bch-schedule-page"}
      touchFriendly
    >
      {(scope) => {
        const { projectId, designProjectId, designProjects, browse } = scope;
        if (extensions) return <ScheduleExtensionsContent {...scope} />;
        return projectId == null || browse ? (
          <ConstructionRegisterList register="projects" projectId={projectId} />
        ) : (
          <div key={projectId} className="space-y-5">
            <ConstructionTasksPanel
              designProjectId={designProjectId}
              designProjects={designProjects}
              operationalProjectId={projectId}
              scope={active === "plan" ? "review" : "execute"}
              scheduleVersion={scheduleVersion}
              onChanged={onChanged}
            />
            <CmScheduleWorkspace
              projectId={projectId}
              mode={active === "plan" ? "plan" : "control"}
              scheduleVersion={scheduleVersion}
              onChanged={onChanged}
            />
          </div>
        );
      }}
    </BchWorkspaceShell>
  );
}
