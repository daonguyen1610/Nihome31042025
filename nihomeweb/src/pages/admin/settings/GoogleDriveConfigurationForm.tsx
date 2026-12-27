import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { useEffect, useState } from "react";
import { AlertTriangle, BookOpen, CheckCircle2, RefreshCw, Save, Trash2 } from "lucide-react";
import {
  Accordion,
  AccordionContent,
  AccordionItem,
  AccordionTrigger,
} from "@/components/ui/accordion";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type GoogleDriveAdminConfigurationResponse,
  type GoogleDriveConnectionTestResponse,
  type GoogleDriveFolderConfiguration,
  type UpdateGoogleDriveConfigurationRequest,
} from "@/services/adminApi";
import { InfoTip } from "@/components/ui/info-tip";
import DriveFolderAccessList from "./DriveFolderAccessList";

// Listed in the order of the PRD v2 folder tree.
const FOLDER_FIELDS: Array<keyof GoogleDriveFolderConfiguration> = [
  "crmPreDesign",
  "surveyMedia",
  "financeContracts",
  "designConcept",
  "designBasic",
  "designIfc",
  "designShopDrawing",
  "legalPermits",
  "constructionPreparation",
  "constructionDiary",
  "constructionAcceptance",
  "hse",
  "quantitySurvey",
  "procurement",
  "finance",
  "handover",
];

const CLIENT_ID_PATTERN = /^[A-Za-z0-9._-]+\.apps\.googleusercontent\.com$/;
const DRIVE_ID_PATTERN = /^[A-Za-z0-9_-]{10,200}$/;
const INSTANCE_ID_PATTERN = /^[A-Za-z0-9._-]{3,100}$/;

const SETUP_STEPS = [
  "googleProject",
  "consentScreen",
  "oauthClient",
  "redirectUri",
  "credentials",
  "rootFolder",
  "deploymentValues",
  "saveAndConnect",
] as const;

function validate(
  form: GoogleDriveAdminConfigurationResponse,
  clientSecret: string,
  originalClientId: string,
): string | null {
  if (form.pollIntervalSeconds < 5 || form.pollIntervalSeconds > 300)
    return "settings.drive.validation.pollInterval";
  if (
    !Number.isInteger(form.fileCheckIntervalHours) ||
    form.fileCheckIntervalHours < 1 ||
    form.fileCheckIntervalHours > 168
  )
    return "settings.drive.validation.fileCheckInterval";
  const instanceId = form.instanceId.trim();
  if (instanceId && !INSTANCE_ID_PATTERN.test(instanceId))
    return "settings.drive.validation.instanceId";
  if (form.applicationName.trim().length > 100) return "settings.drive.validation.applicationName";
  const paths = FOLDER_FIELDS.map((field) => form.folders[field].trim());
  const hasAnyPath = paths.some(Boolean);
  if (
    hasAnyPath &&
    paths.some(
      (path) =>
        !path ||
        path.length > 500 ||
        path.startsWith("/") ||
        path.endsWith("/") ||
        path.includes("\\") ||
        path
          .split("/")
          .some(
            (segment) => !segment || segment === "." || segment === ".." || segment.length > 100,
          ),
    )
  )
    return "settings.drive.validation.folderPath";
  if (hasAnyPath && new Set(paths.map((path) => path.toLowerCase())).size !== paths.length)
    return "settings.drive.validation.folderDuplicate";
  const returnUrl = form.frontendReturnUrl.trim();
  if (
    returnUrl &&
    (returnUrl.length > 2048 ||
      !returnUrl.startsWith("/admin/") ||
      returnUrl.includes("\\") ||
      returnUrl.includes("#") ||
      Array.from(returnUrl).some((character) => {
        const code = character.charCodeAt(0);
        return code < 32 || code === 127;
      }))
  )
    return "settings.drive.validation.returnUrl";
  if (!form.enabled) return null;
  if (!CLIENT_ID_PATTERN.test(form.clientId.trim())) return "settings.drive.validation.clientId";
  if (form.clientId.trim() !== originalClientId && clientSecret.trim().length < 8)
    return "settings.drive.validation.clientSecretChangedClient";
  if (!form.hasClientSecret && clientSecret.trim().length < 8)
    return "settings.drive.validation.clientSecret";
  if (clientSecret.trim() && (clientSecret.trim().length < 8 || clientSecret.trim().length > 512))
    return "settings.drive.validation.clientSecret";
  try {
    const redirect = new URL(form.oAuthRedirectUri.trim());
    const loopbackHttp =
      redirect.protocol === "http:" &&
      ["localhost", "127.0.0.1", "::1"].includes(redirect.hostname);
    if (
      (redirect.protocol !== "https:" && !loopbackHttp) ||
      redirect.hash ||
      redirect.username ||
      redirect.password ||
      !redirect.pathname.endsWith("/api/site-settings/google-drive/oauth/callback")
    )
      return "settings.drive.validation.redirectUri";
  } catch {
    return "settings.drive.validation.redirectUri";
  }
  if (
    !returnUrl.startsWith("/admin/") ||
    returnUrl.startsWith("//") ||
    returnUrl.includes("\\") ||
    returnUrl.includes("#")
  )
    return "settings.drive.validation.returnUrl";
  if (!DRIVE_ID_PATTERN.test(form.rootFolderId.trim()))
    return "settings.drive.validation.rootFolderId";
  if (!INSTANCE_ID_PATTERN.test(instanceId)) return "settings.drive.validation.instanceId";
  if (!form.applicationName.trim() || form.applicationName.trim().length > 100)
    return "settings.drive.validation.applicationName";
  if (
    paths.some(
      (path) =>
        !path ||
        path.length > 500 ||
        path.startsWith("/") ||
        path.endsWith("/") ||
        path.includes("\\") ||
        path
          .split("/")
          .some(
            (segment) => !segment || segment === "." || segment === ".." || segment.length > 100,
          ),
    )
  )
    return "settings.drive.validation.folderPath";
  if (new Set(paths.map((path) => path.toLowerCase())).size !== paths.length)
    return "settings.drive.validation.folderDuplicate";
  return null;
}

