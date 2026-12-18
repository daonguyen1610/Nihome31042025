import { Link, useParams } from "react-router-dom";
import { ArrowLeft } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { Button } from "@/components/ui/button";
import { useI18n } from "@/lib/i18n";
import { IfcReleaseDetail } from "./design/IfcReleaseDetail";

/**
 * One IFC packet for the person it waits for. The e-mail link opens this page; "Chờ tôi duyệt"
 * opens the same content in a dialog (IfcReleaseDialog).
 */
export default function IfcReleaseApproval() {
  const { id } = useParams();
  const { t } = useI18n();
  return (
    <AdminLayout>
      <div className="mx-auto w-full max-w-3xl space-y-4" data-testid="ifc-release-page">
        <Button asChild variant="ghost" size="sm" className="-ml-2">
          <Link to="/admin/my-work">
            <ArrowLeft className="mr-1 h-4 w-4" aria-hidden />
            {t("ifcRelease.page.back")}
          </Link>
        </Button>
        <IfcReleaseDetail releaseId={Number(id)} variant="page" />
      </div>
    </AdminLayout>
  );
}
