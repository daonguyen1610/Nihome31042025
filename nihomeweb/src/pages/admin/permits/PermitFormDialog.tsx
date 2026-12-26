import { focusFormField } from "@/lib/formFocus";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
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
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { adminApi, type PermitChecklistItemResponse, type PermitStatus } from "@/services/adminApi";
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
  const [returnIssue, setReturnIssue] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [designTeam, setDesignTeam] = useState<{ userId: number; name: string }[] | null>(null);
  const [teamError, setTeamError] = useState("");

  const permitId = permit.id;
  const returning = isReturning(permit, form);
  useEffect(() => {
    if (!returning) return;
    setTeamError("");
    void adminApi
      .getPermitDesignTeam(permitId)
      .then(({ data }) => setDesignTeam(data))
      .catch((cause) => setTeamError(uiError(cause)));
  }, [returning, permitId, uiError]);

  const set = <K extends keyof PermitForm>(key: K, value: PermitForm[K]) => {
    // A message about the old values would be wrong once they change.
    setError(null);
    setReturnIssue(null);
    setForm((current) => ({ ...current, [key]: value }));
  };

  const canMarkIssued = has("permit.checklists.mark-issued");
  // The server sends the moves it will accept.
  const statuses = permit.allowedStatuses.filter(
    (status) => status !== "Issued" || permit.status === "Issued" || canMarkIssued,
  );
  const sections = formSections(permit, form);
  const linked = Boolean(permit.workTaskId);

  const uploaded = async () => {
    setError(null);
    await onUploaded(permit.id);
    toast({ title: t("permits.document.uploaded") });
  };
  const mark = (required: boolean) => (required ? " *" : "");

  const submit = async () => {
    if (saving) return;
    setError(null);
    const invalid = returning ? returnError(form) : null;
    setReturnIssue(invalid);
    if (invalid) {
      focusFormField(invalid);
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

  const dateField = (
    key: "submittedAt" | "issuedAt" | "expiresAt" | "targetDeadline",
    required = false,
  ) => (
    <FieldScope>
      <Label>
        {t(`permits.field.${key === "targetDeadline" ? "targetDeadlineShort" : key}`)}
        {mark(required)}
      </Label>
      <Input
        type="date"
        className="mt-1"
        value={form[key]}
        onChange={(event) => set(key, event.target.value)}
      />
    </FieldScope>
  );

  return (
    <Dialog open onOpenChange={(next) => (!next && !saving ? onClose() : undefined)}>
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
        <div className="min-h-0 min-w-0 space-y-4 overflow-y-auto overflow-x-hidden overscroll-contain -mx-1 p-1 [overflow-wrap:anywhere]">
          <FieldScope>
            <Label>{t("permits.field.status")} *</Label>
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
              <p className="text-sm font-medium">{t("permits.return.title")}</p>
              <FieldScope data-form-field="permits.return.requestRequired">
                <Label>{t("permits.return.request")} *</Label>
                <Textarea
                  aria-invalid={returnIssue === "permits.return.requestRequired" || undefined}
                  aria-describedby={
                    returnIssue === "permits.return.requestRequired"
                      ? "permit-return-request-error"
                      : undefined
                  }
                  className="mt-1"
                  rows={3}
                  maxLength={3000}
                  value={form.agencyRequest}
                  onChange={(event) => set("agencyRequest", event.target.value)}
                />
                <AdminFieldError
                  id="permit-return-request-error"
                  message={returnIssue === "permits.return.requestRequired" ? t(returnIssue) : null}
                />
              </FieldScope>
              <FieldScope data-form-field="permits.return.revisionRequired">
                <Label>{t("permits.return.needsRevision")} *</Label>
                <Select
                  value={form.needsRevision}
                  onValueChange={(value) =>
                    set("needsRevision", value as PermitForm["needsRevision"])
                  }
                >
                  <SelectTrigger
                    aria-invalid={returnIssue === "permits.return.revisionRequired" || undefined}
                    aria-describedby={
                      returnIssue === "permits.return.revisionRequired"
                        ? "permit-return-revision-error"
                        : undefined
                    }
                    className="mt-1"
                  >
                    <SelectValue placeholder={t("permits.return.choose")} />
                  </SelectTrigger>
                  <SelectContent>
                    <SelectItem value="yes">{t("permits.return.revisionYes")}</SelectItem>
                    <SelectItem value="no">{t("permits.return.revisionNo")}</SelectItem>
                  </SelectContent>
                </Select>
                <AdminFieldError
                  id="permit-return-revision-error"
                  message={
                    returnIssue === "permits.return.revisionRequired" ? t(returnIssue) : null
                  }
                />
              </FieldScope>
              {form.needsRevision === "yes" ? (
                <div className="grid gap-3 sm:grid-cols-2">
                  <FieldScope data-form-field="permits.return.deadlineRequired">
                    <Label>{t("permits.return.deadline")} *</Label>
                    <Input
                      aria-invalid={returnIssue === "permits.return.deadlineRequired" || undefined}
                      aria-describedby={
                        returnIssue === "permits.return.deadlineRequired"
                          ? "permit-return-deadline-error"
                          : undefined
                      }
                      type="date"
                      className="mt-1"
                      value={form.designDeadline}
                      onChange={(event) => set("designDeadline", event.target.value)}
                    />
                    <AdminFieldError
                      id="permit-return-deadline-error"
                      message={
                        returnIssue === "permits.return.deadlineRequired" ? t(returnIssue) : null
                      }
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
                        ...(designTeam ?? []).map((person) => ({
                          value: String(person.userId),
                          label: person.name,
                        })),
                      ]}
                      placeholder={t("permits.return.designerQueue")}
                    />
                    {teamError ? (
                      <p role="alert" className="mt-1 text-xs text-destructive">
                        {teamError}
                      </p>
                    ) : designTeam?.length === 0 ? (
                      <p className="mt-1 text-xs text-muted-foreground">
                        {t("permits.return.noTeam")}
                      </p>
                    ) : null}
                  </FieldScope>
                </div>
              ) : null}
            </div>
          ) : null}

          {sections.submission ? (
            <div className="space-y-1">
              {dateField("submittedAt", sections.requiresSubmission)}
              <div className="border-b">
                <PermitDocumentField
                  permitId={permit.id}
                  operationalProjectId={permit.operationalProjectId}
                  kind="SubmittedPackage"
                  label={t("permits.document.submittedPackage") + mark(sections.requiresSubmission)}
                  path={permit.submittedFilePath}
                  onUploaded={uploaded}
                  disabled={saving}
                  testId="permit-submitted-package-upload"
                />
              </div>
            </div>
          ) : null}

          {sections.issue ? (
            <div className="space-y-1">
              <div className="grid gap-3 sm:grid-cols-2">
                {dateField("issuedAt", sections.requiresIssue)}
                {dateField("expiresAt")}
              </div>
              <div className="border-b">
                <PermitDocumentField
                  permitId={permit.id}
                  operationalProjectId={permit.operationalProjectId}
                  kind="IssuedPermit"
                  label={t("permits.document.issuedPermit") + mark(sections.requiresIssue)}
                  path={permit.issuedFilePath}
                  onUploaded={canMarkIssued ? uploaded : undefined}
                  disabled={saving}
                  testId="permit-issued-file-upload"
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
              {t("permits.form.linked", { name: permit.ownerName ?? "—" })}{" "}
              <Link
                className="font-medium text-foreground underline underline-offset-4"
                to={`/admin/work-packages/${permit.workPackageId}`}
              >
                {t("permits.openTask")}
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
        <AdminFormFooter className="shrink-0 gap-2">
          <Button variant="outline" onClick={onClose} disabled={saving}>
            {t("common.cancel")}
          </Button>
          <Button onClick={() => void submit()} disabled={saving}>
            {saving ? t("common.loading") : t("common.save")}
          </Button>
        </AdminFormFooter>
      </DialogContent>
    </Dialog>
  );
}
