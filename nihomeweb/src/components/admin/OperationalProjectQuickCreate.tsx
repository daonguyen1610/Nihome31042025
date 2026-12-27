import { useId, useState, type KeyboardEvent } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { usePermissions } from "@/hooks/usePermissions";
import { useResponsibleOptions } from "@/hooks/useResponsibleOptions";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { useI18n } from "@/lib/i18n";
import { isImeComposing } from "@/lib/utils";
import { useUiError } from "@/hooks/useUiError";
import { adminApi } from "@/services/adminApi";
import type { OperationalProjectResponse } from "@/services/adminApi";

/**
 * Creates the customer's operational project without leaving the form that
 * needs it. The code is prefilled with the server's next PJ code, as on the
 * Projects page, and may be edited; the caller selects the result.
 */
export function OperationalProjectQuickCreate({
  customerId,
  suggestedName,
  onCreated,
}: {
  customerId: number;
  /** Prefills the name, e.g. with the opportunity's name. */
  suggestedName: string;
  onCreated: (project: OperationalProjectResponse) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const inputId = useId();
  const { has } = usePermissions();
  const managerOptions = useResponsibleOptions(has(ADMIN_PERMS.operationalProjectsViewAll));
  const [managerId, setManagerId] = useState<number | null>(null);
  const [open, setOpen] = useState(false);
  const [code, setCode] = useState("");
  // An untouched suggestion may be a year or a number behind: let the server allocate.
  const [codeTyped, setCodeTyped] = useState(false);
  const [name, setName] = useState("");
  const [saving, setSaving] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const start = async () => {
    setCode("");
    setCodeTyped(false);
    setName(suggestedName.trim());
    setError(null);
    setOpen(true);
    try {
      const { data } = await adminApi.suggestOperationalProjectCode();
      // Keep anything the user typed while the suggestion loaded.
      setCode((current) => current || data.code);
    } catch (cause) {
      // Without a suggestion the server still allocates a code on create.
      setError(uiError(cause));
    }
  };

  const create = async () => {
    if (saving) return;
    const trimmed = name.trim();
    if (!trimmed) {
      setError(t("opportunities.project.quickNameRequired"));
      return;
    }
    if (!managerId) {
      setError(t("people.managerRequired"));
      return;
    }
    setSaving(true);
    setError(null);
    try {
      const { data } = await adminApi.createOperationalProject({
        code: codeTyped ? code.trim().toUpperCase() || null : null,
        name: trimmed,
        customerId,
        projectManagerUserId: managerId,
      });
      setOpen(false);
      onCreated(data);
    } catch (cause) {
      // Keep the typed name so the user can correct and retry.
      setError(uiError(cause));
    } finally {
      setSaving(false);
    }
  };

  const onKeyDown = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === "Enter") {
      event.preventDefault();
      if (isImeComposing(event)) return;
      void create();
    }
    if (event.key === "Escape") {
      event.stopPropagation();
      setOpen(false);
    }
  };

  if (!open)
    return (
      <Button
        type="button"
        variant="link"
        size="sm"
        className="h-auto px-0"
        onClick={() => void start()}
        data-testid="opportunity-project-quick-create"
      >
        <Plus className="mr-1 h-4 w-4" aria-hidden />
        {t("opportunities.project.quickCreate")}
      </Button>
    );

  return (
    <div
      className="space-y-2 rounded-md border bg-muted/30 p-3"
      data-testid="opportunity-project-quick-form"
    >
      <div className="grid gap-2 sm:grid-cols-[11rem_1fr]">
        <div className="space-y-1">
          <Label htmlFor={`${inputId}-code`}>{t("operationalProjects.field.code")}</Label>
          <Input
            id={`${inputId}-code`}
            value={code}
            maxLength={40}
            autoComplete="off"
            disabled={saving}
            aria-describedby={`${inputId}-help`}
            onChange={(event) => {
              setCode(event.target.value);
              setCodeTyped(true);
              setError(null);
            }}
            onKeyDown={onKeyDown}
          />
        </div>
        <div className="space-y-1">
          <Label htmlFor={inputId}>{t("opportunities.project.quickName")}</Label>
          <Input
            id={inputId}
            value={name}
            maxLength={300}
            autoFocus
            disabled={saving}
            aria-invalid={error ? true : undefined}
            aria-describedby={`${inputId}-help`}
            onChange={(event) => {
              setName(event.target.value);
              setError(null);
            }}
            onKeyDown={onKeyDown}
          />
        </div>
      </div>
      <div className="space-y-1">
        <Label htmlFor={`${inputId}-manager`}>{t("operationalProjects.field.manager")} *</Label>
        <SearchableSelect
          value={managerId ? String(managerId) : ""}
          onChange={(value) => {
            setManagerId(Number(value));
            setError(null);
          }}
          id={`${inputId}-manager`}
          ariaLabel={t("operationalProjects.field.manager")}
          placeholder={t("people.select")}
          options={managerOptions}
          disabled={saving}
        />
      </div>
      <p id={`${inputId}-help`} className="text-xs text-muted-foreground">
        {t("opportunities.project.quickCustomerHelp")} {t("opportunities.project.quickCodeHelp")}
      </p>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="flex justify-end gap-2">
        <Button
          type="button"
          variant="outline"
          size="sm"
          disabled={saving}
          onClick={() => setOpen(false)}
        >
          {t("common.cancel")}
        </Button>
        <Button type="button" size="sm" disabled={saving} onClick={() => void create()}>
          {saving ? t("common.saving") : t("opportunities.project.quickSubmit")}
        </Button>
      </div>
    </div>
  );
}
