import { useCallback, useEffect, useState } from "react";
import { useUiError } from "@/hooks/useUiError";
import { useToast } from "@/hooks/use-toast";
import { useI18n } from "@/lib/i18n";
import { usePermissions } from "@/hooks/usePermissions";
import {
  adminApi,
  type ApprovalEmailQueueItem,
  type ApprovalEmailTemplate,
} from "@/services/adminApi";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import EmailTemplateEditor, { EmailTemplateActions } from "./EmailTemplateEditor";
import { ListPagination } from "./ListPagination";

const STATUSES = ["Pending", "Sending", "Sent", "NeedsAction"] as const;
const QUEUE_PAGE_SIZE = 20;

/** Templates of the shared approval email queue, and the queue itself with Resend. */
export default function ApprovalEmailTemplateConfig({
  active,
  actionsContainer,
}: {
  active: boolean;
  actionsContainer: HTMLDivElement | null;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const canManage = has("system.settings.manage");
  const [templates, setTemplates] = useState<ApprovalEmailTemplate[]>([]);
  const [code, setCode] = useState("");
  const [draft, setDraft] = useState<ApprovalEmailTemplate | null>(null);
  const [preview, setPreview] = useState<{ subject: string; body: string } | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState(false);
  const [reload, setReload] = useState(0);
  const [status, setStatus] = useState("");
  const [queue, setQueue] = useState<ApprovalEmailQueueItem[]>([]);
  const [queuePage, setQueuePage] = useState(1);
  const [queueTotal, setQueueTotal] = useState(0);
  const [queueError, setQueueError] = useState("");

  useEffect(() => {
    if (!active) return;
    let current = true;
    setLoading(true);
    adminApi
      .listApprovalEmailTemplates()
      .then(({ data }) => {
        if (!current) return;
        setTemplates(data);
        setCode((previous) =>
          data.some((item) => item.code === previous) ? previous : (data[0]?.code ?? ""),
        );
        setError("");
      })
      .catch((cause) => current && setError(uiError(cause)))
      .finally(() => current && setLoading(false));
    return () => {
      current = false;
    };
  }, [active, reload, uiError]);

  useEffect(() => {
    setDraft(templates.find((item) => item.code === code) ?? null);
    setSaved(false);
  }, [templates, code]);

  const loadQueue = useCallback(() => {
    adminApi
      .listApprovalEmails({
        status: status || undefined,
        skip: (queuePage - 1) * QUEUE_PAGE_SIZE,
        take: QUEUE_PAGE_SIZE,
      })
      .then(({ data }) => {
        setQueue(data.items);
        setQueueTotal(data.total);
        setQueueError("");
      })
      .catch((cause) => setQueueError(uiError(cause)));
  }, [status, queuePage, uiError]);

  useEffect(() => {
    if (active) loadQueue();
  }, [active, loadQueue, reload]);

  // The server renders the preview with sample data, so it shows exactly what a recipient would see.
  const subject = draft?.subject;
  const body = draft?.body;
  useEffect(() => {
    if (!active || !code || subject === undefined || body === undefined) return;
    let current = true;
    const timer = window.setTimeout(() => {
      adminApi
        .previewApprovalEmailTemplate(code, { subject, body })
        .then(({ data }) => current && (setPreview(data), setPreviewError(null)))
        .catch((cause) => current && (setPreview(null), setPreviewError(uiError(cause))));
    }, 400);
    return () => {
      current = false;
      window.clearTimeout(timer);
    };
  }, [active, code, subject, body, uiError]);

  const save = async () => {
    if (!draft) return;
    setBusy(true);
    setError("");
    try {
      const { data } = await adminApi.saveApprovalEmailTemplate(draft.code, {
        enabled: draft.enabled,
        subject: draft.subject,
        body: draft.body,
        rowVersion: draft.rowVersion,
      });
      setTemplates((all) => all.map((item) => (item.code === data.code ? data : item)));
      setSaved(true);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  };

  const resend = async (id: number) => {
    try {
      await adminApi.resendApprovalEmail(id);
      toast({ title: t("approvalQueue.queue.resent") });
      loadQueue();
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    }
  };

  const skipped = (item: ApprovalEmailQueueItem) => {
    try {
      return (JSON.parse(item.skippedCcJson) as { name: string }[]).map((person) => person.name);
    } catch {
      return [];
    }
  };

  return (
    <section className="min-w-0 space-y-6" aria-label={t("approvalQueue.tab")}>
      {active && (
        <EmailTemplateActions
          container={actionsContainer}
          busy={busy || loading}
          saving={busy}
          canSave={!!draft && canManage}
          onReset={() => setReload((value) => value + 1)}
          onSave={save}
        />
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      {loading ? (
        <p role="status" className="p-8 text-center text-sm text-muted-foreground">
          {t("common.loading")}
        </p>
      ) : templates.length === 0 ? (
        <p className="text-sm text-muted-foreground">{t("approvalQueue.empty")}</p>
      ) : (
        draft && (
          <div className="space-y-4">
            <div className="max-w-xl space-y-1.5">
              <Label htmlFor="approval-queue-template">{t("approvalQueue.pick")}</Label>
              <select
                id="approval-queue-template"
                className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
                value={code}
                onChange={(event) => setCode(event.target.value)}
              >
                {templates.map((item) => (
                  <option key={item.code} value={item.code}>
                    {t(item.nameKey)}
                  </option>
                ))}
              </select>
            </div>
            <div className="flex items-start gap-3">
              <Switch
                id="approval-queue-enabled"
                checked={draft.enabled}
                disabled={busy || !canManage}
                onCheckedChange={(enabled) => {
                  setDraft({ ...draft, enabled });
                  setSaved(false);
                }}
              />
              <div>
                <Label htmlFor="approval-queue-enabled">{t("approvalQueue.enabled")}</Label>
                <p className="text-sm text-muted-foreground">{t("approvalQueue.enabledHint")}</p>
              </div>
            </div>
            <EmailTemplateEditor
              id="approval-queue-email"
              previewTitle={t("approvalEmail.templatePreview")}
              subject={draft.subject}
              body={draft.body}
              bodyMaxLength={8000}
              disabled={busy || !canManage}
              onSubjectChange={(value) => {
                setDraft({ ...draft, subject: value });
                setSaved(false);
              }}
              onBodyChange={(value) => {
                setDraft({ ...draft, body: value });
                setSaved(false);
              }}
              tokens={draft.tokens.map((name) => ({
                token: `{{${name}}}`,
                desc: t(`approvalQueue.token.${name}`),
              }))}
              hint={t("approvalQueue.onlyVi")}
              renderedPreview={preview}
              previewError={previewError}
            />
            {saved && <p role="status">{t("form.saved")}</p>}
          </div>
        )
      )}

      <div className="space-y-3 border-t pt-6">
        <h3 className="text-base font-semibold">{t("approvalQueue.queue.title")}</h3>
        <p className="text-sm text-muted-foreground">{t("approvalQueue.queue.retryNote")}</p>
        <div className="max-w-xs space-y-1.5">
          <Label htmlFor="approval-queue-status">{t("approvalQueue.queue.filter")}</Label>
          <select
            id="approval-queue-status"
            className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={status}
            onChange={(event) => {
              setStatus(event.target.value);
              setQueuePage(1);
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
        {queueError && (
          <p role="alert" className="text-sm text-destructive">
            {queueError}
          </p>
        )}
        {queue.length === 0 && !queueError ? (
          <p className="text-sm text-muted-foreground">{t("approvalQueue.queue.empty")}</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-left text-sm">
              <thead className="text-muted-foreground">
                <tr>
                  <th className="py-2 pr-4 font-medium">{t("approvalQueue.queue.recipient")}</th>
                  <th className="py-2 pr-4 font-medium">{t("approvalQueue.queue.template")}</th>
                  <th className="py-2 pr-4 font-medium">{t("approvalQueue.queue.record")}</th>
                  <th className="py-2 pr-4 font-medium">{t("approvalQueue.queue.status")}</th>
                  <th className="py-2 pr-4 font-medium">{t("approvalQueue.queue.attempts")}</th>
                  <th className="py-2 pr-4 font-medium" />
                </tr>
              </thead>
              <tbody>
                {queue.map((item) => (
                  <tr key={item.id} className="border-t align-top">
                    <td className="py-2 pr-4">
                      <div>{item.recipientName ?? "—"}</div>
                      <div className="text-xs text-muted-foreground">{item.toEmail || "—"}</div>
                      {skipped(item).length > 0 && (
                        <div className="text-xs text-destructive">
                          {t("approvalQueue.queue.skippedCc", { names: skipped(item).join(", ") })}
                        </div>
                      )}
                    </td>
                    <td className="py-2 pr-4">
                      {t(
                        templates.find((x) => x.code === item.templateCode)?.nameKey ??
                          item.templateCode,
                      )}
                    </td>
                    <td className="py-2 pr-4">
                      {item.refEntityType} #{item.refEntityId}
                    </td>
                    <td className="py-2 pr-4">
                      <div className="font-medium">{t(`approvalQueue.status.${item.status}`)}</div>
                      {item.lastErrorCode && (
                        <div className="max-w-xs text-xs text-muted-foreground">
                          {item.lastErrorCode}
                          {t(`approvalQueue.error.${item.lastErrorCode}`) !==
                            `approvalQueue.error.${item.lastErrorCode}` &&
                            `: ${t(`approvalQueue.error.${item.lastErrorCode}`)}`}
                        </div>
                      )}
                    </td>
                    <td className="py-2 pr-4">{item.attemptCount}</td>
                    <td className="py-2">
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
        {queueTotal > 0 && (
          <ListPagination
            page={queuePage}
            pageSize={QUEUE_PAGE_SIZE}
            total={queueTotal}
            onPageChange={setQueuePage}
          />
        )}
      </div>
    </section>
  );
}
