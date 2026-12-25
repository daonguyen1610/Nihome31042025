import { useEffect, useState } from "react";
import { ShieldAlert } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Label } from "@/components/ui/label";
import { RadioGroup, RadioGroupItem } from "@/components/ui/radio-group";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { constructionApi } from "@/services/admin/constructionApi";
import type { BoqCeilingMode } from "@/services/admin/types/contracts";
import SettingsSection from "./SettingsSection";
import { settingsSectionDescriptionId } from "./settingsSectionIds";

const MODES: BoqCeilingMode[] = ["Warn", "Block"];

/** What a purchase contract or RFQ award over the contract BOQ does: warn, or block (#643). */
export default function ContractBoqCeilingMode() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [saved, setSaved] = useState<BoqCeilingMode | null>(null);
  const [mode, setMode] = useState<BoqCeilingMode | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);
  const canManage = has(ADMIN_PERMS.settingsManage);

  useEffect(() => {
    let active = true;
    setError(null);
    void constructionApi
      .contractBoqCeilingMode()
      .then(({ data }) => {
        if (!active) return;
        setSaved(data.mode);
        setMode(data.mode);
      })
      .catch((cause) => active && setError(uiError(cause)));
    return () => {
      active = false;
    };
  }, [revision, uiError]);

  async function save() {
    if (mode === null) return;
    setBusy(true);
    setError(null);
    try {
      const { data } = await constructionApi.setContractBoqCeilingMode(mode);
      setSaved(data.mode);
      setMode(data.mode);
      toast({ title: t("contracts.boqCeiling.setting.saved") });
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setBusy(false);
    }
  }

  return (
    <SettingsSection
      sectionKey="contract-boq-ceiling"
      icon={ShieldAlert}
      title={t("contracts.boqCeiling.setting.title")}
      description={t("contracts.boqCeiling.setting.hint")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : mode === null ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <RadioGroup
            value={mode}
            aria-label={t("contracts.boqCeiling.setting.label")}
            aria-describedby={settingsSectionDescriptionId("contract-boq-ceiling")}
            disabled={busy || !canManage}
            onValueChange={(value) => setMode(value as BoqCeilingMode)}
            className="max-w-2xl gap-3"
          >
            {MODES.map((option) => (
              <div key={option} className="flex items-center gap-2.5">
                <RadioGroupItem value={option} id={`contract-boq-ceiling-${option}`} />
                <Label htmlFor={`contract-boq-ceiling-${option}`} className="font-normal">
                  {t(`contracts.boqCeiling.setting.${option}`)}
                </Label>
              </div>
            ))}
          </RadioGroup>
          <Button
            variant={mode === saved ? "outline" : "default"}
            disabled={busy || !canManage || mode === saved}
            onClick={() => void save()}
          >
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
