import { useEffect, useState } from "react";
import { AtSign } from "lucide-react";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { PageError, PageLoading } from "@/components/PageState";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { adminApi } from "@/services/adminApi";
import type { BlockedAccount, CompanyEmailDomainSetting } from "@/services/admin/contentApi";
import SettingsSection from "./SettingsSection";

/** Limits sign-in and account email to one company domain. */
export default function CompanyEmailDomain() {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const confirm = useConfirm();
  const { has } = usePermissions();
  const canManage = has(ADMIN_PERMS.settingsManage);
  const [saved, setSaved] = useState<CompanyEmailDomainSetting | null>(null);
  const [domain, setDomain] = useState("");
  const [restrict, setRestrict] = useState(false);
  // The preview belongs to one typed domain; Save waits until it matches the field.
  const [preview, setPreview] = useState<{ domain: string; accounts: BlockedAccount[] }>();
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [revision, setRevision] = useState(0);

  useEffect(() => {
    let active = true;
    setError(null);
    void adminApi
      .getCompanyEmailDomain()
      .then(({ data }) => {
        if (!active) return;
        setSaved(data);
        setDomain(data.domain);
        setRestrict(data.restrict);
      })
      .catch((cause) => {
        if (active) setError(uiError(cause));
      });
    return () => {
      active = false;
    };
  }, [revision, uiError]);

  useEffect(() => {
    let active = true;
    setPreview(undefined);
    if (!canManage || !domain.includes(".")) return;
    void adminApi
      .blockedByEmailDomain(domain)
      .then(({ data }) => {
        if (active) setPreview({ domain, accounts: data });
      })
      // A half-typed or invalid domain is refused, so Save stays off.
      .catch(() => undefined);
    return () => {
      active = false;
    };
  }, [domain, canManage]);

  const previewed = preview?.domain === domain;
  const blocked = previewed ? preview.accounts : [];

  async function save() {
    if (
      restrict &&
      !(await confirm(t("adminSettings.emailDomain.confirmOn", { domain, count: blocked.length }), {
        confirmLabel: t("common.save"),
      }))
    )
      return;
    setBusy(true);
    try {
      const { data } = await adminApi.setCompanyEmailDomain({ domain, restrict });
      setSaved(data);
      setDomain(data.domain);
      toast({ title: t("adminSettings.emailDomain.saved") });
    } catch (cause) {
      toast({ variant: "destructive", title: uiError(cause) });
    } finally {
      setBusy(false);
    }
  }

  const changed = saved !== null && (saved.domain !== domain || saved.restrict !== restrict);

  return (
    <SettingsSection
      sectionKey="company-email-domain"
      icon={AtSign}
      title={t("adminSettings.emailDomain.title")}
      description={t("adminSettings.emailDomain.intro")}
    >
      {error ? (
        <PageError message={error} onRetry={() => setRevision((x) => x + 1)} />
      ) : saved === null ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-4">
          <div className="max-w-64 space-y-1.5">
            <Label htmlFor="company-email-domain">{t("adminSettings.emailDomain.domain")}</Label>
            <Input
              id="company-email-domain"
              value={domain}
              maxLength={253}
              disabled={busy || !canManage}
              onChange={(event) => setDomain(event.target.value.trim().toLowerCase())}
            />
          </div>
          <label className="flex items-center gap-2 text-sm">
            <Switch
              aria-label={t("adminSettings.emailDomain.restrict")}
              checked={restrict}
              disabled={busy || !canManage}
              onCheckedChange={setRestrict}
            />
            {t("adminSettings.emailDomain.restrict")}
          </label>
          {blocked.length > 0 && (
            <div className="space-y-1 text-sm">
              <p>{t("adminSettings.emailDomain.blocked", { count: blocked.length })}</p>
              <ul className="text-muted-foreground [overflow-wrap:anywhere]">
                {blocked.map((account) => (
                  <li key={account.id}>
                    {account.fullName ? `${account.fullName} · ` : ""}
                    {account.email}
                  </li>
                ))}
              </ul>
            </div>
          )}
          <Button
            variant={!changed ? "outline" : "default"}
            disabled={busy || !canManage || !changed || (restrict && !previewed)}
            onClick={() => void save()}
          >
            {t("common.save")}
          </Button>
        </div>
      )}
    </SettingsSection>
  );
}
