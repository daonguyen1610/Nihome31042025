import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useUiError } from "@/hooks/useUiError";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useRef, useState } from "react";
import { Loader2, Save } from "lucide-react";
import AdminDocumentUpload from "@/components/admin/AdminDocumentUpload";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { useI18n } from "@/lib/i18n";
import { createLogger } from "@/lib/logger";
import { extractApiError } from "@/lib/apiError";
import { getApiCorrelationId } from "@/lib/api";
import { isManagedDocumentPath } from "@/lib/url";
import { validateContact } from "@/lib/validation";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Switch } from "@/components/ui/switch";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  adminApi,
  type CreateVendorRequest,
  type UpdateVendorRequest,
  type VendorResponse,
  type VendorType,
} from "@/services/adminApi";

type VendorFormValue = CreateVendorRequest & { isActive: boolean };

type VendorFormProps = {
  vendor?: VendorResponse;
  onSubmit: (value: CreateVendorRequest | UpdateVendorRequest) => Promise<void>;
  onCancel: () => void;
};

const TYPES: VendorType[] = ["Supplier", "SubContractor", "Both"];
const logger = createLogger("nihomeweb/src/pages/admin/procurement/VendorForm.tsx");

const initialValue = (vendor?: VendorResponse): VendorFormValue => ({
  vendorCode: vendor?.vendorCode ?? "",
  companyName: vendor?.companyName ?? "",
  vendorType: vendor?.vendorType ?? "Supplier",
  taxCode: vendor?.taxCode ?? "",
  phone: vendor?.phone ?? "",
  email: vendor?.email ?? "",
  address: vendor?.address ?? "",
  contactPerson: vendor?.contactPerson ?? "",
  licenseNo: vendor?.licenseNo ?? "",
  tradeCategory: vendor?.tradeCategory ?? "",
  capabilityFileUrl: vendor?.capabilityFileUrl ?? "",
  driveFolder: vendor?.driveFolder ?? "",
  isActive: vendor?.isActive ?? true,
});

const optional = (value?: string) => value?.trim() || undefined;

