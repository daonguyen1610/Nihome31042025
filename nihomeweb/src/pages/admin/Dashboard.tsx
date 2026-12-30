import { Link } from "react-router-dom";
import { Building2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { Button } from "@/components/ui/button";
import { PageHeader } from "@/components/admin/ListLayout";
import { AttentionPanel } from "@/components/admin/AttentionPanel";
import { SalesFunnelPanel } from "@/components/admin/SalesFunnelPanel";
import { ActivityPanel } from "@/components/admin/dashboard/ActivityPanel";
import { ApprovalsPanel } from "@/components/admin/dashboard/ApprovalsPanel";
import { RecruitmentPanel } from "@/components/admin/dashboard/RecruitmentPanel";
import { WorkBlock } from "@/components/admin/dashboard/WorkBlock";
import { overviewGroups } from "@/components/admin/dashboard/overviewGroups";
import { WorkOverviewPanel } from "@/components/admin/dashboard/WorkOverviewPanel";
import { visibleBlocks } from "@/components/admin/dashboard/workTiles";
import { useI18n } from "@/lib/i18n";
import { getCurrentUser } from "@/lib/auth";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";

const Dashboard = () => {
  const { t } = useI18n();
  const user = getCurrentUser();
  const { has } = usePermissions();
  // The overview already counts projects by status, so the home page drops that block (009 FR-025).
  const blocks = visibleBlocks(has).filter((block) => block.id !== "projects");
  const isOwnWork = (block: (typeof blocks)[number]) =>
    block.id === "approvals" || block.id === "attention";
  const top = blocks.filter(isOwnWork);
  const rest = blocks.filter((block) => !isOwnWork(block));

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("dash.wo.pageTitle")}
          description={user?.name ? `${t("dash.welcome")}, ${user.name}` : t("dash.welcome")}
          actions={
            has(ADMIN_PERMS.operationalProjects) && (
              <Button asChild variant="outline" className="bg-card">
                <Link to="/admin/operational-projects">
                  <Building2 /> {t("nav.operationalProjects")}
                </Link>
              </Button>
            )
          }
        />

        {renderBlocks(top)}
        <WorkOverviewPanel />
        {renderBlocks(rest)}
        {has(ADMIN_PERMS.activityLog) && <ActivityPanel />}
      </div>
    </AdminLayout>
  );

  function renderBlocks(list: typeof blocks) {
    if (!list.length) return null;
    return (
      <div className="flex flex-wrap gap-5 [&>*]:min-w-0 [&>*]:basis-full [&>[data-compact]]:grow [&>[data-compact]]:basis-96">
        {list.map((block) => {
          if ("showPanel" in block) {
            return (
              <WorkBlock key={block.id} block={block}>
                {block.showPanel && <SalesFunnelPanel />}
              </WorkBlock>
            );
          }
          if (block.id === "approvals") {
            return (
              <ApprovalsPanel
                key={block.id}
                canOpenMyWork={has(ADMIN_PERMS.workPackages)}
                showEmpty={blocks.length === 1 && overviewGroups(has).length === 0}
              />
            );
          }
          if (block.id === "attention") return <AttentionPanel key={block.id} />;
          return <RecruitmentPanel key={block.id} block={block} />;
        })}
      </div>
    );
  }
};

export default Dashboard;
