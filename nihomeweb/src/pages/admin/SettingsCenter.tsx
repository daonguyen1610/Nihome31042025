import { useUiError } from "@/hooks/useUiError";
import { forgetUploadLimit } from "@/hooks/useUploadLimit";
import { useConfirm } from "@/components/ui/confirmation";
import type { LucideIcon } from "lucide-react";
import { useCallback, useEffect, useRef, useState } from "react";
import { useSearchParams } from "react-router-dom";
import {
  ExternalLink,
  FileText,
  Award,
  Gavel,
  HardDrive,
  PencilRuler,
  Receipt,
  LogOut,
  Map as MapIcon,
  RefreshCw,
  Save,
  ShieldCheck,
  FileSearch,
  Users,
  ClipboardList,
  FolderOpen,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import {
  adminApi,
  type GoogleDriveAdminStatusResponse,
  type UploadLimitKind,
  type OtpSettingsResponse,
} from "@/services/adminApi";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import CmSchedulePolicy from "./settings/CmSchedulePolicy";
import VariationOrderLimit from "./settings/VariationOrderLimit";
import ProcurementApprovalLimit from "./settings/ProcurementApprovalLimit";
import RfqMinimumQuotes from "./settings/RfqMinimumQuotes";
import ContractBoqCeilingMode from "./settings/ContractBoqCeilingMode";
import PaymentDemandSettings from "./settings/PaymentDemandSettings";
import QuoteMarginThreshold from "./settings/QuoteMarginThreshold";
import WarrantyReminderDays from "./settings/WarrantyReminderDays";
import CompanyEmailDomain from "./settings/CompanyEmailDomain";
import ComplaintHandlingDays from "./settings/ComplaintHandlingDays";
import EquipmentReminderDays from "./settings/EquipmentReminderDays";
import ResourceRequestLeadDays from "./settings/ResourceRequestLeadDays";
import ArchiveRetentionDays from "./settings/ArchiveRetentionDays";
import MyWorkDueSoon from "./settings/MyWorkDueSoon";
import WorkTaskOverdueReminder from "./settings/WorkTaskOverdueReminder";
import WeeklySummaryTime from "./settings/WeeklySummaryTime";
import DisplaySettingsTab from "./settings/DisplaySettingsTab";
import SlideshowSettings from "./settings/SlideshowSettings";
import GoogleDriveConfigurationForm from "./settings/GoogleDriveConfigurationForm";
import SettingsSection from "./settings/SettingsSection";
import { settingsSectionId } from "./settings/settingsSectionIds";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { formatNumber } from "@/lib/displaySettings";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { PageHeader, PageTabs } from "@/components/admin/ListLayout";
import { cn } from "@/lib/utils";
import { InfoTip } from "@/components/ui/info-tip";

// Every setting here persists through a real backend endpoint. Company info,
// feature-flag toggles and generic social/SEO toggles used to live here but
// were localStorage-only mocks; they were removed because they violated the
// "no dead code / no hardcode" rule.
type Tab = "general" | "limits" | "files" | "content" | "drive";
type SectionKey =
  | "display"
  | "cm-schedule"
  | "my-work"
  | "work-task-overdue"
  | "variation-order-limit"
  | "procurement-limit"
  | "rfq-minimum-quotes"
  | "contract-boq-ceiling"
  | "payment-demands"
  | "quote-margin-threshold"
  | "warranty-reminder"
  | "company-email-domain"
  | "complaint-handling-days"
  | "warranty-handling-days"
  | "equipment-reminder"
  | "resource-request-lead"
  | "archive-retention"
  | "security"
  | "contracts"
  | "design-files"
  | "tender-files"
  | "capability-files"
  | "quote-files"
  | "rfq-files"
  | "customer-files"
  | "work-task-files"
  | "project-document-files"
  | "map"
  | "slideshow";
type OtpSettingsKey = keyof OtpSettingsResponse;

const tabs: { key: Tab; labelKey: string }[] = [
  { key: "general", labelKey: "settings.general.tab" },
  { key: "limits", labelKey: "settings.limits.tab" },
  { key: "files", labelKey: "settings.files.tab" },
  { key: "content", labelKey: "settings.content.tab" },
  { key: "drive", labelKey: "settings.drive.tab" },
];

// A page holds at most six tabs and no menu inside a tab, so each section sits in the tab it belongs to.
const sectionTab: Record<SectionKey, Tab> = {
  display: "general",
  "cm-schedule": "general",
  "my-work": "general",
  "work-task-overdue": "general",
  security: "general",
  "company-email-domain": "general",
  "variation-order-limit": "limits",
  "procurement-limit": "limits",
  "rfq-minimum-quotes": "limits",
  "contract-boq-ceiling": "limits",
  "payment-demands": "limits",
  "quote-margin-threshold": "limits",
  "warranty-reminder": "limits",
  "complaint-handling-days": "limits",
  "warranty-handling-days": "limits",
  "equipment-reminder": "limits",
  "resource-request-lead": "limits",
  "archive-retention": "limits",
  contracts: "files",
  "design-files": "files",
  "tender-files": "files",
  "capability-files": "files",
  "quote-files": "files",
  "rfq-files": "files",
  "customer-files": "files",
  "work-task-files": "files",
  "project-document-files": "files",
  map: "content",
  slideshow: "content",
};

const isTab = (value: string | null): value is Tab => tabs.some((tab) => tab.key === value);

const isSectionKey = (value: string | null): value is SectionKey =>
  value !== null && Object.keys(sectionTab).includes(value);

const DRIVE_STATUS_KEYS: Record<GoogleDriveAdminStatusResponse["status"], string> = {
  Disabled: "settings.drive.status.disabled",
  Connected: "settings.drive.status.connected",
  ReadOnly: "settings.drive.status.readOnly",
  InvalidRoot: "settings.drive.status.invalidRoot",
  ReconnectRequired: "settings.drive.status.reconnectRequired",
  ConfigurationError: "settings.drive.status.configurationError",
  Unavailable: "settings.drive.status.unavailable",
};

const DRIVE_ERROR_KEYS: Partial<Record<GoogleDriveAdminStatusResponse["status"], string>> = {
  InvalidRoot: "settings.drive.error.invalidRoot",
  ReconnectRequired: "settings.drive.error.reconnectRequired",
  ConfigurationError: "settings.drive.error.configuration",
  Unavailable: "settings.drive.error.unavailableRetrying",
};

const DRIVE_UNAVAILABLE_RECHECK_MS = 30_000;

const DRIVE_OAUTH_RESULT_KEYS: Record<string, string> = {
  denied: "settings.drive.oauth.denied",
  invalid_state: "settings.drive.oauth.invalid_state",
  authorization_expired: "settings.drive.oauth.authorization_expired",
  missing_refresh_token: "settings.drive.oauth.missing_refresh_token",
  root_validation_failed: "settings.drive.oauth.root_validation_failed",
  configuration_changed: "settings.drive.oauth.configuration_changed",
  failed: "settings.drive.oauth.failed",
};

const DRIVE_OAUTH_MESSAGE = "nicon.google-drive.oauth";

const OtpToggleControl = ({
  label,
  description,
  enabled,
  disabled,
  saving,
  savingLabel,
  onToggle,
}: {
  label: string;
  description: string;
  enabled: boolean;
  disabled: boolean;
  saving: boolean;
  savingLabel: string;
  onToggle: (value: boolean) => void;
}) => (
  <div className="flex items-start justify-between gap-6 py-4 first:pt-0 last:pb-0">
    <div className="min-w-0">
      <p className="text-sm font-medium">{label}</p>
      <p className="mt-1 text-sm text-muted-foreground">{description}</p>
      {saving && (
        <p role="status" className="mt-1 text-xs font-medium text-primary">
          {savingLabel}
        </p>
      )}
    </div>
    <Switch
      checked={enabled}
      onCheckedChange={onToggle}
      disabled={disabled}
      aria-label={label}
      className="mt-0.5 shrink-0"
    />
  </div>
);

/* ─── Security tab: OTP toggles (the only real feature that was in
   the old "General" tab). Everything else on the old tab was
   localStorage-only. ─── */
const SecurityTab = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const [otpSettings, setOtpSettings] = useState<OtpSettingsResponse | null>(null);
  const [otpLoading, setOtpLoading] = useState(true);
  const [otpLoadFailed, setOtpLoadFailed] = useState(false);
  const [otpSavingKey, setOtpSavingKey] = useState<OtpSettingsKey | null>(null);

  const loadOtpSettings = useCallback(async () => {
    setOtpLoading(true);
    setOtpLoadFailed(false);
    try {
      const { data } = await adminApi.getOtpSettings();
      setOtpSettings(data);
    } catch {
      setOtpLoadFailed(true);
      setOtpSettings(null);
    } finally {
      setOtpLoading(false);
    }
  }, []);

  useEffect(() => {
    void loadOtpSettings();
  }, [loadOtpSettings]);

  const updateOtpSetting = async (key: OtpSettingsKey, value: boolean) => {
    if (!otpSettings || otpSavingKey) return;

    const previous = otpSettings;
    const next = { ...previous, [key]: value };

    setOtpSettings(next);
    setOtpSavingKey(key);
    setOtpLoadFailed(false);

    try {
      const { data } = await adminApi.updateOtpSettings(next);
      setOtpSettings(data);
      toast({ title: t("settings.saved") });
    } catch {
      setOtpSettings(previous);
      toast({
        title: t("common.error"),
        description: t("set.otp.saveError"),
        variant: "destructive",
      });
    } finally {
      setOtpSavingKey(null);
    }
  };

  return (
    <SettingsSection
      sectionKey="security"
      icon={ShieldCheck}
      title={t("settings.tab.security")}
      description={t("settings.security.desc")}
    >
      {otpLoading ? (
        <PageLoading />
      ) : otpLoadFailed || !otpSettings ? (
        <PageError message={t("set.otp.loadError")} onRetry={loadOtpSettings} />
      ) : (
        <div className="max-w-2xl divide-y">
          <OtpToggleControl
            label={t("set.otp.forgotLabel")}
            description={t("set.otp.forgotDesc")}
            enabled={otpSettings.enableOtpForForgotPassword}
            disabled={otpSavingKey !== null}
            saving={otpSavingKey === "enableOtpForForgotPassword"}
            savingLabel={t("set.otp.saving")}
            onToggle={(value) => updateOtpSetting("enableOtpForForgotPassword", value)}
          />
        </div>
      )}
    </SettingsSection>
  );
};

