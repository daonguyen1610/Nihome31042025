import { useCallback, useEffect, useState } from "react";
import { RefreshCw, RotateCcw } from "lucide-react";
import { RecordName, RegisterTable, RowButton } from "@/components/admin/RegisterTable";
import { PageError, TableSkeleton } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { adminApi } from "@/services/adminApi";
import type { DriveFolderAccessItem } from "@/services/admin/types/content";

/** Folder permissions on Drive that the system could not give or take back, with the next step. */
export default function DriveFolderAccessList({
  canManage,
  reloadKey,
}: {
  canManage: boolean;
  reloadKey: number;
}) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [items, setItems] = useState<DriveFolderAccessItem[] | null>(null);
  const [failed, setFailed] = useState(false);

  const load = useCallback(async () => {
    setFailed(false);
    try {
      const { data } = await adminApi.getDriveFolderAccess();
      setItems(data);
    } catch {
      setFailed(true);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load, reloadKey]);

  const retry = async (item: DriveFolderAccessItem) => {
    try {
      await adminApi.retryDriveFolderAccess(item.id);
      toast({ title: t("settings.drive.folderAccess.retried") });
      await load();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error) || t("settings.drive.folderAccess.retryError"),
        variant: "destructive",
      });
    }
  };

  const title = t("settings.drive.folderAccess.title");
  return (
    <div className="space-y-2">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="text-sm font-semibold text-foreground">{title}</h3>
        <Button type="button" variant="ghost" size="sm" onClick={() => void load()}>
          <RefreshCw className="mr-1.5 h-4 w-4" />
          {t("common.refresh")}
        </Button>
      </div>
      {failed ? (
        <PageError
          message={t("settings.drive.folderAccess.loadError")}
          onRetry={() => void load()}
        />
      ) : items === null ? (
        <TableSkeleton rows={2} columns={4} />
      ) : (
        <div className="rounded-md border border-border">
          <RegisterTable
            label={title}
            rows={items}
            emptyMessage={t("settings.drive.folderAccess.empty")}
            columns={[
              {
                header: t("settings.drive.folderAccess.column.person"),
                className: "md:w-1/5",
                cell: (item) => <RecordName title={item.userName} meta={[item.email]} />,
              },
              {
                header: t("settings.drive.folderAccess.column.folder"),
                cell: (item) => (
                  <>
                    <span className="block text-xs">
                      <span className="font-mono">{item.projectCode}</span> · {item.projectName}
                    </span>
                    {item.folderLink ? (
                      <a
                        className="break-all text-primary underline-offset-4 hover:underline"
                        href={item.folderLink}
                        target="_blank"
                        rel="noopener noreferrer"
                      >
                        {item.folderPath}
                      </a>
                    ) : (
                      <span className="break-all">{item.folderPath}</span>
                    )}
                  </>
                ),
              },
              {
                header: t("settings.drive.folderAccess.column.reason"),
                className: "md:w-2/5",
                cell: (item) => (
                  <>
                    <span className="block font-medium">
                      {t(`settings.drive.folderAccess.reason.${item.reason}`)}
                    </span>
                    <span className="mt-1 block text-xs text-muted-foreground">
                      {t(`settings.drive.folderAccess.next.${item.reason}`)}
                    </span>
                  </>
                ),
              },
              ...(canManage && items.some((item) => item.canRetry)
                ? [
                    {
                      header: t("common.actions"),
                      cell: (item: DriveFolderAccessItem) =>
                        item.canRetry && (
                          <RowButton
                            icon={RotateCcw}
                            label={t("settings.drive.folderAccess.retry")}
                            onClick={() => void retry(item)}
                          />
                        ),
                    },
                  ]
                : []),
            ]}
          />
        </div>
      )}
    </div>
  );
}
