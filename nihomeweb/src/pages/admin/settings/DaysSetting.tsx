import { useEffect, useState } from "react";
import type { LucideIcon } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import type { DaysSetting as DaysSettingValue } from "@/services/admin/myWorkApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

type Props = {
  sectionKey: string;
  icon: LucideIcon;
  /** i18n prefix holding title, hint, label, range and saved. */
  textKey: string;
  inputId: string;
  load: () => Promise<{ data: DaysSettingValue }>;
  save: (days: number) => Promise<{ data: DaysSettingValue }>;
};

/** One Admin setting given in whole days, kept inside the range the server returns. */
export default function DaysSetting({ sectionKey, icon, textKey, inputId, load, save }: Props) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [setting, setSetting] = useState<DaysSettingValue | null>(null);
  const [days, setDays] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const canManage = has(ADMIN_PERMS.settingsManage);

  useEffect(() => {
    let active = true;
    setError(null);
    void load()
      .then(({ data }) => {
        if (!active) return;
        setSetting(data);
        setDays(data.days);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [load, revision, uiError]);

  const rangeId = inputId + "-range";
  const invalid = setting != null && (days < setting.min || days > setting.max);

  async function submit() {
    setBusy(true);
    setSaveError(null);
    try {
      const { data } = await save(days);
      setSetting(data);
      setDays(data.days);
      toast({ title: t(`${textKey}.saved`) });
    } catch (cause) {
      // The typed value stays in the field so it can be corrected.
      setSaveError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <SettingsSection
      sectionKey={sectionKey}
      icon={icon}
      title={t(`${textKey}.title`)}
      description={t(`${textKey}.hint`)}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : !setting ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="space-y-1.5">
            <Label htmlFor={inputId}>{t(`${textKey}.label`)}</Label>
            <MoneyInput
              id={inputId}
              className="max-w-40"
              value={days}
              showZero={setting.min === 0}
              aria-invalid={invalid}
              aria-describedby={[settingsSectionDescriptionId(sectionKey), rangeId].join(" ")}
              disabled={busy || !canManage}
              onChange={(value) => {
                setDays(value);
                setSaveError(null);
              }}
            />
            <p
              id={rangeId}
              className={invalid ? "text-sm text-destructive" : "text-xs text-muted-foreground"}
            >
              {t(`${textKey}.range`, { min: setting.min, max: setting.max })}
            </p>
          </div>
          {saveError ? (
            <p role="alert" className="text-sm text-destructive">
              {saveError}
            </p>
          ) : null}
          <Button
            variant={days === setting.days ? "outline" : "default"}
            disabled={busy || !canManage}
            onClick={() => void submit()}
          >
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
