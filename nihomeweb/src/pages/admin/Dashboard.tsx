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
import { visibleBlocks } from "@/components/admin/dashboard/workTiles";
import { useI18n } from "@/lib/i18n";
import { getCurrentUser } from "@/lib/auth";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";

const Dashboard = () => {
  const { t } = useI18n();
  const user = getCurrentUser();
  const { has } = usePermissions();
  const blocks = visibleBlocks(has);

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("dash.overview")}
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

        <div className="flex flex-wrap gap-5 [&>*]:min-w-0 [&>*]:basis-full [&>[data-compact]]:grow [&>[data-compact]]:basis-96">
          {blocks.map((block) => {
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
                  showEmpty={blocks.length === 1}
                />
              );
            }
            if (block.id === "attention") return <AttentionPanel key={block.id} />;
            return <RecruitmentPanel key={block.id} block={block} />;
          })}
        </div>
        {has(ADMIN_PERMS.activityLog) && <ActivityPanel />}
      </div>
    </AdminLayout>
  );
};

export default Dashboard;
