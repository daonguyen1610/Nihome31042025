import { useState } from "react";
import { Link } from "react-router-dom";
import { ApprovalRow } from "@/components/admin/approvals/PendingApprovals";
import { usePendingApprovals } from "@/components/admin/approvals/usePendingApprovals";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { useI18n } from "@/lib/i18n";
import { IfcReleaseDialog } from "@/pages/admin/design/IfcReleaseDetail";
import type { PendingApprovalItem } from "@/services/admin/myWorkApi";
import { WorkBlockCard } from "./WorkBlock";

export function ApprovalsPanel({
  canOpenMyWork,
  showEmpty,
}: {
  canOpenMyWork: boolean;
  showEmpty: boolean;
}) {
  const { t } = useI18n();
  const { data, error, loading, reload } = usePendingApprovals();
  const [dialogItem, setDialogItem] = useState<PendingApprovalItem | null>(null);

  // Stay mounted while the dialog is open: deciding the last row must not close it.
  if (!loading && !error && data?.length === 0 && !dialogItem) {
    return showEmpty ? (
      <PageEmpty
        message={t("dash.work.emptyTitle")}
        action={
          <>
            <p className="max-w-sm">{t("dash.work.emptyBody")}</p>
            <Button asChild variant="outline">
              <Link to="/admin/notifications">{t("dash.work.goNotifications")}</Link>
            </Button>
          </>
        }
      />
    ) : null;
  }

  const rows = canOpenMyWork ? data?.slice(0, 5) : data;

  return (
    <WorkBlockCard
      title={t("myWork.tab.approvals")}
      count={data?.length}
      action={
        canOpenMyWork &&
        !!rows?.length &&
        !error && (
          <Button asChild variant="ghost" size="sm">
            <Link to="/admin/my-work?tab=approvals">{t("dash.viewAll")}</Link>
          </Button>
        )
      }
    >
      {error ? (
        <div className="p-4">
          <PageError message={error} onRetry={reload} />
        </div>
      ) : rows ? (
        <ul className="divide-y divide-border/75">
          {rows.map((item) => (
            <ApprovalRow
              key={`${item.source}-${item.id}`}
              item={item}
              onOpenDialog={setDialogItem}
              showSource
              showChevron
            />
          ))}
        </ul>
      ) : (
        <div className="p-4">
          <ListSkeleton rows={3} />
        </div>
      )}
      <IfcReleaseDialog
        releaseId={dialogItem?.source === "IfcRelease" ? dialogItem.id : null}
        onClose={() => setDialogItem(null)}
        onChanged={reload}
      />
    </WorkBlockCard>
  );
}