/* ─── Map tab: Google Maps embed URL (real backend). ─── */
const MapTab = () => {
  const { t } = useI18n();
  const { toast } = useToast();
  const [url, setUrl] = useState<string>("");
  const [savedUrl, setSavedUrl] = useState<string>("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const { data } = await adminApi.getMapEmbed();
        if (cancelled) return;
        const value = data.mapEmbedUrl ?? "";
        setUrl(value);
        setSavedUrl(value);
      } catch {
        if (!cancelled) {
          toast({
            title: t("common.error"),
            description: t("settings.map.loadError"),
            variant: "destructive",
          });
        }
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, [toast, t]);

  const save = async () => {
    const trimmed = url.trim();
    setSaving(true);
    try {
      const { data } = await adminApi.updateMapEmbed({ mapEmbedUrl: trimmed ? trimmed : null });
      const value = data.mapEmbedUrl ?? "";
      setUrl(value);
      setSavedUrl(value);
      toast({ title: t("settings.map.saved") });
    } catch {
      toast({
        title: t("common.error"),
        description: t("settings.map.saveError"),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  const previewUrl = savedUrl || url.trim();

  return (
    <SettingsSection
      sectionKey="map"
      icon={MapIcon}
      title={t("settings.map.title")}
      description={t("settings.map.urlHint")}
    >
      {loading ? (
        <PageLoading />
      ) : (
        <div className="space-y-6">
          <div className="max-w-2xl space-y-3">
            <div className="space-y-1.5">
              <Label htmlFor="map-embed-url">{t("settings.map.url")}</Label>
              <Input
                id="map-embed-url"
                value={url}
                onChange={(e) => setUrl(e.target.value)}
                placeholder="https://www.google.com/maps/embed?pb=..."
                className="h-9"
              />
            </div>
            <Button
              variant={url === savedUrl ? "outline" : "default"}
              onClick={save}
              disabled={saving || url === savedUrl}
            >
              <Save className="mr-1.5 h-4 w-4" /> {saving ? t("common.saving") : t("common.save")}
            </Button>
          </div>

          <div className="border-t pt-5">
            <h3 className="text-sm font-medium">{t("settings.map.preview")}</h3>
            <div className="mt-3">
              {previewUrl ? (
                <iframe
                  key={previewUrl}
                  src={previewUrl}
                  title={t("settings.map.preview")}
                  className="h-96 w-full rounded-lg border"
                  loading="lazy"
                  referrerPolicy="no-referrer-when-downgrade"
                  allowFullScreen
                />
              ) : (
                <div className="flex h-96 w-full items-center justify-center rounded-lg border border-dashed bg-muted/40 text-sm text-muted-foreground">
                  {t("settings.map.previewEmpty")}
                </div>
              )}
            </div>
          </div>
        </div>
      )}
    </SettingsSection>
  );
};

const DriveTab = () => {
  const confirmAction = useConfirm();
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [searchParams, setSearchParams] = useSearchParams();
  const [status, setStatus] = useState<GoogleDriveAdminStatusResponse | null>(null);
  const [loading, setLoading] = useState(true);
  const [connecting, setConnecting] = useState(false);
  const [disconnecting, setDisconnecting] = useState(false);
  const [configurationVersion, setConfigurationVersion] = useState(0);
  const oauthPopup = useRef<Window | null>(null);
  const popupPoll = useRef<number | null>(null);
  const statusRequestId = useRef(0);
  const canManage = has(ADMIN_PERMS.settingsManage);

  const loadStatus = useCallback(async () => {
    const requestId = ++statusRequestId.current;
    setLoading(true);
    try {
      const { data } = await adminApi.getGoogleDriveAdminStatus();
      if (requestId === statusRequestId.current) setStatus(data);
    } catch {
      if (requestId === statusRequestId.current) {
        setStatus(null);
        toast({
          title: t("common.error"),
          description: t("settings.drive.loadError"),
          variant: "destructive",
        });
      }
    } finally {
      if (requestId === statusRequestId.current) setLoading(false);
    }
  }, [t, toast]);

  useEffect(() => {
    void loadStatus();
  }, [loadStatus]);

  // Each response is a new status object, so this re-arms until Drive answers again.
  useEffect(() => {
    if (status?.status !== "Unavailable") return;
    const timer = window.setTimeout(() => void loadStatus(), DRIVE_UNAVAILABLE_RECHECK_MS);
    return () => window.clearTimeout(timer);
  }, [status, loadStatus]);

  const showOAuthResult = useCallback(
    (result: string) => {
      const successful = result === "success";
      toast({
        title: t(successful ? "settings.drive.oauth.success" : "settings.drive.oauth.error"),
        description: successful
          ? undefined
          : t(DRIVE_OAUTH_RESULT_KEYS[result] ?? "settings.drive.oauth.failed"),
        variant: successful ? "default" : "destructive",
      });
      setConnecting(false);
      if (successful) setConfigurationVersion((value) => value + 1);
      void loadStatus();
    },
    [loadStatus, t, toast],
  );

  useEffect(() => {
    const result = searchParams.get("driveOAuth");
    if (!result) return;
    if (window.opener && window.opener !== window) {
      window.opener.postMessage({ type: DRIVE_OAUTH_MESSAGE, result }, window.location.origin);
      window.close();
      return;
    }
    showOAuthResult(result);
    const next = new URLSearchParams(searchParams);
    next.delete("driveOAuth");
    next.set("tab", "drive");
    setSearchParams(next, { replace: true });
  }, [searchParams, setSearchParams, showOAuthResult]);

  useEffect(() => {
    const onOAuthMessage = (event: MessageEvent) => {
      if (event.origin !== window.location.origin || event.source !== oauthPopup.current) return;
      if (
        !event.data ||
        event.data.type !== DRIVE_OAUTH_MESSAGE ||
        typeof event.data.result !== "string"
      )
        return;
      if (popupPoll.current !== null) window.clearInterval(popupPoll.current);
      popupPoll.current = null;
      oauthPopup.current?.close();
      oauthPopup.current = null;
      showOAuthResult(event.data.result);
    };
    window.addEventListener("message", onOAuthMessage);
    return () => {
      window.removeEventListener("message", onOAuthMessage);
      if (popupPoll.current !== null) window.clearInterval(popupPoll.current);
      oauthPopup.current?.close();
    };
  }, [showOAuthResult]);

  const connect = async () => {
    const switchingAccount = status?.hasStoredCredential === true;
    const width = 560;
    const height = 720;
    const left = Math.max(0, window.screenX + (window.outerWidth - width) / 2);
    const top = Math.max(0, window.screenY + (window.outerHeight - height) / 2);
    const openPopup = () =>
      window.open(
        "about:blank",
        "nicon-google-drive-oauth",
        `popup=yes,width=${width},height=${height},left=${left},top=${top}`,
      );
    // Open in the confirmation button's click event so popup blockers retain
    // the user's activation even though the continuation awaits the dialog.
    const confirmedPopup: { value: Window | null } = { value: null };
    if (
      switchingAccount &&
      !(await confirmAction(t("settings.drive.switchKeepConfirm"), {
        destructive: false,
        onConfirm: () => {
          confirmedPopup.value = openPopup();
        },
      }))
    )
      return;
    const popup = switchingAccount ? confirmedPopup.value : openPopup();
    if (!popup) {
      toast({
        title: t("common.error"),
        description: t("settings.drive.popupBlocked"),
        variant: "destructive",
      });
      return;
    }
    oauthPopup.current?.close();
    oauthPopup.current = popup;
    setConnecting(true);
    try {
      const { data } = await adminApi.startGoogleDriveOAuth();
      const authorizationUrl = new URL(data.authorizationUrl);
      if (
        authorizationUrl.protocol !== "https:" ||
        authorizationUrl.hostname !== "accounts.google.com"
      )
        throw new Error("Unexpected OAuth authorization URL");
      popup.location.assign(authorizationUrl.toString());
      popup.focus();
      popupPoll.current = window.setInterval(() => {
        if (!popup.closed) return;
        if (popupPoll.current !== null) window.clearInterval(popupPoll.current);
        popupPoll.current = null;
        oauthPopup.current = null;
        setConnecting(false);
        void loadStatus();
        toast({ description: t("settings.drive.popupClosed") });
      }, 500);
    } catch (reason) {
      popup.close();
      oauthPopup.current = null;
      setConnecting(false);
      // The server says what to fix (e.g. re-enter the Client Secret).
      toast({
        title: t("common.error"),
        description: uiError(reason, t("settings.drive.startError")),
        variant: "destructive",
      });
    }
  };

  const disconnect = async () => {
    if (!(await confirmAction(t("settings.drive.disconnectConfirm"), { destructive: false })))
      return;
    setDisconnecting(true);
    try {
      const { data } = await adminApi.disconnectGoogleDriveOAuth();
      toast({
        title: t("settings.drive.disconnectSuccess"),
        description:
          data.hadStoredCredential && !data.providerRevoked
            ? t("settings.drive.disconnectRevokeWarning")
            : undefined,
      });
      setConfigurationVersion((value) => value + 1);
      await loadStatus();
    } catch (reason) {
      await loadStatus();
      toast({
        title: t("common.error"),
        description: uiError(reason, t("settings.drive.disconnectError")),
        variant: "destructive",
      });
    } finally {
      setDisconnecting(false);
    }
  };

  return (
    <div className="space-y-4">
      <GoogleDriveConfigurationForm
        canManage={canManage}
        reloadKey={configurationVersion}
        onSaved={() => {
          setConfigurationVersion((value) => value + 1);
          void loadStatus();
        }}
        onTested={() => void loadStatus()}
      />
      <section className="erp-surface min-w-0 divide-y divide-border/80 rounded-xl border border-border bg-card">
        <div className="flex flex-col gap-4 p-5 sm:flex-row sm:items-start sm:justify-between">
          <div className="flex items-start gap-3">
            <HardDrive className="mt-0.5 h-5 w-5 shrink-0 text-primary" />
            <div>
              <h2 className="text-base font-semibold flex items-center gap-2">
                {t("settings.drive.title")}
                <InfoTip>{t("settings.drive.description")}</InfoTip>
              </h2>
            </div>
          </div>
          <Button type="button" variant="outline" size="sm" onClick={loadStatus} disabled={loading}>
            <RefreshCw className={`mr-1.5 h-4 w-4 ${loading ? "animate-spin" : ""}`} />
            {t("settings.drive.check")}
          </Button>
        </div>

        {loading && !status ? (
          <p className="p-5 text-sm text-muted-foreground">{t("common.loading")}</p>
        ) : !status ? (
          <p className="p-5 text-sm text-destructive">{t("settings.drive.loadError")}</p>
        ) : (
          <div className="space-y-5 p-5">
            <dl className="grid gap-x-6 gap-y-4 sm:grid-cols-2">
              <div className="min-w-0">
                <dt className="text-xs text-muted-foreground">
                  {t("settings.drive.connectionStatus")}
                </dt>
                <dd className="mt-1 text-sm font-medium text-foreground">
                  {t(DRIVE_STATUS_KEYS[status.status])}
                </dd>
              </div>
              <div className="min-w-0">
                <dt className="text-xs text-muted-foreground">{t("settings.drive.account")}</dt>
                <dd className="mt-1 break-words text-sm font-medium text-foreground">
                  {status.accountEmail || t("settings.drive.notAvailable")}
                </dd>
              </div>
            </dl>

            {DRIVE_ERROR_KEYS[status.status] && (
              <div className="rounded-lg border border-destructive/30 bg-destructive/10 p-4 text-sm text-destructive">
                {t(DRIVE_ERROR_KEYS[status.status] as string)}
              </div>
            )}

            {status.rootFolderName && (
              <div className="flex flex-col gap-2 border-t border-border/80 pt-4 sm:flex-row sm:items-center sm:justify-between">
                <dl className="min-w-0">
                  <dt className="text-xs text-muted-foreground">
                    {t("settings.drive.rootFolder")}
                  </dt>
                  <dd className="mt-1 break-words text-sm font-medium text-foreground">
                    {status.rootFolderName}
                  </dd>
                </dl>
                {status.rootFolderLink && (
                  <Button asChild variant="ghost" size="sm">
                    <a href={status.rootFolderLink} target="_blank" rel="noreferrer noopener">
                      <ExternalLink className="mr-1.5 h-4 w-4" />
                      {t("settings.drive.openFolder")}
                    </a>
                  </Button>
                )}
              </div>
            )}

            {canManage ? (
              <div className="flex flex-col gap-2 sm:flex-row sm:flex-wrap sm:items-center">
                <Button
                  type="button"
                  variant={status.hasStoredCredential ? "outline" : "default"}
                  onClick={connect}
                  disabled={connecting || disconnecting || !status.oauthConfigured}
                >
                  <HardDrive className="mr-1.5 h-4 w-4" />
                  {connecting
                    ? t("settings.drive.connecting")
                    : t(
                        status.hasStoredCredential
                          ? "settings.drive.switchAccount"
                          : "settings.drive.connect",
                      )}
                </Button>
                {status.hasStoredCredential && (
                  <Button
                    type="button"
                    variant="outline"
                    onClick={disconnect}
                    disabled={connecting || disconnecting}
                  >
                    <LogOut className="mr-1.5 h-4 w-4" />
                    {disconnecting
                      ? t("settings.drive.disconnecting")
                      : t("settings.drive.disconnect")}
                  </Button>
                )}
                {!status.oauthConfigured && (
                  <p className="text-xs text-destructive">
                    {t("settings.drive.oauthNotConfigured")}
                  </p>
                )}
              </div>
            ) : (
              <p className="text-xs text-muted-foreground">
                {t("settings.drive.managePermissionRequired")}
              </p>
            )}
          </div>
        )}
        <p className="px-5 py-3 text-xs text-muted-foreground">
          {t("settings.drive.help.stayConnected")}
        </p>
      </section>
    </div>
  );
};

/* ─── Settings Center ─── */
type UploadLimitResponse = { maxFileSizeMb: number; maxAllowedFileSizeMb: number };

// Stable references so the section's load callback does not change on every render.
const moduleUploadLimit = (kind: UploadLimitKind) => ({
  load: () => adminApi.getUploadLimit(kind),
  save: async (maxFileSizeMb: number) => {
    const saved = await adminApi.updateUploadLimit(kind, maxFileSizeMb);
    forgetUploadLimit(kind);
    return saved;
  },
});
const contractUploadLimit = moduleUploadLimit("contracts");
const designUploadLimit = moduleUploadLimit("design");
const tenderUploadLimit = moduleUploadLimit("tenders");
const capabilityUploadLimit = moduleUploadLimit("capability");
const quoteUploadLimit = moduleUploadLimit("quotes");
const rfqUploadLimit = moduleUploadLimit("rfqs");
const customerUploadLimit = moduleUploadLimit("customers");
const workTaskUploadLimit = moduleUploadLimit("workTasks");
const projectDocumentUploadLimit = moduleUploadLimit("projectDocuments");

/** One per-file upload limit setting (contracts, design files). */
const UploadLimitTab = ({
  sectionKey,
  icon,
  keyPrefix,
  inputId,
  loadLimit,
  saveLimit,
}: {
  sectionKey: SectionKey;
  icon: LucideIcon;
  /** Translation prefix, e.g. "settings.contractUploads". */
  keyPrefix: string;
  inputId: string;
  loadLimit: () => Promise<{ data: UploadLimitResponse }>;
  saveLimit: (maxFileSizeMb: number) => Promise<{ data: UploadLimitResponse }>;
}) => {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [value, setValue] = useState("");
  const [savedValue, setSavedValue] = useState("");
  const [maxAllowed, setMaxAllowed] = useState<number | null>(null);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const canManage = has(ADMIN_PERMS.settingsManage);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      const { data } = await loadLimit();
      setValue(String(data.maxFileSizeMb));
      setSavedValue(String(data.maxFileSizeMb));
      setMaxAllowed(data.maxAllowedFileSizeMb);
    } catch {
      setError(t(`${keyPrefix}.loadError`));
    } finally {
      setLoading(false);
    }
  }, [t, keyPrefix, loadLimit]);

  useEffect(() => {
    void load();
  }, [load]);

  const save = async () => {
    const parsed = Number(value);
    if (maxAllowed === null || !Number.isSafeInteger(parsed) || parsed < 1 || parsed > maxAllowed) {
      setError(t(`${keyPrefix}.invalidRange`, { max: formatNumber(maxAllowed ?? 0, lang) }));
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const { data } = await saveLimit(parsed);
      setValue(String(data.maxFileSizeMb));
      setSavedValue(String(data.maxFileSizeMb));
      setMaxAllowed(data.maxAllowedFileSizeMb);
      toast({ title: t("settings.saved") });
    } catch {
      setError(t(`${keyPrefix}.saveError`));
    } finally {
      setSaving(false);
    }
  };

  return (
    <SettingsSection
      sectionKey={sectionKey}
      icon={icon}
      title={t(`${keyPrefix}.title`)}
      description={t(`${keyPrefix}.description`)}
    >
      {loading ? (
        <PageLoading />
      ) : (
        <div className="max-w-2xl space-y-3">
          <Label htmlFor={inputId}>{t(`${keyPrefix}.label`)}</Label>
          <Input
            id={inputId}
            type="number"
            inputMode="numeric"
            value={value}
            disabled={!canManage || saving || maxAllowed === null}
            onChange={(event) => setValue(event.target.value)}
            className="max-w-40"
          />
          {maxAllowed !== null ? (
            <p className="text-sm text-muted-foreground">
              {t(`${keyPrefix}.maximum`, { max: formatNumber(maxAllowed, lang) })}
            </p>
          ) : null}
          {error ? (
            <p role="alert" className="text-sm text-destructive">
              {error}
            </p>
          ) : null}
          <div className="flex flex-wrap gap-2">
            {canManage ? (
              <Button
                variant={value === savedValue ? "outline" : "default"}
                disabled={saving || value === savedValue}
                onClick={() => void save()}
              >
                {t("common.save")}
              </Button>
            ) : null}
            {error ? (
              <Button variant="outline" onClick={() => void load()}>
                {t("common.retry")}
              </Button>
            ) : null}
          </div>
        </div>
      )}
    </SettingsSection>
  );
};

const SettingsCenter = () => {
  const { t } = useI18n();
  const [searchParams, setSearchParams] = useSearchParams();
  const rawTab = searchParams.get("tab");
  const requestedSection = searchParams.get("section");
  // Older links named the section as the tab, or gave only a section. Send them to its tab.
  const targetSection = isSectionKey(requestedSection)
    ? requestedSection
    : isSectionKey(rawTab)
      ? rawTab
      : null;
  const activeTab: Tab =
    rawTab === "drive"
      ? "drive"
      : targetSection
        ? sectionTab[targetSection]
        : isTab(rawTab)
          ? rawTab
          : "general";

  useEffect(() => {
    if (!targetSection || (rawTab === activeTab && requestedSection === targetSection)) return;
    const next = new URLSearchParams(searchParams);
    next.set("tab", activeTab);
    next.set("section", targetSection);
    setSearchParams(next, { replace: true });
  }, [activeTab, rawTab, requestedSection, targetSection, searchParams, setSearchParams]);

  useEffect(() => {
    if (activeTab === "drive" || !targetSection) return;
    const target = document.getElementById(settingsSectionId(targetSection));
    if (!target) return;

    // Sections above the target fill in as their settings load, pushing it
    // down; keep it anchored while the sheet changes size, and hand scrolling
    // back the moment the user takes over.
    let cancelled = false;
    let timer: number | undefined;
    const align = () => {
      if (!cancelled) target.scrollIntoView({ block: "start", behavior: "instant" });
    };
    const scheduleAlign = () => {
      window.clearTimeout(timer);
      timer = window.setTimeout(align, 50);
    };
    // A short highlight tells the person which section the link meant.
    target.dataset.arrived = "true";
    const clearArrival = window.setTimeout(() => delete target.dataset.arrived, 2500);
    const sheet = target.parentElement;
    const resizeObserver = sheet ? new ResizeObserver(scheduleAlign) : null;
    if (sheet) resizeObserver?.observe(sheet);
    const stop = () => {
      cancelled = true;
      resizeObserver?.disconnect();
      window.clearTimeout(timer);
    };
    for (const event of ["wheel", "touchstart", "keydown"] as const)
      window.addEventListener(event, stop, { passive: true, once: true });
    const giveUp = window.setTimeout(stop, 6000);
    align();
    return () => {
      cancelled = true;
      window.clearTimeout(clearArrival);
      delete target.dataset.arrived;
      window.clearTimeout(giveUp);
      window.clearTimeout(timer);
      resizeObserver?.disconnect();
      for (const event of ["wheel", "touchstart", "keydown"] as const)
        window.removeEventListener(event, stop);
    };
  }, [activeTab, targetSection]);

  const onChangeTab = (value: string) => {
    if (!isTab(value)) return;
    setSearchParams(value === "general" ? {} : { tab: value }, { replace: true });
    window.scrollTo({ top: 0 });
  };

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader title={t("settings.title")} description={t("settings.centerDesc")} />

        <PageTabs
          label={t("settings.title")}
          value={activeTab}
          onChange={onChangeTab}
          tabs={tabs.map((tab) => ({ value: tab.key, label: t(tab.labelKey) }))}
        />

        {activeTab === "general" ? (
          <div className="min-w-0 rounded-lg border bg-card">
            <DisplaySettingsTab />
            <CmSchedulePolicy />
            <MyWorkDueSoon />
            <WorkTaskOverdueReminder />
            <WeeklySummaryTime />
            <CompanyEmailDomain />
            {import.meta.env.DEV && <SecurityTab />}
          </div>
        ) : activeTab === "limits" ? (
          <div className="min-w-0 rounded-lg border bg-card">
            <VariationOrderLimit />
            <ProcurementApprovalLimit />
            <RfqMinimumQuotes />
            <ContractBoqCeilingMode />
            <PaymentDemandSettings />
            <QuoteMarginThreshold />
            <WarrantyReminderDays />
            <ComplaintHandlingDays />
            <EquipmentReminderDays />
            <ResourceRequestLeadDays />
            <ArchiveRetentionDays />
          </div>
        ) : activeTab === "files" ? (
          <div className="space-y-6">
            <div className="space-y-3">
              <h2 className="text-sm font-medium text-muted-foreground">
                {t("settings.files.groupProject")}
              </h2>
              <div className="min-w-0 rounded-lg border bg-card">
                <UploadLimitTab
                  sectionKey="contracts"
                  icon={FileText}
                  keyPrefix="settings.contractUploads"
                  inputId="contract-upload-limit"
                  loadLimit={contractUploadLimit.load}
                  saveLimit={contractUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="design-files"
                  icon={PencilRuler}
                  keyPrefix="settings.designUploads"
                  inputId="design-upload-limit"
                  loadLimit={designUploadLimit.load}
                  saveLimit={designUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="tender-files"
                  icon={Gavel}
                  keyPrefix="settings.tenderUploads"
                  inputId="tender-upload-limit"
                  loadLimit={tenderUploadLimit.load}
                  saveLimit={tenderUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="capability-files"
                  icon={Award}
                  keyPrefix="settings.capabilityUploads"
                  inputId="capability-upload-limit"
                  loadLimit={capabilityUploadLimit.load}
                  saveLimit={capabilityUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="project-document-files"
                  icon={FolderOpen}
                  keyPrefix="settings.projectDocumentUploads"
                  inputId="project-document-upload-limit"
                  loadLimit={projectDocumentUploadLimit.load}
                  saveLimit={projectDocumentUploadLimit.save}
                />
              </div>
            </div>
            <div className="space-y-3">
              <h2 className="text-sm font-medium text-muted-foreground">
                {t("settings.files.groupSales")}
              </h2>
              <div className="min-w-0 rounded-lg border bg-card">
                <UploadLimitTab
                  sectionKey="quote-files"
                  icon={Receipt}
                  keyPrefix="settings.quoteUploads"
                  inputId="quote-upload-limit"
                  loadLimit={quoteUploadLimit.load}
                  saveLimit={quoteUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="rfq-files"
                  icon={FileSearch}
                  keyPrefix="settings.rfqUploads"
                  inputId="rfq-upload-limit"
                  loadLimit={rfqUploadLimit.load}
                  saveLimit={rfqUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="customer-files"
                  icon={Users}
                  keyPrefix="settings.customerUploads"
                  inputId="customer-upload-limit"
                  loadLimit={customerUploadLimit.load}
                  saveLimit={customerUploadLimit.save}
                />
                <UploadLimitTab
                  sectionKey="work-task-files"
                  icon={ClipboardList}
                  keyPrefix="settings.workTaskUploads"
                  inputId="work-task-upload-limit"
                  loadLimit={workTaskUploadLimit.load}
                  saveLimit={workTaskUploadLimit.save}
                />
              </div>
            </div>
          </div>
        ) : activeTab === "content" ? (
          <div className="min-w-0 rounded-lg border bg-card">
            <MapTab />
            <SlideshowSettings />
          </div>
        ) : (
          <DriveTab />
        )}
      </div>
    </AdminLayout>
  );
};

export default SettingsCenter;
