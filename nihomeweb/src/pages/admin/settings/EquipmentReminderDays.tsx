import { useEffect, useState } from "react";
import { BellRing } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi } from "@/services/adminApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

/** How many days before a service due day the holder and procurement are reminded (#524). */
export default function EquipmentReminderDays() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.settingsManage);
  const [days, setDays] = useState("");
  const [saved, setSaved] = useState("");
  const [max, setMax] = useState(0);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    let active = true;
    setError(null);
    void adminApi
      .equipmentReminderDays()
      .then(({ data }) => {
        if (!active) return;
        setDays(String(data.days));
        setSaved(String(data.days));
        setMax(data.max);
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
    try {
      const { data } = await adminApi.setEquipmentReminderDays(Number(days));
      setDays(String(data.days));
      setSaved(String(data.days));
      toast({ title: t("equipment.settings.reminder.saved") });
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }

  const value = Number(days);
  const valid = Number.isInteger(value) && value >= 1 && value <= max;

  return (
    <SettingsSection
      sectionKey="equipment-reminder"
      icon={BellRing}
      title={t("equipment.settings.reminder.title")}
      description={t("equipment.settings.reminder.description")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : max === 0 ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="w-64 space-y-1.5">
            <Label htmlFor="equipment-reminder-days">{t("equipment.settings.reminder.days")}</Label>
            <Input
              id="equipment-reminder-days"
              type="number"
              min={1}
              max={max}
              value={days}
              aria-describedby={settingsSectionDescriptionId("equipment-reminder")}
              disabled={busy || !canManage}
              onChange={(event) => setDays(event.target.value)}
            />
            {/* A disabled Save never stands alone. */}
            {!valid ? (
              <p className="text-sm text-destructive">{t("equipment.error.reminderDaysInvalid")}</p>
            ) : null}
          </div>
          <Button
            variant={days === saved ? "outline" : "default"}
            disabled={busy || !canManage || !valid}
            onClick={() => void save()}
          >
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
