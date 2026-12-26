import { useEffect, useState } from "react";
import { BellRing, Download, RotateCcw, Upload } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { saveBlob } from "@/lib/boqWorkbook";
import {
  paymentDemandApi,
  type PaymentDemandKind,
  type PaymentDemandSettings as Settings,
} from "@/services/admin/paymentDemandApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

/** When overdue payment notices and letters are created, and the Word forms they are filled from. */
export default function PaymentDemandSettings() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.settingsManage);
  const [settings, setSettings] = useState<Settings | null>(null);
  const [noticeDays, setNoticeDays] = useState("");
  const [letterDays, setLetterDays] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);

  function show(data: Settings) {
    setSettings(data);
    setNoticeDays(String(data.noticeDays));
    setLetterDays(String(data.letterDays));
  }
  useEffect(() => {
    let active = true;
    setError(null);
    void paymentDemandApi
      .settings()
      .then(({ data }) => {
        if (active) show(data);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [revision, uiError]);

  async function run(action: () => Promise<{ data: Settings }>, apply = setSettings) {
    setBusy(true);
    try {
      apply((await action()).data);
      toast({ title: t("settingsCenter.paymentDemands.saved") });
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }
  async function download(kind: PaymentDemandKind, fileName: string) {
    try {
      saveBlob((await paymentDemandApi.templateFile(kind)).data, fileName);
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    }
  }
  const days = (value: string, set: (next: string) => void, id: string, labelKey: string) => (
    <div className="w-64 space-y-1.5">
      <Label htmlFor={id}>{t(labelKey)}</Label>
      <Input
        id={id}
        type="number"
        min={1}
        max={365}
        value={value}
        aria-describedby={settingsSectionDescriptionId("payment-demands")}
        disabled={busy || !canManage}
        onChange={(event) => set(event.target.value)}
      />
    </div>
  );
  const valid =
    Number(noticeDays) >= 1 &&
    Number(letterDays) <= 365 &&
    Number(noticeDays) <= Number(letterDays);

  return (
    <SettingsSection
      sectionKey="payment-demands"
      icon={BellRing}
      title={t("settingsCenter.paymentDemands.title")}
      description={t("settingsCenter.paymentDemands.hint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((value) => value + 1)} />
      ) : !settings ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="flex flex-wrap gap-4">
            {days(
              noticeDays,
              setNoticeDays,
              "payment-demand-notice-days",
              "settingsCenter.paymentDemands.noticeDays",
            )}
            {days(
              letterDays,
              setLetterDays,
              "payment-demand-letter-days",
              "settingsCenter.paymentDemands.letterDays",
            )}
          </div>
          <Button
            variant={
              Number(noticeDays) === settings.noticeDays &&
              Number(letterDays) === settings.letterDays
                ? "outline"
                : "default"
            }
            disabled={busy || !canManage || !valid}
            onClick={() =>
              void run(
                () => paymentDemandApi.saveDays(Number(noticeDays), Number(letterDays)),
                show,
              )
            }
          >
            {t("common.save")}
          </Button>
          <ul className="divide-y divide-border border-t border-border">
            {settings.templates.map((template) => {
              const name = t(`contracts.demand.${template.kind.toLowerCase()}`);
              const inputId = `payment-demand-template-${template.kind}`;
              return (
                <li
                  key={template.kind}
                  className="flex flex-wrap items-center justify-between gap-2 py-3 text-sm"
                >
                  <div className="min-w-0">
                    <div className="font-medium">{name}</div>
                    <div className="truncate text-xs text-muted-foreground">
                      {template.updatedAt
                        ? template.fileName
                        : t("settingsCenter.paymentDemands.default")}
                    </div>
                  </div>
                  <div className="flex flex-wrap gap-2">
                    <Button
                      size="sm"
                      variant="outline"
                      aria-label={`${t("contracts.demand.download")}: ${name}`}
                      onClick={() => void download(template.kind, template.fileName)}
                    >
                      <Download className="mr-1 h-3 w-3" />
                      {t("contracts.demand.download")}
                    </Button>
                    {canManage ? (
                      <>
                        <Button size="sm" variant="outline" disabled={busy} asChild>
                          <label htmlFor={inputId} className="cursor-pointer">
                            <Upload className="mr-1 h-3 w-3" />
                            {t("settingsCenter.paymentDemands.upload")}
                          </label>
                        </Button>
                        <input
                          id={inputId}
                          type="file"
                          accept=".docx"
                          className="sr-only"
                          onChange={(event) => {
                            const file = event.target.files?.[0];
                            event.target.value = "";
                            if (file)
                              void run(() => paymentDemandApi.uploadTemplate(template.kind, file));
                          }}
                        />
                        {template.updatedAt ? (
                          <Button
                            size="sm"
                            variant="ghost"
                            disabled={busy}
                            onClick={() =>
                              void run(() => paymentDemandApi.resetTemplate(template.kind))
                            }
                          >
                            <RotateCcw className="mr-1 h-3 w-3" />
                            {t("settingsCenter.paymentDemands.reset")}
                          </Button>
                        ) : null}
                      </>
                    ) : null}
                  </div>
                </li>
              );
            })}
          </ul>
        </div>
      )}
    </SettingsSection>
  );
}