type Props = {
  canManage: boolean;
  reloadKey: number;
  onSaved: () => void;
  onTested: () => void;
};

export default function GoogleDriveConfigurationForm({
  canManage,
  reloadKey,
  onSaved,
  onTested,
}: Props) {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const [form, setForm] = useState<GoogleDriveAdminConfigurationResponse | null>(null);
  const [originalClientId, setOriginalClientId] = useState("");
  const [savedForm, setSavedForm] = useState("");
  const [clientSecret, setClientSecret] = useState("");
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);
  const [testing, setTesting] = useState(false);
  const [testResult, setTestResult] = useState<GoogleDriveConnectionTestResponse | null>(null);
  const [testError, setTestError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setTestResult(null);
    setTestError(null);
    adminApi
      .getGoogleDriveConfiguration()
      .then(({ data }) => {
        if (!cancelled) {
          setForm(data);
          setOriginalClientId(data.clientId);
          setSavedForm(JSON.stringify(data));
          setClientSecret("");
        }
      })
      .catch(() => {
        if (!cancelled) {
          setForm(null);
          toast({
            title: t("common.error"),
            description: t("settings.drive.configuration.loadError"),
            variant: "destructive",
          });
        }
      })
      .finally(() => {
        if (!cancelled) setLoading(false);
      });
    return () => {
      cancelled = true;
    };
  }, [reloadKey, t, toast]);

  const update = <Key extends keyof GoogleDriveAdminConfigurationResponse>(
    key: Key,
    value: GoogleDriveAdminConfigurationResponse[Key],
  ) => setForm((current) => (current ? { ...current, [key]: value } : current));

  const updateFolder = (key: keyof GoogleDriveFolderConfiguration, value: string) =>
    setForm((current) =>
      current
        ? {
            ...current,
            folders: { ...current.folders, [key]: value },
          }
        : current,
    );

  const save = async () => {
    if (!form) return;
    const validationKey = validate(form, clientSecret, originalClientId);
    if (validationKey) {
      toast({
        title: t("common.error"),
        description: t(validationKey),
        variant: "destructive",
      });
      return;
    }
    const payload: UpdateGoogleDriveConfigurationRequest = {
      enabled: form.enabled,
      clientId: form.clientId.trim(),
      oAuthRedirectUri: form.oAuthRedirectUri.trim(),
      frontendReturnUrl: form.frontendReturnUrl.trim(),
      rootFolderId: form.rootFolderId.trim(),
      instanceId: form.instanceId.trim(),
      applicationName: form.applicationName.trim(),
      folders: Object.fromEntries(
        FOLDER_FIELDS.map((field) => [field, form.folders[field].trim()]),
      ) as unknown as GoogleDriveFolderConfiguration,
      supportsAllDrives: form.supportsAllDrives,
      deleteDriveFilesOnWebDelete: form.deleteDriveFilesOnWebDelete,
      deleteWebRecordsOnDriveDelete: form.deleteWebRecordsOnDriveDelete,
      pollIntervalSeconds: Number(form.pollIntervalSeconds),
      fileCheckIntervalHours: Number(form.fileCheckIntervalHours),
      syncFolderAccess: form.syncFolderAccess,
      rowVersion: form.rowVersion,
    };
    if (clientSecret.trim()) payload.clientSecret = clientSecret.trim();

    setSaving(true);
    try {
      const { data } = await adminApi.updateGoogleDriveConfiguration(payload);
      setForm(data);
      setOriginalClientId(data.clientId);
      setSavedForm(JSON.stringify(data));
      setClientSecret("");
      toast({ title: t("settings.drive.configuration.saved") });
      onSaved();
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error) || t("settings.drive.configuration.saveError"),
        variant: "destructive",
      });
    } finally {
      setSaving(false);
    }
  };

  const testConnection = async () => {
    setTesting(true);
    setTestResult(null);
    setTestError(null);
    try {
      const { data } = await adminApi.testGoogleDriveConnection();
      setTestResult(data);
      onTested();
    } catch (error) {
      setTestError(uiError(error) || t("settings.drive.test.failed"));
    } finally {
      setTesting(false);
    }
  };

  if (loading) return <p className="text-sm text-muted-foreground">{t("common.loading")}</p>;
  if (!form)
    return (
      <p className="text-sm text-destructive">{t("settings.drive.configuration.loadError")}</p>
    );

  const disabled = !canManage || saving;
  return (
    <section className="erp-surface min-w-0 divide-y divide-border/80 rounded-xl border border-border bg-card">
      <div className="flex flex-col gap-4 p-5 sm:flex-row sm:items-start sm:justify-between">
        <div>
          <h2 className="text-base font-semibold flex items-center gap-2">
            {t("settings.drive.configuration.title")}
            <InfoTip>{t("settings.drive.configuration.description")}</InfoTip>
          </h2>
        </div>
        <div className="flex max-w-sm items-start gap-3">
          <Switch
            id="drive-enabled"
            className="mt-0.5"
            checked={form.enabled}
            onCheckedChange={(value) => update("enabled", value)}
            disabled={disabled}
            aria-describedby="drive-enabled-help"
          />
          <div>
            <Label htmlFor="drive-enabled">{t("settings.drive.configuration.enabled")}</Label>
            <p id="drive-enabled-help" className="mt-1 text-xs text-muted-foreground">
              {t("settings.drive.configuration.help.enabled")}
            </p>
          </div>
        </div>
      </div>

      <Accordion type="single" collapsible className="px-5">
        <AccordionItem value="drive-setup-guide" className="border-0">
          <AccordionTrigger className="gap-3 py-4 text-left hover:no-underline">
            <span className="flex items-center gap-2">
              <BookOpen className="h-4 w-4 shrink-0 text-primary" />
              {t("settings.drive.configuration.guide.title")}
            </span>
          </AccordionTrigger>
          <AccordionContent className="pb-4">
            <p className="mb-4 text-sm text-muted-foreground">
              {t("settings.drive.configuration.guide.description")}
            </p>
            <ol className="list-decimal space-y-3 pl-5 text-sm marker:font-semibold marker:text-primary">
              {SETUP_STEPS.map((step) => (
                <li key={step} className="pl-1 leading-6">
                  {t(`settings.drive.configuration.guide.step.${step}`)}
                </li>
              ))}
            </ol>
          </AccordionContent>
        </AccordionItem>
      </Accordion>

      <div className="grid min-w-0 gap-4 p-5 md:grid-cols-2">
        <Field
          id="drive-client-id"
          label={t("settings.drive.configuration.clientId")}
          help={t("settings.drive.configuration.help.clientId")}
          value={form.clientId}
          disabled={disabled}
          onChange={(value) => update("clientId", value)}
        />
        <div className="space-y-1.5">
          <Label htmlFor="drive-client-secret">
            {t("settings.drive.configuration.clientSecret")}
          </Label>
          <Input
            id="drive-client-secret"
            type="password"
            value={clientSecret}
            placeholder={form.hasClientSecret ? "••••••••••••" : undefined}
            disabled={disabled}
            onChange={(event) => setClientSecret(event.target.value)}
            autoComplete="new-password"
            aria-describedby="drive-client-secret-help drive-client-secret-status"
          />
          <p id="drive-client-secret-help" className="text-xs text-muted-foreground">
            {t("settings.drive.configuration.help.clientSecret")}
          </p>
          <p id="drive-client-secret-status" className="text-xs text-muted-foreground">
            {t(
              form.hasClientSecret
                ? "settings.drive.configuration.secretStored"
                : "settings.drive.configuration.secretMissing",
            )}
          </p>
        </div>
        <Field
          id="drive-redirect"
          label={t("settings.drive.configuration.redirectUri")}
          help={t("settings.drive.configuration.help.redirectUri")}
          value={form.oAuthRedirectUri}
          disabled={disabled}
          onChange={(value) => update("oAuthRedirectUri", value)}
        />
        <Field
          id="drive-return"
          label={t("settings.drive.configuration.returnUrl")}
          help={t("settings.drive.configuration.help.returnUrl")}
          value={form.frontendReturnUrl}
          disabled={disabled}
          onChange={(value) => update("frontendReturnUrl", value)}
        />
        <Field
          id="drive-root"
          label={t("settings.drive.configuration.rootFolderId")}
          help={t("settings.drive.configuration.help.rootFolderId")}
          value={form.rootFolderId}
          disabled={disabled}
          onChange={(value) => update("rootFolderId", value)}
        />
        <Field
          id="drive-instance"
          label={t("settings.drive.configuration.instanceId")}
          help={t("settings.drive.configuration.help.instanceId")}
          value={form.instanceId}
          disabled={disabled}
          onChange={(value) => update("instanceId", value)}
        />
        <Field
          id="drive-app-name"
          label={t("settings.drive.configuration.applicationName")}
          help={t("settings.drive.configuration.help.applicationName")}
          value={form.applicationName}
          disabled={disabled}
          onChange={(value) => update("applicationName", value)}
        />
        <div className="space-y-1.5">
          <Label htmlFor="drive-poll">{t("settings.drive.configuration.pollInterval")}</Label>
          <Input
            id="drive-poll"
            type="number"
            min={5}
            max={300}
            value={form.pollIntervalSeconds}
            disabled={disabled}
            onChange={(event) => update("pollIntervalSeconds", Number(event.target.value))}
            aria-describedby="drive-poll-help"
          />
          <p id="drive-poll-help" className="text-xs text-muted-foreground">
            {t("settings.drive.configuration.help.pollInterval")}
          </p>
        </div>
        <div className="space-y-1.5">
          <Label htmlFor="drive-file-check">
            {t("settings.drive.configuration.fileCheckInterval")}
          </Label>
          <Input
            id="drive-file-check"
            type="number"
            min={1}
            max={168}
            value={form.fileCheckIntervalHours}
            disabled={disabled}
            onChange={(event) => update("fileCheckIntervalHours", Number(event.target.value))}
            aria-describedby="drive-file-check-help"
          />
          <p id="drive-file-check-help" className="text-xs text-muted-foreground">
            {t("settings.drive.configuration.help.fileCheckInterval")}
          </p>
        </div>
      </div>

      <div className="p-5">
        <h3 className="flex items-center gap-2 text-sm font-semibold text-foreground">
          {t("settings.drive.configuration.folders")}
          <InfoTip>{t("settings.drive.configuration.help.folders")}</InfoTip>
        </h3>
        <div className="mt-3 grid gap-4 md:grid-cols-2">
          {FOLDER_FIELDS.map((field) => (
            <Field
              key={field}
              id={`drive-folder-${field}`}
              label={t(`settings.drive.configuration.folder.${field}`)}
              help={t("settings.drive.configuration.help.folderPath")}
              value={form.folders[field]}
              disabled={disabled}
              onChange={(value) => updateFolder(field, value)}
            />
          ))}
        </div>
      </div>

      <div className="p-5" data-testid="drive-connection-test">
        <div className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
          <div>
            <h3 className="text-sm font-semibold flex items-center gap-2">
              {t("settings.drive.test.title")}
              <InfoTip>{t("settings.drive.test.description")}</InfoTip>
            </h3>
          </div>
          {canManage && (
            <Button
              type="button"
              variant="outline"
              onClick={() => void testConnection()}
              disabled={testing || saving}
            >
              <RefreshCw className={testing ? "mr-1.5 h-4 w-4 animate-spin" : "mr-1.5 h-4 w-4"} />
              {testing ? t("settings.drive.test.running") : t("settings.drive.test.button")}
            </Button>
          )}
        </div>

        {testError && (
          <p
            className="mt-3 rounded-md border border-destructive/30 bg-destructive/10 px-3 py-2 text-sm text-destructive"
            aria-live="polite"
          >
            {testError}
          </p>
        )}

        {testResult && (
          <div className="mt-3 space-y-2 text-sm" aria-live="polite">
            <p className="flex items-center gap-2 font-medium text-success-strong">
              <CheckCircle2 className="h-4 w-4" />
              {t("settings.drive.test.connected")}
            </p>
            <dl className="grid min-w-0 gap-x-6 gap-y-1 sm:grid-cols-[10rem_minmax(0,1fr)] sm:gap-y-3">
              <dt className="text-muted-foreground">{t("settings.drive.test.account")}</dt>
              <dd className="break-all">{testResult.accountEmail || "—"}</dd>
              <dt className="text-muted-foreground">{t("settings.drive.test.folder")}</dt>
              <dd className="break-words">
                <a
                  className="text-primary underline-offset-4 hover:underline"
                  href={testResult.folderLink}
                  target="_blank"
                  rel="noopener noreferrer"
                >
                  {testResult.folderName}
                </a>
              </dd>
              <dt className="text-muted-foreground">{t("settings.drive.test.sharedDrive")}</dt>
              <dd>
                {testResult.isSharedDrive
                  ? t("settings.drive.test.yes")
                  : t("settings.drive.test.no")}
              </dd>
              <dt className="text-muted-foreground">{t("settings.drive.test.writeAccess")}</dt>
              <dd>
                {testResult.canAddChildren
                  ? t("settings.drive.test.yes")
                  : t("settings.drive.test.no")}
              </dd>
            </dl>
            {!testResult.isSharedDrive && (
              <p className="flex items-start gap-2 rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-warning-strong">
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                {t("settings.drive.test.warningSharedDrive")}
              </p>
            )}
            {!testResult.canAddChildren && (
              <p className="flex items-start gap-2 rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-warning-strong">
                <AlertTriangle className="mt-0.5 h-4 w-4 shrink-0" />
                {t("settings.drive.test.warningWrite")}
              </p>
            )}
          </div>
        )}
      </div>

      <div className="space-y-4 p-5">
        <div className="flex items-start gap-3">
          <div className="rounded-md bg-destructive/10 p-2 text-destructive">
            <Trash2 className="h-4 w-4" aria-hidden="true" />
          </div>
          <div>
            <h3 className="text-sm font-semibold flex items-center gap-2">
              {t("settings.drive.deletionPolicy.title")}
              <InfoTip>{t("settings.drive.deletionPolicy.description")}</InfoTip>
            </h3>
          </div>
        </div>

        <div className="grid gap-4 md:grid-cols-2">
          <div className="flex min-w-0 items-start gap-3">
            <Switch
              id="drive-delete-from-web"
              className="mt-0.5"
              checked={form.deleteDriveFilesOnWebDelete}
              onCheckedChange={(value) => update("deleteDriveFilesOnWebDelete", value)}
              disabled={disabled}
              aria-describedby="drive-delete-from-web-help"
            />
            <div>
              <Label htmlFor="drive-delete-from-web">
                {t("settings.drive.deletionPolicy.webToDrive")}
              </Label>
              <p id="drive-delete-from-web-help" className="mt-1 text-xs text-muted-foreground">
                {t("settings.drive.deletionPolicy.help.webToDrive")}
              </p>
            </div>
          </div>

          <div className="flex min-w-0 items-start gap-3">
            <Switch
              id="drive-delete-from-drive"
              className="mt-0.5"
              checked={form.deleteWebRecordsOnDriveDelete}
              onCheckedChange={(value) => update("deleteWebRecordsOnDriveDelete", value)}
              disabled={disabled}
              aria-describedby="drive-delete-from-drive-help"
            />
            <div>
              <Label htmlFor="drive-delete-from-drive">
                {t("settings.drive.deletionPolicy.driveToWeb")}
              </Label>
              <p id="drive-delete-from-drive-help" className="mt-1 text-xs text-muted-foreground">
                {t("settings.drive.deletionPolicy.help.driveToWeb")}
              </p>
            </div>
          </div>
        </div>

        <p className="rounded-md border border-warning/40 bg-warning-soft px-3 py-2 text-xs text-warning-strong dark:border-warning/60 dark:bg-warning/30">
          {t("settings.drive.deletionPolicy.scopeNote")}
        </p>
      </div>

      <div className="space-y-4 p-5" data-testid="drive-folder-access">
        <div className="flex max-w-3xl items-start gap-3">
          <Switch
            id="drive-folder-access-switch"
            className="mt-0.5"
            checked={form.syncFolderAccess}
            onCheckedChange={(value) => update("syncFolderAccess", value)}
            disabled={disabled}
            aria-describedby="drive-folder-access-help"
          />
          <div>
            <Label htmlFor="drive-folder-access-switch">
              {t("settings.drive.folderAccess.enabled")}
            </Label>
            <p id="drive-folder-access-help" className="mt-1 text-xs text-muted-foreground">
              {t("settings.drive.folderAccess.help")}
            </p>
          </div>
        </div>
        <DriveFolderAccessList canManage={canManage} reloadKey={reloadKey} />
      </div>

      <div className="flex flex-col gap-4 p-5 sm:flex-row sm:items-center sm:justify-between">
        <div className="flex max-w-xl items-start gap-3">
          <Switch
            id="drive-all-drives"
            className="mt-0.5"
            checked={form.supportsAllDrives}
            onCheckedChange={(value) => update("supportsAllDrives", value)}
            disabled={disabled}
            aria-describedby="drive-all-drives-help"
          />
          <div>
            <Label htmlFor="drive-all-drives">
              {t("settings.drive.configuration.supportsAllDrives")}
            </Label>
            <p id="drive-all-drives-help" className="mt-1 text-xs text-muted-foreground">
              {t("settings.drive.configuration.help.supportsAllDrives")}
            </p>
          </div>
        </div>
        {canManage && (
          <Button
            type="button"
            variant={!clientSecret && JSON.stringify(form) === savedForm ? "outline" : "default"}
            onClick={save}
            disabled={saving}
          >
            <Save className="mr-1.5 h-4 w-4" />
            {saving ? t("common.saving") : t("settings.drive.configuration.save")}
          </Button>
        )}
      </div>
    </section>
  );
}

function Field({
  id,
  label,
  help,
  value,
  disabled,
  onChange,
}: {
  id: string;
  label: string;
  help: string;
  value: string;
  disabled: boolean;
  onChange: (value: string) => void;
}) {
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id}>{label}</Label>
      <Input
        id={id}
        value={value}
        disabled={disabled}
        onChange={(event) => onChange(event.target.value)}
        aria-describedby={`${id}-help`}
      />
      <p id={`${id}-help`} className="text-xs text-muted-foreground">
        {help}
      </p>
    </div>
  );
}
