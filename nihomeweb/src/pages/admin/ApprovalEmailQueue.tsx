import { useCallback, useEffect, useState } from "react";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { RefreshCcw } from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { ListPanelFrame, PageHeader } from "@/components/admin/ListLayout";
import { DatePair, RecordName, RegisterTable } from "@/components/admin/RegisterTable";
import { ListPagination } from "@/components/admin/ListPagination";
import { PageError, PageLoading } from "@/components/PageState";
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

const QUEUE_STATUS_TONE: Record<string, StatusTone> = {
  Sent: "success",
  Sending: "info",
  Pending: "warning",
  NeedsAction: "danger",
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
        <ListPanelFrame
          toolbar={
            <>
              <div className="w-full space-y-1.5 sm:w-64">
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
              <div className="w-full space-y-1.5 sm:w-64">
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
            </>
          }
          footer={
            total > 0 && (
              <ListPagination
                page={page}
                pageSize={PAGE_SIZE}
                total={total}
                onPageChange={setPage}
                disabled={loading}
              />
            )
          }
        >
          {loading && items.length === 0 ? (
            <PageLoading />
          ) : error ? (
            <PageError message={error} onRetry={load} />
          ) : (
            <RegisterTable
              label={t("approvalQueue.page.title")}
              rows={items}
              emptyMessage={t("approvalQueue.queue.empty")}
              columns={[
                {
                  header: t("approvalQueue.queue.recipient"),
                  className: "md:w-[32%]",
                  cell: (item) => (
                    <div className="[overflow-wrap:anywhere]">
                      <RecordName title={item.recipientName ?? "—"} meta={[item.toEmail]} />
                      {ccEmails(item).length > 0 && (
                        <div className="mt-0.5 text-xs text-muted-foreground">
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
                    </div>
                  ),
                },
                {
                  header: t("approvalQueue.queue.template"),
                  className: "md:w-[24%]",
                  cell: (item) => (
                    <>
                      <span className="block font-medium">{templateName(item.templateCode)}</span>
                      {/* shortcut: the queue sends no record code or name, so the reference stays. */}
                      <span className="mt-1 block text-xs text-muted-foreground [overflow-wrap:anywhere]">
                        {t("approvalQueue.queue.record")}: {item.refEntityType} {item.refEntityId}
                      </span>
                    </>
                  ),
                },
                {
                  header: t("approvalQueue.queue.status"),
                  cell: (item) => (
                    <>
                      <StatusPill tone={QUEUE_STATUS_TONE[item.status] ?? "muted"}>
                        {t(`approvalQueue.status.${item.status}`)}
                      </StatusPill>
                      {item.lastErrorCode && (
                        <div className="mt-1 max-w-xs text-xs text-muted-foreground [overflow-wrap:anywhere]">
                          {item.lastErrorCode}
                          {t(`approvalQueue.error.${item.lastErrorCode}`) !==
                            `approvalQueue.error.${item.lastErrorCode}` &&
                            `: ${t(`approvalQueue.error.${item.lastErrorCode}`)}`}
                        </div>
                      )}
                      {item.status === "NeedsAction" && canManage && (
                        <Button
                          className="mt-2"
                          size="sm"
                          variant="outline"
                          onClick={() => void resend(item.id)}
                        >
                          {t("approvalQueue.queue.resend")}
                        </Button>
                      )}
                    </>
                  ),
                },
                {
                  header: t("approvalQueue.queue.time"),
                  cell: (item) => (
                    <DatePair
                      rows={[
                        item.sentAt
                          ? [t("approvalQueue.queue.sentAt"), formatDateTime(item.sentAt)]
                          : [t("approvalQueue.queue.queuedAt"), formatDateTime(item.createdAt)],
                        [t("approvalQueue.queue.attempts"), groupNumber(item.attemptCount)],
                      ]}
                    />
                  ),
                },
              ]}
            />
          )}
        </ListPanelFrame>
      </div>
    </AdminLayout>
  );
}
