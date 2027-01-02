import { useSyncExternalStore } from "react";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { AcceptanceRecordsPanel } from "./AcceptanceRecordsPage";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { BchWorkspaceShell, useBchTab } from "./BchWorkspaceShell";
import { useMaterialSamplesWorkspace } from "./MaterialSamplesPage";
import { SiteSubmittalsContent } from "./SiteSubmittalsPage";
import { RfisContent } from "./RfisPage";
import { PunchListPanel } from "./PunchListPage";
import { ProjectPhotos } from "./OfflinePunch";
import { QaQcDossiersPanel } from "./QaQcWorkspacePage";

const finePointer = "(pointer: fine)";

export function BchQaQcPortal() {
  const { t } = useI18n();
  const { has } = usePermissions();
  const active = useBchTab("quality");
  const materialSamples = useMaterialSamplesWorkspace();
  const listFirst = useSyncExternalStore(
    (notify) => {
      const media = window.matchMedia(finePointer);
      media.addEventListener("change", notify);
      return () => media.removeEventListener("change", notify);
    },
    () => window.matchMedia(finePointer).matches,
  );

  const materialTab = active === "materialSamples";
  const pages: Record<string, { testId: string; description: string }> = {
    materialSamples: {
      testId: "material-samples-page",
      description: "materialSamples.description",
    },
    siteSubmittals: { testId: "site-submittals-page", description: "siteSubmittals.description" },
    rfis: { testId: "rfis-page", description: "rfis.description" },
  };
  const page = active ? pages[active] : undefined;

  return (
    <BchWorkspaceShell
      section="quality"
      title={t("construction.bch.quality")}
      description={t(page?.description ?? "construction.bch.qaQc.description")}
      testId={page?.testId ?? "qa-qc-page"}
      headerActions={materialTab ? materialSamples.headerActions : undefined}
      recordView={materialTab ? materialSamples.recordView : undefined}
      touchFriendly
    >
      {(scope) => {
        if (materialTab) return materialSamples.children(scope);
        if (active === "siteSubmittals") return <SiteSubmittalsContent {...scope} />;
        if (active === "rfis") return <RfisContent {...scope} />;

        const {
          projectId: operationalProjectId,
          label,
          designProjectId,
          designProjects,
          browse,
        } = scope;
        const effectiveDesignProjectId = designProjectId ?? designProjects[0]?.id ?? null;
        if (active === "dossiers") {
          return browse || operationalProjectId == null ? (
            <ConstructionRegisterList register="dossiers" projectId={operationalProjectId} />
          ) : (
            <QaQcDossiersPanel projectId={operationalProjectId} scope="execute" />
          );
        }
        if (active === "acceptance") {
          return (
            <AcceptanceRecordsPanel
              designProjectId={effectiveDesignProjectId}
              designProjects={designProjects}
              operationalProjectId={operationalProjectId}
              scope="execute"
            />
          );
        }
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
        return listFirst ? [list, photos] : [photos, list];
      }}
    </BchWorkspaceShell>
  );
}
