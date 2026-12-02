import { useEffect, useState } from "react";
import { BellRing } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { myWorkApi, type MyWorkDueSoonSetting } from "@/services/admin/myWorkApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

/** Days between two overdue reminders of one work task (QT-08 step 6). */
export default function WorkTaskOverdueReminder() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [setting, setSetting] = useState<MyWorkDueSoonSetting | null>(null);
  const [days, setDays] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [saveError, setSaveError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const canManage = has(ADMIN_PERMS.settingsManage);

  useEffect(() => {
    let active = true;
    setError(null);
    void myWorkApi
      .overdueReminderSetting()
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
  }, [revision, uiError]);

  async function save() {
    setBusy(true);
    setSaveError(null);
    try {
      const { data } = await myWorkApi.setOverdueReminderSetting(days);
      setSetting(data);
      setDays(data.days);
      toast({ title: t("myWork.overdue.saved") });
    } catch (cause) {
      // The typed value stays in the field so it can be corrected.
      setSaveError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <SettingsSection
      sectionKey="work-task-overdue"
      icon={BellRing}
      title={t("myWork.overdue.title")}
      description={t("myWork.overdue.hint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : !setting ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="max-w-40 space-y-1.5">
            <Label htmlFor="work-task-overdue-interval">{t("myWork.overdue.label")}</Label>
            <MoneyInput
              id="work-task-overdue-interval"
              value={days}
              aria-describedby={settingsSectionDescriptionId("work-task-overdue")}
              disabled={busy || !canManage}
              onChange={setDays}
            />
            <p className="text-xs text-muted-foreground">
              {t("myWork.overdue.range", { min: setting.min, max: setting.max })}
            </p>
          </div>
          {saveError ? (
            <p role="alert" className="text-sm text-destructive">
              {saveError}
            </p>
          ) : null}
          <Button disabled={busy || !canManage} onClick={() => void save()}>
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
