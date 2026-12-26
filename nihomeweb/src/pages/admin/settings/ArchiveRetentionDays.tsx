import { useEffect, useState } from "react";
import { Archive } from "lucide-react";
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

export default function ArchiveRetentionDays() {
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
  const value = Number(days);
  const valid = Number.isInteger(value) && value >= 1 && value <= max;

  useEffect(() => {
    let active = true;
    setError(null);
    void adminApi
      .archiveRetentionDays()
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
    if (!canManage || !valid || busy) return;
    setBusy(true);
    try {
      const { data } = await adminApi.setArchiveRetentionDays(value);
      setDays(String(data.days));
      setSaved(String(data.days));
      setMax(data.max);
      toast({ title: t("archiveRetention.saved") });
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <SettingsSection
      sectionKey="archive-retention"
      icon={Archive}
      title={t("archiveRetention.title")}
      description={t("archiveRetention.description")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((current) => current + 1)} />
      ) : max === 0 ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="w-64 max-w-full space-y-1.5">
            <Label htmlFor="archive-retention-days">{t("archiveRetention.days")}</Label>
            <Input
              id="archive-retention-days"
              type="number"
              min={1}
              max={max}
              value={days}
              aria-describedby={settingsSectionDescriptionId("archive-retention")}
              aria-invalid={!valid}
              disabled={busy || !canManage}
              onChange={(event) => setDays(event.target.value)}
            />
            {!valid && (
              <p className="text-sm text-destructive">
                {t("archiveRetention.error.invalidDays", { max })}
              </p>
            )}
          </div>
          {canManage && (
            <Button
              variant={days === saved ? "outline" : "default"}
              disabled={busy || !valid}
              onClick={() => void save()}
            >
              {t(busy ? "common.saving" : "common.save")}
            </Button>
          )}
        </div>
      )}
    </SettingsSection>
  );
}
