import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useEffect, useState } from "react";
import { adminApi, type ContractReminderTemplates } from "@/services/adminApi";
import { useI18n } from "@/lib/i18n";
import { usePermissions } from "@/hooks/usePermissions";
import { extractApiError } from "@/lib/apiError";
import { Button } from "@/components/ui/button";
import EmailTemplateEditor, { EmailTemplateActions } from "./EmailTemplateEditor";
import { EmailLanguageTabs } from "./EmailLanguageTabs";
import { useSiteEmailTranslations } from "@/hooks/useSiteEmailTranslations";
import { SiteEmailTemplateCodes } from "@/lib/siteEmailTemplateCodes";

export default function ContractReminderTemplateConfig({
  active,
  actionsContainer,
}: {
  active: boolean;
  actionsContainer: HTMLDivElement | null;
}) {
  const uiError = useUiError();
  const { t } = useI18n();
  const { has } = usePermissions();
  const [data, setData] = useState<ContractReminderTemplates | null>(null);
  const [error, setError] = useState("");
  const [saved, setSaved] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reload, setReload] = useState(0);
  const [loading, setLoading] = useState(true);
  const [kind, setKind] = useState<"renewal" | "end">("renewal");
  // Each reminder also has English, Chinese and Japanese texts, used for contacts who read that language.
  const siteTranslations = useSiteEmailTranslations();
  const [language, setLanguage] = useState("vi");
  const code =
    kind === "renewal"
      ? SiteEmailTemplateCodes.contractRenewal
      : SiteEmailTemplateCodes.contractEnd;
  useEffect(() => {
    let active = true;
    setLoading(true);
    adminApi
      .getContractReminderTemplates()
      .then(({ data: result }) => {
        if (active) {
          setData(result);
          setError("");
          setSaved(false);
        }
      })
      .catch((reason) => {
        if (active) setError(uiError(reason));
      })
      .finally(() => {
        if (active) setLoading(false);
      });
    return () => {
      active = false;
    };
  }, [reload, uiError]);

  const save = async () => {
    if (!data) return;
    if (
      Object.values(data).some((value) => !value.trim()) ||
      [data.renewalBody, data.endBody].some(
        (value) =>
          !value.toLowerCase().includes("{{contractnumber}}") ||
          !value.toLowerCase().includes("{{enddate}}"),
      )
    ) {
      setError(t("contractReminder.templateRule"));
      return;
    }
    setBusy(true);
    setError("");
    setSaved(false);
    try {
      const result = await adminApi.updateContractReminderTemplates(data);
      await siteTranslations.save([
        SiteEmailTemplateCodes.contractRenewal,
        SiteEmailTemplateCodes.contractEnd,
      ]);
      setData(result.data);
      setSaved(true);
    } catch (reason) {
      setError(uiError(reason));
    } finally {
      setBusy(false);
    }
  };

  return (
    <section className="min-w-0 space-y-4" aria-label={t("contractReminder.templates")}>
      {active && (
        <EmailTemplateActions
          container={actionsContainer}
          busy={busy || loading}
          saving={busy}
          canSave={!!data && has("system.settings.manage")}
          onReset={() => {
            setReload((value) => value + 1);
            void siteTranslations.reload();
          }}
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
      ) : !data ? (
        <Button variant="outline" onClick={() => setReload((value) => value + 1)}>
          {t("common.retry")}
        </Button>
      ) : (
        <>
          <div
            className="flex flex-wrap gap-2"
            role="group"
            aria-label={t("contractReminder.kind")}
          >
            {(["renewal", "end"] as const).map((value) => (
              <Button
                key={value}
                type="button"
                variant={kind === value ? "default" : "outline"}
                aria-pressed={kind === value}
                onClick={() => setKind(value)}
              >
                {t(`contractReminder.${value === "renewal" ? "Renewal" : "End"}`)}
              </Button>
            ))}
          </div>
          <EmailLanguageTabs
            id={`reminder-${kind}`}
            language={language}
            onChange={setLanguage}
            untranslated={
              language !== "vi" &&
              !siteTranslations.textOf(code, language).subject &&
              !siteTranslations.textOf(code, language).body
            }
            onCopyVietnamese={() =>
              siteTranslations.change(code, language, {
                subject: data[`${kind}Subject`],
                body: data[`${kind}Body`],
              })
            }
          />
          <EmailTemplateEditor
            key={`${kind}-${language}`}
            id={kind}
            previewTitle={`${t("contractReminder.preview")} ${t(`contractReminder.${kind === "renewal" ? "Renewal" : "End"}`)}`}
            subject={
              language === "vi"
                ? data[`${kind}Subject`]
                : siteTranslations.textOf(code, language).subject
            }
            body={
              language === "vi" ? data[`${kind}Body`] : siteTranslations.textOf(code, language).body
            }
            bodyMaxLength={8000}
            disabled={busy || !has("system.settings.manage")}
            onSubjectChange={(value) => {
              if (language === "vi") setData({ ...data, [`${kind}Subject`]: value });
              else siteTranslations.change(code, language, { subject: value });
              setSaved(false);
            }}
            onBodyChange={(value) => {
              if (language === "vi") setData({ ...data, [`${kind}Body`]: value });
              else siteTranslations.change(code, language, { body: value });
              setSaved(false);
            }}
            tokens={["customerName", "contractNumber", "endDate"].map((name) => ({
              token: `{{${name}}}`,
              desc: t(`emailTemplate.editor.token.${name}`),
            }))}
          />
          {saved && <p role="status">{t("contractReminder.saved")}</p>}
        </>
      )}
    </section>
  );
}