export default function VendorForm({ vendor, onSubmit, onCancel }: VendorFormProps) {
  const uiError = useUiError();
  const { t } = useI18n();
  const [form, setForm] = useState<VendorFormValue>(() => initialValue(vendor));
  const [saving, setSaving] = useState(false);
  const [fieldError, setFieldError] = useState<{
    field: keyof VendorFormValue;
    message: string;
  } | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [pendingUpload, setPendingUpload] = useState<{ path: string; token: string } | null>(null);
  const pendingUploadRef = useRef<{ path: string; token: string } | null>(null);
  const uploadTokensRef = useRef(new Map<string, string>());

  useEffect(
    () => () => {
      if (pendingUploadRef.current) {
        void adminApi.discardVendorDocument(pendingUploadRef.current.token).catch((cleanupError) =>
          logger.warning("Unable to discard pending Vendor upload", {
            correlationId: getApiCorrelationId(cleanupError),
            error: cleanupError,
            messageType: "document_cleanup",
          }),
        );
      }
    },
    [],
  );

  const update = <K extends keyof VendorFormValue>(key: K, value: VendorFormValue[K]) => {
    if (fieldError?.field === key) setFieldError(null);
    setForm((current) => ({ ...current, [key]: value }));
  };

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    if (saving) return;
    setError(null);
    setFieldError(null);
    if (!form.vendorCode.trim() || !form.companyName.trim()) {
      setFieldError({
        field: !form.vendorCode.trim() ? "vendorCode" : "companyName",
        message: t("proc.vendors.validation.required"),
      });
      return;
    }
    const contactIssue = validateContact(form.phone, form.email);
    if (contactIssue) {
      setFieldError({
        field: contactIssue === "email" ? "email" : "phone",
        message: t(`proc.vendors.validation.${contactIssue}`),
      });
      return;
    }

    setSaving(true);
    try {
      const request = {
        vendorCode: form.vendorCode.trim(),
        companyName: form.companyName.trim(),
        vendorType: form.vendorType,
        taxCode: optional(form.taxCode),
        phone: optional(form.phone),
        email: optional(form.email),
        address: optional(form.address),
        contactPerson: optional(form.contactPerson),
        licenseNo: optional(form.licenseNo),
        tradeCategory: optional(form.tradeCategory),
        capabilityFileUrl: optional(form.capabilityFileUrl),
        capabilityUploadToken: pendingUpload?.token,
        driveFolder: optional(form.driveFolder),
        ...(vendor ? { isActive: form.isActive, rowVersion: vendor.rowVersion } : {}),
      };
      await onSubmit(request);
      pendingUploadRef.current = null;
      setPendingUpload(null);
    } catch (submitError) {
      setError(uiError(submitError));
    } finally {
      setSaving(false);
    }
  };

  const uploaded = async (path: string) => {
    const token = uploadTokensRef.current.get(path);
    if (!token) throw new Error(t("common.error"));
    if (pendingUpload && pendingUpload.path !== path)
      await adminApi.discardVendorDocument(pendingUpload.token);
    pendingUploadRef.current = { path, token };
    setPendingUpload({ path, token });
    update("capabilityFileUrl", path);
  };

  const cancel = async () => {
    if (pendingUpload) {
      await adminApi.discardVendorDocument(pendingUpload.token);
      pendingUploadRef.current = null;
    }
    onCancel();
  };

  const field = (
    key: keyof VendorFormValue,
    labelKey: string,
    props: React.ComponentProps<typeof Input> = {},
  ) => (
    <div className="space-y-2">
      <Label htmlFor={`vendor-${key}`}>
        {t(labelKey)}
        {props.required && " *"}
      </Label>
      <Input
        id={`vendor-${key}`}
        value={String(form[key] ?? "")}
        onChange={(event) => update(key, event.target.value as never)}
        disabled={saving}
        aria-invalid={fieldError?.field === key || undefined}
        aria-describedby={fieldError?.field === key ? `vendor-${key}-error` : undefined}
        {...props}
      />
      {fieldError?.field === key && (
        <AdminFieldError id={`vendor-${key}-error`} message={fieldError.message} />
      )}
    </div>
  );

  return (
    <form onSubmit={submit} className="space-y-5">
      {error && (
        <p
          role="alert"
          className="rounded-md border border-destructive/30 bg-destructive/5 px-3 py-2 text-sm text-destructive"
        >
          {error}
        </p>
      )}
      {vendor?.isApproved && (
        <p className="text-sm text-muted-foreground">{t("proc.vendors.approval.identityHint")}</p>
      )}
      <div className="grid gap-4 sm:grid-cols-2">
        {field("vendorCode", "proc.vendors.field.code", { required: true, maxLength: 50 })}
        {field("companyName", "proc.vendors.field.companyName", { required: true, maxLength: 300 })}
        <FieldScope className="space-y-2">
          <Label>{t("proc.vendors.field.type")}</Label>
          <Select
            value={form.vendorType}
            onValueChange={(value: VendorType) => update("vendorType", value)}
            disabled={saving}
          >
            <SelectTrigger>
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {TYPES.map((type) => (
                <SelectItem key={type} value={type}>
                  {t(`proc.vendors.type.${type}`)}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </FieldScope>
        {field("taxCode", "proc.vendors.field.taxCode", { maxLength: 20 })}
        {field("contactPerson", "proc.vendors.field.contactPerson", { maxLength: 150 })}
        {field("phone", "proc.vendors.field.phone", { maxLength: 20 })}
        {field("email", "proc.vendors.field.email", { type: "email", maxLength: 200 })}
        {field("licenseNo", "proc.vendors.field.licenseNo", { maxLength: 100 })}
        {field("tradeCategory", "proc.vendors.field.tradeCategory", { maxLength: 300 })}
        {field("address", "proc.vendors.field.address", { maxLength: 500 })}
        <div className="space-y-2">
          <Label htmlFor="vendor-capabilityFileUrl">
            {t("proc.vendors.field.capabilityFileUrl")}
          </Label>
          <AdminDocumentUpload
            uploadFile={async (file) => {
              const data = (await adminApi.uploadVendorDocument(file)).data;
              if (!data.claimToken) throw new Error(t("common.error"));
              uploadTokensRef.current.set(data.path, data.claimToken);
              return data.path;
            }}
            onUploaded={([path]) => void uploaded(path)}
            disabled={saving}
            testId="vendor-capability-file-upload"
          />
          <div className="flex items-center gap-2">
            <Input
              id="vendor-capabilityFileUrl"
              value={form.capabilityFileUrl ?? ""}
              onChange={(event) => update("capabilityFileUrl", event.target.value)}
              disabled={saving}
              maxLength={1000}
            />
            {form.capabilityFileUrl?.trim() &&
              (!isManagedDocumentPath(
                form.capabilityFileUrl,
                "/files/business-documents/vendors",
              ) ||
                vendor?.capabilityFileUrl === form.capabilityFileUrl) && (
                <AdminFilePreview
                  url={form.capabilityFileUrl}
                  fetchFile={
                    isManagedDocumentPath(
                      form.capabilityFileUrl,
                      "/files/business-documents/vendors",
                    )
                      ? async () => (await adminApi.getVendorDocumentContent(vendor!.id)).data
                      : undefined
                  }
                />
              )}
          </div>
        </div>
        {field("driveFolder", "proc.vendors.field.driveFolder", { maxLength: 1000 })}
      </div>
      {vendor && (
        <div className="flex items-center justify-between rounded-md border px-3 py-3">
          <div>
            <Label htmlFor="vendor-active">{t("proc.vendors.field.active")}</Label>
            <p className="text-xs text-muted-foreground">{t("proc.vendors.activeHelp")}</p>
          </div>
          <Switch
            id="vendor-active"
            checked={form.isActive}
            onCheckedChange={(checked) => update("isActive", checked)}
            disabled={saving}
          />
        </div>
      )}
      <AdminFormFooter sticky>
        <Button type="button" variant="outline" onClick={() => void cancel()} disabled={saving}>
          {t("common.cancel")}
        </Button>
        <Button type="submit" disabled={saving} className="gap-2">
          {saving ? <Loader2 className="h-4 w-4 animate-spin" /> : <Save className="h-4 w-4" />}
          {t("common.save")}
        </Button>
      </AdminFormFooter>
    </form>
  );
}
