import { useEffect, useRef, useState } from "react";
import { Link } from "react-router-dom";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { usePermissions } from "@/hooks/usePermissions";
import { adminApi, type ApprovalEmailTemplate } from "@/services/adminApi";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { Tabs, TabsList, TabsTrigger } from "@/components/ui/tabs";
import EmailTemplateEditor, { EmailTemplateActions } from "./EmailTemplateEditor";

/** Vietnamese is the source text; the other languages are written by ADMIN and fall back to it when empty. */
const LANGUAGES = [
  { code: "vi", label: "Tiếng Việt" },
  { code: "en", label: "English" },
  { code: "zh", label: "中文" },
  { code: "ja", label: "日本語" },
] as const;
const TRANSLATED_LANGUAGES = LANGUAGES.filter((item) => item.code !== "vi");
const EMPTY_TEXT = { subject: "", body: "" };

/**
 * Templates of the shared approval email queue, limited to the codes of one entry of
 * /admin/email-templates. The queue itself is the page /admin/email-queue.
 */
export default function ApprovalEmailTemplateConfig({
  id,
  active,
  actionsContainer,
  show,
}: {
  /** Prefix of the element ids, unique per entry: every visited entry stays mounted to keep its draft. */
  id: string;
  active: boolean;
  actionsContainer: HTMLDivElement | null;
  show: (code: string) => boolean;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canManage = has("system.settings.manage");
  const [templates, setTemplates] = useState<ApprovalEmailTemplate[]>([]);
  const [code, setCode] = useState("");
  const [language, setLanguage] = useState<string>("vi");
  const [draft, setDraft] = useState<ApprovalEmailTemplate | null>(null);
  const [preview, setPreview] = useState<{ subject: string; body: string } | null>(null);
  const [previewError, setPreviewError] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState(false);
  const [reload, setReload] = useState(0);
  // Load on first view and on reset only, so a draft survives switching to another entry and back.
  const loadedFor = useRef<number | null>(null);

  useEffect(() => {
    if (!active || loadedFor.current === reload) return;
    loadedFor.current = reload;
    let current = true;
    let pending = true;
    setLoading(true);
    adminApi
      .listApprovalEmailTemplates()
      .then(({ data }) => {
        if (!current) return;
        const shown = data.filter((item) => show(item.code));
        setTemplates(shown);
        setCode((previous) =>
          shown.some((item) => item.code === previous) ? previous : (shown[0]?.code ?? ""),
        );
        setError("");
      })
      .catch((cause) => {
        if (!current) return;
        loadedFor.current = null;
        setError(uiError(cause));
      })
      .finally(() => {
        pending = false;
        if (current) setLoading(false);
      });
    return () => {
      // A load cut short by switching away runs again on the next view.
      if (pending) loadedFor.current = null;
      current = false;
    };
  }, [active, reload, show, uiError]);

  useEffect(() => {
    setDraft(templates.find((item) => item.code === code) ?? null);
  }, [templates, code]);

  // A save updates the list too, so only picking another template hides "Đã lưu".
  useEffect(() => setSaved(false), [code]);

  // The text of the language being edited; Vietnamese lives on the template, the others in its translations.
  const text = draft
    ? language === "vi"
      ? { subject: draft.subject, body: draft.body }
      : (draft.translations[language] ?? EMPTY_TEXT)
    : undefined;
  const untranslated = language !== "vi" && !text?.subject && !text?.body;
  const setText = (change: Partial<typeof EMPTY_TEXT>) => {
    if (!draft) return;
    setDraft(
      language === "vi"
        ? { ...draft, ...change }
        : {
            ...draft,
            translations: {
              ...draft.translations,
              [language]: { ...(draft.translations[language] ?? EMPTY_TEXT), ...change },
            },
          },
    );
    setSaved(false);
  };

  // The server renders the preview with sample data, so it shows exactly what a recipient would see.
  const subject = text?.subject;
  const body = text?.body;
  useEffect(() => {
    if (!active || !code || subject === undefined || body === undefined) return;
    if (!subject && !body) {
      setPreview(null);
      setPreviewError(null);
      return;
    }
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
        translations: Object.fromEntries(
          TRANSLATED_LANGUAGES.map((item) => [
            item.code,
            draft.translations[item.code] ?? EMPTY_TEXT,
          ]),
        ),
      });
      setTemplates((all) => all.map((item) => (item.code === data.code ? data : item)));
      setSaved(true);
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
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
              <Label htmlFor={`${id}-template`}>{t("approvalQueue.pick")}</Label>
              <select
                id={`${id}-template`}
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
                id={`${id}-enabled`}
                checked={draft.enabled}
                disabled={busy || !canManage}
                onCheckedChange={(enabled) => {
                  setDraft({ ...draft, enabled });
                  setSaved(false);
                }}
              />
              <div>
                <Label htmlFor={`${id}-enabled`}>{t("approvalQueue.enabled")}</Label>
                <p className="text-sm text-muted-foreground">{t("approvalQueue.enabledHint")}</p>
              </div>
            </div>
            <div className="space-y-1.5">
              <p id={`${id}-language`} className="text-sm font-medium leading-none">
                {t("approvalQueue.language")}
              </p>
              <Tabs value={language} onValueChange={setLanguage}>
                <TabsList aria-labelledby={`${id}-language`}>
                  {LANGUAGES.map((item) => (
                    <TabsTrigger key={item.code} value={item.code} lang={item.code}>
                      {item.label}
                    </TabsTrigger>
                  ))}
                </TabsList>
              </Tabs>
              {untranslated && (
                <p role="status" className="text-sm text-muted-foreground">
                  {t("approvalQueue.untranslated")}
                </p>
              )}
            </div>
            <EmailTemplateEditor
              id={language === "vi" ? `${id}-email` : `${id}-email-${language}`}
              previewTitle={t("approvalEmail.templatePreview")}
              subject={text?.subject ?? ""}
              body={text?.body ?? ""}
              bodyMaxLength={8000}
              disabled={busy || !canManage}
              onSubjectChange={(value) => setText({ subject: value })}
              onBodyChange={(value) => setText({ body: value })}
              tokens={draft.tokens.map((name) => ({
                token: `{{${name}}}`,
                desc: t(`approvalQueue.token.${name}`),
              }))}
              hint={t("approvalQueue.langHint")}
              renderedPreview={preview}
              previewError={previewError}
            />
            {saved && <p role="status">{t("form.saved")}</p>}
          </div>
        )
      )}

      <p className="border-t pt-4 text-sm">
        <Link
          className="font-medium text-primary underline-offset-4 hover:underline"
          to="/admin/email-queue"
        >
          {t("approvalQueue.queue.open")}
        </Link>
      </p>
    </section>
  );
}
