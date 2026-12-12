import { useEffect, useState } from "react";
import { Link } from "react-router-dom";
import { useUiError } from "@/hooks/useUiError";
import { useI18n } from "@/lib/i18n";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { FieldScope } from "@/components/ui/field-scope";
import { SearchableSelect } from "@/components/ui/searchable-select";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import {
  adminApi,
  PERMIT_STATUSES,
  type PermitChecklistItemResponse,
  type PermitDocumentKind,
  type PermitStatus,
} from "@/services/adminApi";
import PermitDocumentField from "./PermitDocumentField";
import {
  buildPatch,
  formFrom,
  formSections,
  isReturning,
  returnError,
  type PermitForm,
} from "./permitForm";

export default function PermitFormDialog({
  permit,
  ownerOptions,
  onClose,
  onSaved,
  onUploaded,
}: {
  /** Mount with `key={permit.id}`: typed values survive an upload and reset per record. */
  permit: PermitChecklistItemResponse;
  /** Empty when the account cannot read the people directory. */
  ownerOptions: { value: string; label: string }[];
  onClose: () => void;
  onSaved: () => Promise<void>;
  onUploaded: (id: number) => Promise<void>;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [form, setForm] = useState<PermitForm>(() => formFrom(permit));
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [designTeam, setDesignTeam] = useState<{ userId: number; name: string }[]>([]);

  const permitId = permit.id;
  const returning = isReturning(permit, form);
  useEffect(() => {
    if (!returning) return;
    void adminApi
      .getPermitDesignTeam(permitId)
      .then(({ data }) => setDesignTeam(data))
      .catch(() => setDesignTeam([]));
  }, [returning, permitId]);

  const set = <K extends keyof PermitForm>(key: K, value: PermitForm[K]) => {
    // A message about the old values would be wrong once they change.
    setError(null);
    setForm((current) => ({ ...current, [key]: value }));
  };

  const canMarkIssued = has("permit.checklists.mark-issued");
  // The server sends the moves it will accept; an older response offers them all.
  const statuses = (permit.allowedStatuses ?? PERMIT_STATUSES).filter(
    (status) => status !== "Issued" || permit.status === "Issued" || canMarkIssued,
  );
  const sections = formSections(permit, form);
  const linked = Boolean(permit.workTaskId);

  const uploader = (kind: PermitDocumentKind, testId: string) => ({
    uploadFile: async (file: File) => {
      const { data } = await adminApi.uploadPermitDocument(permit.id, kind, file);
      const path = kind === "SubmittedPackage" ? data.submittedFilePath : data.issuedFilePath;
      if (!path) throw new Error(t("common.documentUpload.error"));
      return path;
    },
    onUploaded: async () => {
      setError(null);
      await onUploaded(permit.id);
      toast({ title: t("permits.document.uploaded") });
    },
    disabled: saving,
    testId,
  });

  const submit = async () => {
    setError(null);
    const invalid = returning ? returnError(form) : null;
    if (invalid) {
      setError(t(invalid));
      return;
    }
    setSaving(true);
    try {
      await adminApi.updatePermit(permit.id, buildPatch(permit, form));
      toast({ title: t("permits.updated") });
      await onSaved();
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setSaving(false);
    }
  };

  const dateField = (key: "submittedAt" | "issuedAt" | "expiresAt" | "targetDeadline") => (
    <FieldScope>
      <Label>{t(`permits.field.${key}`)}</Label>
      <Input
        type="date"
        className="mt-1"
        value={form[key]}
        onChange={(event) => set(key, event.target.value)}
      />
    </FieldScope>
  );

  return (
    <Dialog open onOpenChange={(next) => (!next ? onClose() : undefined)}>
      <DialogContent
        className="flex max-h-[calc(100dvh-2rem)] max-w-2xl flex-col overflow-hidden"
        data-testid="permit-form-dialog"
      >
        <DialogHeader className="shrink-0 break-words pr-6">
          <DialogTitle>
            {t("permits.action.update")}: {permit.permitTypeLabel ?? permit.permitTypeCode}
          </DialogTitle>
          <DialogDescription>
            {permit.operationalProjectCode} · {permit.operationalProjectName}
          </DialogDescription>
        </DialogHeader>
        <div className="min-h-0 min-w-0 space-y-4 overflow-y-auto overscroll-contain -mx-1 p-1">
          <FieldScope>
            <Label>{t("permits.field.status")}</Label>
            <Select
              value={form.status}
              onValueChange={(value) => set("status", value as PermitStatus)}
            >
              <SelectTrigger className="mt-1">
                <SelectValue />
              </SelectTrigger>
              <SelectContent>
                {statuses.map((status) => (
                  <SelectItem key={status} value={status}>
                    {t(`permits.status.${status}`)}
                  </SelectItem>
                ))}
              </SelectContent>
            </Select>
            <p className="mt-1 text-xs text-muted-foreground">{t("permits.form.statusHint")}</p>
          </FieldScope>

          {sections.missing.length > 0 ? (
            <p className="rounded-md bg-warning-soft p-3 text-sm text-warning-strong">
              {t("permits.form.needs", {
                status: t(`permits.status.${form.status}`),
                items: sections.missing.map((key) => t(key)).join(", "),
              })}
            </p>
          ) : null}

          {returning ? (
            <div className="space-y-3 rounded-lg border p-3">
              <p className="text-sm font-medium">{t("permits.return.hint")}</p>
              <FieldScope>
                <Label>{t("permits.return.request")}</Label>
                <Textarea
                  className="mt-1"
                  rows={3}
                  maxLength={3000}
                  value={form.agencyRequest}
                  onChange={(event) => set("agencyRequest", event.target.value)}
                />
              </FieldScope>
              <FieldScope>
                <Label>{t("permits.return.needsRevision")}</Label>
                <Select
                  value={form.needsRevision}
                  onValueChange={(value) =>
                    set("needsRevision", value as PermitForm["needsRevision"])
                  }
                >
                  <SelectTrigger className="mt-1">
                    <SelectValue placeholder={t("permits.return.choose")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="yes">{t("permits.return.revisionYes")}</SelectItem>
                    <SelectItem value="no">{t("permits.return.revisionNo")}</SelectItem>
                  </SelectContent>
                </Select>
              </FieldScope>
              {form.needsRevision === "yes" ? (
                <div className="grid gap-3 sm:grid-cols-2">
                  <FieldScope>
                    <Label>{t("permits.return.deadline")}</Label>
                    <Input
                      type="date"
                      className="mt-1"
                      value={form.designDeadline}
                      onChange={(event) => set("designDeadline", event.target.value)}
                    />
                  </FieldScope>
                  <FieldScope>
                    <Label>{t("permits.return.designer")}</Label>
                    <SearchableSelect
                      ariaLabel={t("permits.return.designer")}
                      className="mt-1"
                      value={form.designerUserId != null ? String(form.designerUserId) : ""}
                      onChange={(value) => set("designerUserId", value ? Number(value) : null)}
                      options={[
                        { value: "", label: t("permits.return.designerQueue") },
                        ...designTeam.map((person) => ({
                          value: String(person.userId),
                          label: person.name,
                        })),
                      ]}
                      placeholder={t("permits.return.designerQueue")}
                    />
                    {designTeam.length === 0 ? (
                      <p className="mt-1 text-xs text-muted-foreground">
                        {t("permits.return.noDesigner")}
                      </p>
                    ) : null}
                  </FieldScope>
                </div>
              ) : null}
            </div>
          ) : null}

          {sections.submission ? (
            <div className="space-y-1">
              {dateField("submittedAt")}
              <div className="border-b">
                <PermitDocumentField
                  permitId={permit.id}
                  label={t("permits.document.submittedPackage")}
                  path={permit.submittedFilePath}
                  upload={uploader("SubmittedPackage", "permit-submitted-package-upload")}
                />
              </div>
            </div>
          ) : null}

          {sections.issue ? (
            <div className="space-y-1">
              <div className="grid gap-3 sm:grid-cols-2">
                {dateField("issuedAt")}
                {dateField("expiresAt")}
              </div>
              <div className="border-b">
                <PermitDocumentField
                  permitId={permit.id}
                  label={t("permits.document.issuedPermit")}
                  path={permit.issuedFilePath}
                  upload={
                    canMarkIssued
                      ? uploader("IssuedPermit", "permit-issued-file-upload")
                      : undefined
                  }
                />
              </div>
            </div>
          ) : null}

          <FieldScope>
            <Label>{t("permits.field.agency")}</Label>
            <Input
              className="mt-1"
              maxLength={200}
              value={form.issuingAgency}
              onChange={(event) => set("issuingAgency", event.target.value)}
            />
          </FieldScope>

          {linked ? (
            <p className="text-sm text-muted-foreground">
              {t("permits.form.linkedSchedule", { name: permit.ownerName ?? "—" })}{" "}
              <Link
                className="font-medium text-foreground underline underline-offset-4"
                to={`/admin/work-packages/${permit.workPackageId}`}
              >
                {t("permits.openWorkPackage")}
              </Link>
            </p>
          ) : (
            <div className="grid gap-3 sm:grid-cols-2">
              {has(ADMIN_PERMS.peopleDirectory) ? (
                <FieldScope>
                  <Label>{t("permits.field.owner")}</Label>
                  <SearchableSelect
                    ariaLabel={t("permits.field.owner")}
                    className="mt-1"
                    value={form.ownerUserId != null ? String(form.ownerUserId) : ""}
                    onChange={(value) => set("ownerUserId", value ? Number(value) : null)}
                    options={[{ value: "", label: t("permits.form.ownerNone") }, ...ownerOptions]}
                    placeholder={t("permits.form.ownerNone")}
                  />
                </FieldScope>
              ) : null}
              {dateField("targetDeadline")}
            </div>
          )}

          <FieldScope>
            <Label>{t("permits.field.note")}</Label>
            <Textarea
              className="mt-1"
              rows={3}
              value={form.note}
              onChange={(event) => set("note", event.target.value)}
            />
          </FieldScope>
        </div>
        {error ? (
          <p role="alert" className="text-sm text-destructive">
            {error}
          </p>
        ) : null}
        <DialogFooter className="shrink-0 gap-2">
          <Button variant="outline" onClick={onClose} disabled={saving}>
            {t("common.cancel")}
          </Button>
          <Button onClick={() => void submit()} disabled={saving}>
            {saving ? t("common.loading") : t("common.save")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
