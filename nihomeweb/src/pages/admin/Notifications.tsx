import { useEffect, useMemo } from "react";
import { useNavigate } from "react-router-dom";
import { Bell, CheckCheck, Loader2, Trash2 } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useBulkSelection } from "@/hooks/useBulkSelection";
import { BulkActionBar } from "@/components/admin/BulkActionBar";
import {
  fetchNotifications,
  fetchUnreadCount,
  markAllNotificationsRead,
  markNotificationRead,
  removeNotification,
} from "@/store/notificationSlice";
import { useAppDispatch, useAppSelector } from "@/store";
import type { NotificationDto } from "@/services/notificationApi";
import { formatRelativeTime, moduleIcon } from "@/components/layout/notificationUtils";
import { groupNumber } from "@/lib/numberFormat";
import { notificationBodyText } from "@/lib/notificationBody";

const PAGE_SIZE = 20;

const Notifications = () => {
  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const { t } = useI18n();
  const { items, unreadCount, loading, error, loadedCount, hasMore } = useAppSelector(
    (state) => state.notifications,
  );

  useEffect(() => {
    void dispatch(fetchNotifications({ skip: 0, take: PAGE_SIZE }));
    void dispatch(fetchUnreadCount());
  }, [dispatch]);

  const handleItemClick = (notification: NotificationDto) => {
    if (!notification.isRead) {
      void dispatch(markNotificationRead(notification.id));
    }

    if (notification.linkUrl) {
      navigate(notification.linkUrl);
    }
  };

  const handleLoadMore = () => {
    void dispatch(fetchNotifications({ skip: loadedCount, take: PAGE_SIZE }));
  };

  const handleRefresh = () => {
    void dispatch(fetchNotifications({ skip: 0, take: PAGE_SIZE }));
    void dispatch(fetchUnreadCount());
  };

  const visibleIds = useMemo(() => items.map((n) => n.id), [items]);
  const {
    selectedIds,
    bulkDeleting,
    allVisibleSelected,
    someVisibleSelected,
    toggleAllVisible,
    toggleOne,
    clearSelection,
    handleBulkDelete,
  } = useBulkSelection<number>({
    visibleIds,
    deleteOne: (id) => dispatch(removeNotification(id)).unwrap(),
    onAfter: async () => {
      await dispatch(fetchUnreadCount());
    },
  });

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("notify.pageTitle")}
          count={unreadCount > 0 ? unreadCount : undefined}
          description={t("notify.unreadCount").replace("{count}", groupNumber(unreadCount))}
          actions={
            <>
              <Button type="button" variant="outline" onClick={handleRefresh} disabled={loading}>
                {loading ? (
                  <Loader2 className="h-4 w-4 animate-spin" aria-hidden />
                ) : (
                  <Bell className="h-4 w-4" aria-hidden />
                )}
                {t("notify.refresh")}
              </Button>
              <Button
                type="button"
                onClick={() => void dispatch(markAllNotificationsRead())}
                disabled={unreadCount === 0}
              >
                <CheckCheck className="h-4 w-4" aria-hidden />
                {t("notify.markAllRead")}
              </Button>
            </>
          }
        />

        <section className="overflow-hidden rounded-xl border border-border/80 bg-card erp-surface">
          {loading && items.length === 0 ? (
            <div className="p-4">
              <ListSkeleton rows={6} />
            </div>
          ) : error && items.length === 0 ? (
            <div className="p-4">
              <PageError message={t("notify.error")} onRetry={handleRefresh} />
            </div>
          ) : items.length === 0 ? (
            <div className="p-4">
              <PageEmpty message={t("notify.empty")} />
            </div>
          ) : (
            <>
              <BulkActionBar
                selectedCount={selectedIds.size}
                bulkDeleting={bulkDeleting}
                onClear={clearSelection}
                onBulkDelete={() => void handleBulkDelete()}
              />
              <div className="flex items-center gap-2 border-b bg-muted/30 px-4 py-2.5 text-xs text-muted-foreground">
                <Checkbox
                  checked={
                    allVisibleSelected ? true : someVisibleSelected ? "indeterminate" : false
                  }
                  onCheckedChange={(v) => toggleAllVisible(v === true)}
                  aria-label={t("common.selectAll")}
                />
                <span>{t("common.selectAll")}</span>
              </div>
              <ul className="divide-y">
                {items.map((notification) => {
                  const Icon = moduleIcon(notification);

                  return (
                    // The checkbox, the message and delete are siblings: no control sits
                    // inside another.
                    <li
                      key={notification.id}
                      className={cn(
                        "group flex items-start gap-3 border-l-[3px] px-3.5 py-3 transition-colors hover:bg-workspace/90 md:px-4",
                        notification.isRead ? "border-l-transparent" : "border-l-info/60",
                      )}
                    >
                      <label className="-m-3 flex shrink-0 cursor-pointer p-3">
                        <Checkbox
                          className="mt-2.5"
                          checked={selectedIds.has(notification.id)}
                          onCheckedChange={(v) => toggleOne(notification.id, v === true)}
                          aria-label={`${t("common.selectItem")} · ${t(notification.title)}`}
                        />
                      </label>
                      <button
                        type="button"
                        onClick={() => handleItemClick(notification)}
                        className="flex min-w-0 flex-1 items-start gap-3 rounded-md text-left focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
                      >
                        <span className="flex h-9 w-9 shrink-0 items-center justify-center rounded-full bg-muted text-muted-foreground">
                          <Icon className="h-4 w-4" aria-hidden />
                        </span>
                        <span className="min-w-0 flex-1">
                          <span
                            className={cn(
                              "block break-words text-sm leading-snug",
                              notification.isRead
                                ? "font-medium text-muted-foreground"
                                : "font-semibold text-foreground",
                            )}
                          >
                            {!notification.isRead && (
                              <span
                                className="mr-2 inline-block h-2 w-2 rounded-full bg-info"
                                aria-hidden
                              />
                            )}
                            {t(notification.title)}
                          </span>
                          {notification.body ? (
                            <span className="mt-1 block break-words text-sm leading-relaxed text-muted-foreground">
                              {notificationBodyText(notification.body)}
                            </span>
                          ) : null}
                          <span className="mt-1.5 block text-xs text-muted-foreground md:hidden">
                            {formatRelativeTime(notification.createdAt)}
                          </span>
                        </span>
                        <span className="hidden shrink-0 whitespace-nowrap text-xs text-muted-foreground md:block">
                          {formatRelativeTime(notification.createdAt)}
                        </span>
                      </button>
                      <button
                        type="button"
                        aria-label={t("notify.delete")}
                        onClick={() => void dispatch(removeNotification(notification.id))}
                        className="-my-1 flex h-8 w-8 shrink-0 items-center justify-center rounded-md text-muted-foreground transition hover:bg-destructive/10 hover:text-destructive focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring pointer-coarse:h-11 pointer-coarse:w-11 md:opacity-0 md:pointer-coarse:opacity-100 md:group-hover:opacity-100 md:focus-visible:opacity-100"
                      >
                        <Trash2 className="h-4 w-4" />
                      </button>
                    </li>
                  );
                })}
              </ul>
              {hasMore && (
                <div className="flex justify-center border-t border-border/80 bg-workspace/45 px-4 py-2.5">
                  <Button
                    type="button"
                    variant="outline"
                    onClick={handleLoadMore}
                    disabled={loading}
                  >
                    {loading ? <Loader2 className="h-4 w-4 animate-spin" /> : null}
                    {t("notify.loadMore")}
                  </Button>
                </div>
              )}
            </>
          )}
        </section>
      </div>
    </AdminLayout>
  );
};

export default Notifications;
