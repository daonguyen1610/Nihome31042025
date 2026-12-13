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

const STATUSES = ["Pending", "Sending", "Sent", "NeedsAction"] as const;
const PAGE_SIZE = 20;
const SELECT_CLASS = "h-10 w-full rounded-md border border-input bg-background px-3 text-sm";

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
        <section className="overflow-hidden rounded-lg border bg-card">
          <div className="grid gap-3 border-b p-3 sm:grid-cols-2 lg:grid-cols-4">
            <div className="space-y-1.5">
              <Label htmlFor="approval-queue-status">{t("approvalQueue.queue.filter")}</Label>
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
              <Label htmlFor="approval-queue-template-filter">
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
            <PageEmpty message={t("approvalQueue.queue.empty")} />
          ) : (
            <div className="overflow-x-auto">
              <table className="w-full min-w-[56rem] text-left text-sm">
                <thead className="text-muted-foreground">
                  <tr>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.time")}</th>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.recipient")}</th>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.template")}</th>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.record")}</th>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.status")}</th>
                    <th className="px-3 py-2 font-medium">{t("approvalQueue.queue.attempts")}</th>
                    <th className="px-3 py-2 font-medium" />
                  </tr>
                </thead>
                <tbody>
                  {items.map((item) => (
                    <tr key={item.id} className="border-t align-top">
                      <td className="whitespace-nowrap px-3 py-2 tabular-nums">
                        {item.sentAt ? (
                          <>
                            <div>{formatDateTime(item.sentAt)}</div>
                            <div className="text-xs text-muted-foreground">
                              {t("approvalQueue.queue.sentAt")}
                            </div>
                          </>
                        ) : (
                          <>
                            <div>{formatDateTime(item.createdAt)}</div>
                            <div className="text-xs text-muted-foreground">
                              {t("approvalQueue.queue.queuedAt")}
                            </div>
                          </>
                        )}
                      </td>
                      <td className="px-3 py-2">
                        <div>{item.recipientName ?? "—"}</div>
                        <div className="text-xs text-muted-foreground">{item.toEmail || "—"}</div>
                        {skippedCcNames(item).length > 0 && (
                          <div className="text-xs text-destructive">
                            {t("approvalQueue.queue.skippedCc", {
                              names: skippedCcNames(item).join(", "),
                            })}
                          </div>
                        )}
                      </td>
                      <td className="min-w-48 px-3 py-2">{templateName(item.templateCode)}</td>
                      <td className="whitespace-nowrap px-3 py-2">
                        {item.refEntityType} #{item.refEntityId}
                      </td>
                      <td className="px-3 py-2">
                        <div className="font-medium">
                          {t(`approvalQueue.status.${item.status}`)}
                        </div>
                        {item.lastErrorCode && (
                          <div className="max-w-xs text-xs text-muted-foreground">
                            {item.lastErrorCode}
                            {t(`approvalQueue.error.${item.lastErrorCode}`) !==
                              `approvalQueue.error.${item.lastErrorCode}` &&
                              `: ${t(`approvalQueue.error.${item.lastErrorCode}`)}`}
                          </div>
                        )}
                      </td>
                      <td className="px-3 py-2 tabular-nums">{groupNumber(item.attemptCount)}</td>
                      <td className="px-3 py-2">
                        {item.status === "NeedsAction" && canManage && (
                          <Button size="sm" variant="outline" onClick={() => void resend(item.id)}>
                            {t("approvalQueue.queue.resend")}
                          </Button>
                        )}
                      </td>
                    </tr>
                  ))}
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
