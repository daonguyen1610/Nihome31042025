import { FieldControl, FieldScope } from "@/components/ui/field-scope";
import { Label } from "@/components/ui/label";
import { useI18n } from "@/lib/i18n";
import type { LegalChecklistOptions } from "@/services/legalChecklistTypes";

type Match = { projectTypeCode?: string | null; scaleBandCode?: string | null };

export default function LegalChecklistMatchFields({
  value,
  options,
  disabled,
  onChange,
}: {
  value: Match;
  options: Pick<LegalChecklistOptions, "projectTypes" | "scaleBands">;
  disabled?: boolean;
  onChange: (value: Match) => void;
}) {
  const { t } = useI18n();
  const selectClass =
    "min-h-11 w-full rounded-md border border-input bg-card px-2 text-base md:text-sm disabled:opacity-60";

  return (
    <div className="grid gap-3 sm:grid-cols-2">
      <FieldScope className="min-w-0 space-y-1">
        <Label>{t("legalTemplates.projectType")}</Label>
        <FieldControl>
          <select
            className={selectClass}
            disabled={disabled}
            value={value.projectTypeCode ?? ""}
            onChange={(event) =>
              onChange({
                projectTypeCode: event.target.value || null,
                scaleBandCode: event.target.value ? value.scaleBandCode : null,
              })
            }
          >
            <option value="">{t("legalTemplates.anyProjectType")}</option>
            {value.projectTypeCode &&
            !options.projectTypes.some((item) => item.code === value.projectTypeCode) ? (
              <option value={value.projectTypeCode}>{t("legalTemplates.inactiveOption")}</option>
            ) : null}
            {options.projectTypes.map((item) => (
              <option key={item.code} value={item.code}>
                {item.name}
              </option>
            ))}
          </select>
        </FieldControl>
      </FieldScope>
      <FieldScope className="min-w-0 space-y-1">
        <Label>{t("legalTemplates.scaleBand")}</Label>
        <FieldControl>
          <select
            className={selectClass}
            disabled={disabled || !value.projectTypeCode}
            value={value.scaleBandCode ?? ""}
            onChange={(event) => onChange({ ...value, scaleBandCode: event.target.value || null })}
          >
            <option value="">
              {t(
                value.projectTypeCode
                  ? "legalTemplates.anyScaleBand"
                  : "legalTemplates.pickTypeFirst",
              )}
            </option>
            {value.scaleBandCode &&
            !options.scaleBands.some((item) => item.code === value.scaleBandCode) ? (
              <option value={value.scaleBandCode}>{t("legalTemplates.inactiveOption")}</option>
            ) : null}
            {options.scaleBands.map((item) => (
              <option key={item.code} value={item.code}>
                {item.name}
              </option>
            ))}
          </select>
        </FieldControl>
      </FieldScope>
    </div>
  );
}
