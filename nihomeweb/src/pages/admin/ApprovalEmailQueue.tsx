import { useCallback, useEffect, useState } from "react";
import { RefreshCcw } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { PageHeader } from "@/components/admin/ListLayout";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { formatDateTime } from "@/lib/displaySettings";
import {
  adminApi,
  type ApprovalEmailQueueItem,
  type ApprovalEmailTemplate,
} from "@/services/adminApi";
import { groupNumber } from "@/lib/numberFormat";
import { cn } from "@/lib/utils";

const STATUSES = ["Pending", "Sending", "Sent", "NeedsAction"] as const;
const PAGE_SIZE = 20;
const SELECT_CLASS = "h-10 w-full rounded-md border border-input bg-background px-3 text-sm";

const QUEUE_STATUS_STYLES: Record<string, { badge: string; dot: string }> = {
  Sent: {
    badge: "border-success/50 bg-success/10 text-success-strong",
    dot: "bg-success",
  },
  Sending: {
    badge: "border-info/50 bg-info/10 text-info-strong",
    dot: "bg-info",
  },
  Pending: {
    badge: "border-warning/50 bg-warning/10 text-warning-strong",
    dot: "bg-warning",
  },
  NeedsAction: {
    badge: "border-danger/50 bg-danger/10 text-danger-strong",
    dot: "bg-danger",
  },
};

function ccEmails(item: ApprovalEmailQueueItem): string[] {
  try {
    return JSON.parse(item.ccEmailsJson) as string[];
  } catch {
    return [];
  }
}

function skippedCcNames(item: ApprovalEmailQueueItem): string[] {
  try {
    return (JSON.parse(item.skippedCcJson) as { name: string }[]).map((person) => person.name);
  } catch {
    return [];
  }
}

