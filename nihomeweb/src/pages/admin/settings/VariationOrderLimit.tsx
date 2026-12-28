import { useEffect, useState } from "react";
import { Scale } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { variationOrdersApi } from "@/services/variationOrdersApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

/** Limit B of the NICON approval matrix: a VO up to it is approved by the PM, above it by BGĐ. */
export default function VariationOrderLimit() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [value, setValue] = useState<number | null>(null);
  const [saved, setSaved] = useState<number | null>(null);
  const [loaded, setLoaded] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const canManage = has(ADMIN_PERMS.settingsManage);
  useEffect(() => {
    let active = true;
    setError(null);
    void variationOrdersApi
      .limit()
      .then(({ data }) => {
        if (!active) return;
        setValue(data.limit);
        setSaved(data.limit);
        setLoaded(true);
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
    setError(null);
    try {
      const { data } = await variationOrdersApi.setLimit(value);
      setValue(data.limit);
      setSaved(data.limit);
      toast({ title: t("variationOrders.limitSaved") });
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }
  return (
    <SettingsSection
      sectionKey="variation-order-limit"
      icon={Scale}
      title={t("variationOrders.limitTitle")}
      description={t("variationOrders.grossLimitHint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : !loaded ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="max-w-64 space-y-1.5">
            <Label htmlFor="vo-limit-b">{t("variationOrders.limitLabel")}</Label>
            <MoneyInput
              id="vo-limit-b"
              value={value}
              aria-describedby={settingsSectionDescriptionId("variation-order-limit")}
              disabled={busy || !canManage}
              onChange={setValue}
            />
          </div>
          <Button
            variant={value === saved ? "outline" : "default"}
            disabled={
              busy || !canManage || (value !== null && (!Number.isFinite(value) || value < 0))
            }
            onClick={() => void save()}
          >
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
