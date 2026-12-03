import { Label } from "@/components/ui/label";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";

export interface PermissionSetTemplate {
  key: string;
  label: string;
}

/**
 * How a new permission set starts: empty (the default) or as a copy of an
 * existing set. An empty `value` means "start empty"; COPY_PENDING means copy
 * is chosen but no template is picked yet; any other value is a template key.
 */
export const COPY_PENDING = "copy";

export function PermissionSetSourcePicker({
  idPrefix,
  value,
  onChange,
  templates,
}: {
  idPrefix: string;
  value: string;
  onChange: (value: string) => void;
  templates: PermissionSetTemplate[];
}) {
  const { t } = useI18n();
  const copying = value !== "";
  const option = (checked: boolean) =>
    cn(
      "flex cursor-pointer items-start gap-3 rounded-lg border p-3",
      checked ? "border-primary/40 bg-primary/5" : "hover:bg-muted/40",
    );
  return (
    <fieldset className="space-y-2" data-testid={`${idPrefix}-source`}>
      <legend className="mb-1.5 text-sm font-medium">{t("adminRbac.copy.title")}</legend>
      <label className={option(!copying)}>
        <input
          type="radio"
          name={`${idPrefix}-source`}
          className="mt-1 h-4 w-4"
          checked={!copying}
          onChange={() => onChange("")}
          data-testid={`${idPrefix}-source-fresh`}
        />
        <span>
          <span className="block text-sm font-medium">{t("adminRbac.copy.fresh")}</span>
          <span className="block text-xs text-muted-foreground">
            {t("adminRbac.copy.freshHelp")}
          </span>
        </span>
      </label>
      <label className={option(copying)}>
        <input
          type="radio"
          name={`${idPrefix}-source`}
          className="mt-1 h-4 w-4"
          checked={copying}
          onChange={() => onChange(COPY_PENDING)}
          data-testid={`${idPrefix}-source-copy`}
        />
        <span>
          <span className="block text-sm font-medium">{t("adminRbac.copy.from")}</span>
          <span className="block text-xs text-muted-foreground">
            {t("adminRbac.copy.fromHelp")}
          </span>
        </span>
      </label>
      {copying && (
        <div className="space-y-1.5 pl-1">
          <Label htmlFor={`${idPrefix}-template`}>{t("adminRbac.copy.template")}</Label>
          <select
            id={`${idPrefix}-template`}
            className="h-10 w-full rounded-md border border-input bg-background px-3 text-sm"
            value={value === COPY_PENDING ? "" : value}
            onChange={(event) => onChange(event.target.value || COPY_PENDING)}
            data-testid={`${idPrefix}-template`}
          >
            <option value="">{t("adminRbac.copy.pickTemplate")}</option>
            {templates.map((template) => (
              <option key={template.key} value={template.key}>
                {template.label}
              </option>
            ))}
          </select>
        </div>
      )}
    </fieldset>
  );
}
