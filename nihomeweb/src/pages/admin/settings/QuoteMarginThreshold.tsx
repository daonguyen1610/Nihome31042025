import { useEffect, useState } from "react";
import { Percent } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi } from "@/services/adminApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";
import { formatNumber } from "@/lib/displaySettings";

/** Lowest expected margin a quote may have to be sent for approval. Empty means no minimum. */
export default function QuoteMarginThreshold() {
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
    void adminApi
      .quoteMarginThreshold()
      .then(({ data }) => {
        if (!active) return;
        setValue(data.percent);
        setSaved(data.percent);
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
      const { data } = await adminApi.setQuoteMarginThreshold(value);
      setValue(data.percent);
      setSaved(data.percent);
      toast({ title: t("quotes.marginThreshold.saved") });
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }
  return (
    <SettingsSection
      sectionKey="quote-margin-threshold"
      icon={Percent}
      title={t("quotes.marginThreshold.title")}
      description={t("quotes.marginThreshold.hint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : !loaded ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="max-w-40 space-y-1.5">
            <Label htmlFor="quote-margin-threshold">{t("quotes.marginThreshold.label")}</Label>
            <MoneyInput
              id="quote-margin-threshold"
              value={value ?? 0}
              decimalScale={1}
              aria-describedby={settingsSectionDescriptionId("quote-margin-threshold")}
              disabled={busy || !canManage}
              onChange={(next) => setValue(next === 0 ? null : next)}
            />
          </div>
          <Button
            variant={value === saved ? "outline" : "default"}
            disabled={
              busy ||
              !canManage ||
              (value !== null && (!Number.isFinite(value) || value < 0 || value > 100))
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