/** Every email the approval flows queued, with its status, so staff can see what was sent and resend a failed one. */
export default function ApprovalEmailQueue() {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has("system.settings.manage");
  const [templates, setTemplates] = useState<ApprovalEmailTemplate[]>([]);
  const [status, setStatus] = useState("");
  const [templateCode, setTemplateCode] = useState("");
  const [page, setPage] = useState(1);
  const [items, setItems] = useState<ApprovalEmailQueueItem[]>([]);
  const [total, setTotal] = useState(0);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");

  useEffect(() => {
    adminApi
      .listApprovalEmailTemplates()
      .then(({ data }) => setTemplates(data))
      .catch(() => setTemplates([]));
  }, []);

  const load = useCallback(() => {
    setLoading(true);
    adminApi
      .listApprovalEmails({
        status: status || undefined,
        code: templateCode || undefined,
        skip: (page - 1) * PAGE_SIZE,
        take: PAGE_SIZE,
      })
      .then(({ data }) => {
        setItems(data.items);
        setTotal(data.total);
        setError("");
      })
      .catch((cause) => setError(uiError(cause)))
      .finally(() => setLoading(false));
  }, [status, templateCode, page, uiError]);

  useEffect(() => {
    load();
  }, [load]);

  const resend = async (id: number) => {
    try {
      await adminApi.resendApprovalEmail(id);
      toast({ title: t("approvalQueue.queue.resent") });
      load();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    }
  };

  const templateName = (code: string) =>
    t(templates.find((item) => item.code === code)?.nameKey ?? code);

  return (
    <AdminLayout>
      <div className="space-y-4 md:space-y-6">
        <PageHeader
          title={t("approvalQueue.page.title")}
          count={loading && items.length === 0 ? undefined : total}
          description={`${t("approvalQueue.page.intro")} ${t("approvalQueue.queue.retryNote")}`}
          actions={
            <Button
              variant="outline"
              aria-label={t("common.refresh")}
              disabled={loading}
              onClick={load}
            >
              <RefreshCcw />
              {t("common.refresh")}
            </Button>
          }
        />
        <section className="erp-surface overflow-hidden rounded-xl">
          <div className="grid gap-3 border-b bg-muted/20 p-3.5 sm:grid-cols-2 lg:grid-cols-4">
            <div className="space-y-1.5">
              <Label htmlFor="approval-queue-status" className="text-xs">
                {t("approvalQueue.queue.filter")}
              </Label>
              <select
                id="approval-queue-status"
                className={SELECT_CLASS}
                value={status}
                onChange={(event) => {
                  setStatus(event.target.value);
                  setPage(1);
                }}
              >
                <option value="">{t("approvalQueue.queue.all")}</option>
                {STATUSES.map((value) => (
                  <option key={value} value={value}>
                    {t(`approvalQueue.status.${value}`)}
                  </option>
                ))}
              </select>
            </div>
            <div className="space-y-1.5">
              <Label htmlFor="approval-queue-template-filter" className="text-xs">
                {t("approvalQueue.queue.templateFilter")}
              </Label>
              <select
                id="approval-queue-template-filter"
                className={SELECT_CLASS}
                value={templateCode}
                onChange={(event) => {
                  setTemplateCode(event.target.value);
                  setPage(1);
                }}
              >
                <option value="">{t("approvalQueue.queue.allTemplates")}</option>
                {templates.map((item) => (
                  <option key={item.code} value={item.code}>
                    {t(item.nameKey)}
                  </option>
                ))}
              </select>
            </div>
          </div>
          {loading && items.length === 0 ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={load} />
          ) : items.length === 0 ? (
            <div className="p-4">
              <PageEmpty message={t("approvalQueue.queue.empty")} />
            </div>
          ) : (
            <div
              role="region"
              tabIndex={0}
              aria-label={t("approvalQueue.page.title")}
              className="overflow-x-auto"
            >
              <table className="w-full min-w-[56rem] text-left text-sm">
                <thead className="border-b bg-workspace/90 text-[11px] font-semibold text-muted-foreground">
                  <tr>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.time")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.recipient")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.template")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.record")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.status")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      {t("approvalQueue.queue.attempts")}
                    </th>
                    <th scope="col" className="px-4 py-2.5">
                      <span className="sr-only">{t("common.actions")}</span>
                    </th>
                  </tr>
                </thead>
                <tbody className="divide-y">
                  {items.map((item) => {
                    const statusTone = QUEUE_STATUS_STYLES[item.status] ?? {
                      badge: "border-border bg-muted text-muted-foreground",
                      dot: "bg-muted-foreground",
                    };
                    return (
                      <tr key={item.id} className="align-top transition-colors hover:bg-muted/35">
                        <td className="whitespace-nowrap px-4 py-3 font-mono text-xs tabular-nums">
                          {item.sentAt ? (
                            <>
                              <div className="text-foreground">{formatDateTime(item.sentAt)}</div>
                              <div className="font-sans text-xs text-muted-foreground">
                                {t("approvalQueue.queue.sentAt")}
                              </div>
                            </>
                          ) : (
                            <>
                              <div className="text-foreground">
                                {formatDateTime(item.createdAt)}
                              </div>
                              <div className="font-sans text-xs text-muted-foreground">
                                {t("approvalQueue.queue.queuedAt")}
                              </div>
                            </>
                          )}
                        </td>
                        <td className="px-4 py-3">
                          <div className="font-medium text-foreground">
                            {item.recipientName ?? "—"}
                          </div>
                          <div className="font-mono text-xs text-muted-foreground">
                            {item.toEmail || "—"}
                          </div>
                          {ccEmails(item).length > 0 && (
                            <div className="mt-0.5 break-all text-xs text-muted-foreground">
                              {t("approvalQueue.queue.cc", { emails: ccEmails(item).join(", ") })}
                            </div>
                          )}
                          {skippedCcNames(item).length > 0 && (
                            <div className="mt-0.5 text-xs text-destructive">
                              {t("approvalQueue.queue.skippedCc", {
                                names: skippedCcNames(item).join(", "),
                              })}
                            </div>
                          )}
                        </td>
                        <td className="min-w-48 px-4 py-3 font-medium">
                          {templateName(item.templateCode)}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3">
                          <span className="inline-flex items-center rounded border border-info/50 bg-info/8 px-1.5 py-0.5 font-mono text-[11px] font-semibold text-info-strong">
                            {item.refEntityType} #{item.refEntityId}
                          </span>
                        </td>
                        <td className="px-4 py-3">
                          <span
                            className={cn(
                              "inline-flex items-center gap-1.5 whitespace-nowrap rounded-full border px-2.5 py-0.5 text-xs font-medium",
                              statusTone.badge,
                            )}
                          >
                            <span className={cn("h-1.5 w-1.5 rounded-full", statusTone.dot)} />
                            {t(`approvalQueue.status.${item.status}`)}
                          </span>
                          {item.lastErrorCode && (
                            <div className="mt-1 max-w-xs text-xs text-muted-foreground">
                              {item.lastErrorCode}
                              {t(`approvalQueue.error.${item.lastErrorCode}`) !==
                                `approvalQueue.error.${item.lastErrorCode}` &&
                                `: ${t(`approvalQueue.error.${item.lastErrorCode}`)}`}
                            </div>
                          )}
                        </td>
                        <td className="px-4 py-3 font-mono text-xs tabular-nums text-muted-foreground">
                          {groupNumber(item.attemptCount)}
                        </td>
                        <td className="whitespace-nowrap px-4 py-3 text-right">
                          {item.status === "NeedsAction" && canManage && (
                            <Button
                              size="sm"
                              variant="outline"
                              onClick={() => void resend(item.id)}
                            >
                              {t("approvalQueue.queue.resend")}
                            </Button>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
          {total > 0 && (
            <div className="border-t p-3">
              <ListPagination
                page={page}
                pageSize={PAGE_SIZE}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            </div>
          )}
        </section>
      </div>
    </AdminLayout>
  );
}
