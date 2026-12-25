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
import { constructionApi } from "@/services/admin/constructionApi";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

/** Limit A of the NICON approval matrix: a material request up to it is approved by the PM, above it by BGĐ. */
export default function ProcurementApprovalLimit() {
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
    void constructionApi
      .procurementLimit()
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
      const { data } = await constructionApi.setProcurementLimit(value);
      setValue(data.limit);
      setSaved(data.limit);
      toast({ title: t("procurement.limit.saved") });
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }
  return (
    <SettingsSection
      sectionKey="procurement-limit"
      icon={Scale}
      title={t("procurement.limit.title")}
      description={t("procurement.limit.hint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : !loaded ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="max-w-64 space-y-1.5">
            <Label htmlFor="procurement-limit-a">{t("procurement.limit.label")}</Label>
            <MoneyInput
              id="procurement-limit-a"
              value={value}
              aria-describedby={settingsSectionDescriptionId("procurement-limit")}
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
