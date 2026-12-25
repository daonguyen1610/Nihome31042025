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

/** How many days before a warranty ends the project manager and contract owners are reminded. */
export default function WarrantyReminderDays() {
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
      .warrantyReminderDays()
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
      const { data } = await adminApi.setWarrantyReminderDays(Number(days));
      setDays(String(data.days));
      setSaved(String(data.days));
      toast({ title: t("projectClosure.settings.warrantyReminder.saved") });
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
      sectionKey="warranty-reminder"
      icon={BellRing}
      title={t("projectClosure.settings.warrantyReminder.title")}
      description={t("projectClosure.settings.warrantyReminder.description")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : days === "" ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="w-64 space-y-1.5">
            <Label htmlFor="warranty-reminder-days">
              {t("projectClosure.settings.warrantyReminder.days")}
            </Label>
            <Input
              id="warranty-reminder-days"
              type="number"
              min={1}
              max={max}
              value={days}
              aria-describedby={settingsSectionDescriptionId("warranty-reminder")}
              disabled={busy || !canManage}
              onChange={(event) => setDays(event.target.value)}
            />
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
