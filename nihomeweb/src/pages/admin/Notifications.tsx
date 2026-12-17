import { useEffect, useMemo } from "react";
import type { KeyboardEvent, MouseEvent } from "react";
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

  const handleItemKeyDown = (
    event: KeyboardEvent<HTMLDivElement>,
    notification: NotificationDto,
  ) => {
    if (event.key !== "Enter" && event.key !== " ") return;
    event.preventDefault();
    handleItemClick(notification);
  };

  const handleDelete = (event: MouseEvent<HTMLButtonElement>, id: number) => {
    event.stopPropagation();
    void dispatch(removeNotification(id));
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

        <section className="overflow-hidden rounded-xl border border-border/80 bg-card shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]">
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
              <div className="divide-y">
                {items.map((notification) => {
                  const Icon = moduleIcon(notification);

                  return (
                    <div
                      key={notification.id}
                      role="button"
                      tabIndex={0}
                      onClick={() => handleItemClick(notification)}
                      onKeyDown={(event) => handleItemKeyDown(event, notification)}
                      className={cn(
                        "group grid cursor-pointer grid-cols-[2rem_2.25rem_minmax(0,1fr)_auto] gap-3 px-4 py-4 text-left outline-none transition hover:bg-slate-50/90 focus-visible:bg-slate-50/90 focus-visible:ring-2 focus-visible:ring-ring md:px-5",
                        !notification.isRead && "border-l-[3px] border-l-blue-500 bg-blue-50/35",
                      )}
                    >
                      <span onClick={(e) => e.stopPropagation()} className="mt-1">
                        <Checkbox
                          checked={selectedIds.has(notification.id)}
                          onCheckedChange={(v) => toggleOne(notification.id, v === true)}
                          aria-label={`${t("common.selectItem")} · ${t(notification.title)}`}
                        />
                      </span>
                      <span
                        className={cn(
                          "mt-0.5 flex h-9 w-9 items-center justify-center rounded-full ring-1 ring-inset",
                          notification.isRead
                            ? "bg-slate-100 text-slate-500 ring-slate-200/80"
                            : "bg-blue-100/80 text-blue-700 ring-blue-200/80",
                        )}
                      >
                        <Icon className="h-4 w-4" />
                      </span>
                      <span className="min-w-0">
                        <span className="flex items-start gap-2">
                          {!notification.isRead ? (
                            <span className="mt-1.5 h-2 w-2 shrink-0 rounded-full bg-info" />
                          ) : null}
                          <span
                            className={cn(
                              "min-w-0 text-sm leading-snug",
                              notification.isRead
                                ? "font-medium text-muted-foreground"
                                : "font-semibold text-foreground",
                            )}
                          >
                            {t(notification.title)}
                          </span>
                        </span>
                        {notification.body ? (
                          <span className="mt-1 block text-sm leading-relaxed text-muted-foreground">
                            {notificationBodyText(notification.body)}
                          </span>
                        ) : null}
                        <span className="mt-2 block text-xs text-muted-foreground md:hidden">
                          {formatRelativeTime(notification.createdAt)}
                        </span>
                      </span>
                      <span className="mt-0.5 flex items-start gap-1">
                        <span className="hidden whitespace-nowrap text-xs text-muted-foreground md:block">
                          {formatRelativeTime(notification.createdAt)}
                        </span>
                        <button
                          type="button"
                          aria-label={t("notify.delete")}
                          onClick={(event) => handleDelete(event, notification.id)}
                          onKeyDown={(event) => {
                            if (event.key === "Enter" || event.key === " ") {
                              event.stopPropagation();
                            }
                          }}
                          className="rounded-md p-2 text-muted-foreground transition hover:bg-destructive/10 hover:text-destructive focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring md:opacity-0 md:group-hover:opacity-100 md:focus-visible:opacity-100"
                        >
                          <Trash2 className="h-4 w-4" />
                        </button>
                      </span>
                    </div>
                  );
                })}
              </div>
            </>
          )}
        </section>

        {items.length > 0 && hasMore ? (
          <div className="flex justify-center">
            <Button type="button" variant="outline" onClick={handleLoadMore} disabled={loading}>
              {loading ? <Loader2 className="h-4 w-4 animate-spin" /> : null}
              {t("notify.loadMore")}
            </Button>
          </div>
        ) : null}
      </div>
    </AdminLayout>
  );
};

export default Notifications;
