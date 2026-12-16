import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useI18n } from "@/lib/i18n";

/** Months of warranty on a sale contract, counted from the day the handover gate is approved. */
export function WarrantyMonthsField({
  id,
  value,
  onChange,
  className,
}: {
  id: string;
  value: string;
  onChange: (value: string) => void;
  className?: string;
}) {
  const { t } = useI18n();
  const months = Number(value);
  const invalid = value.trim() !== "" && (!Number.isInteger(months) || months < 0 || months > 120);
  return (
    <div className="space-y-1.5">
      <Label htmlFor={id} className="text-xs">
        {t("contracts.field.warrantyMonths")}
      </Label>
      <Input
        id={id}
        type="number"
        inputMode="numeric"
        min={0}
        max={120}
        step={1}
        value={value}
        aria-invalid={invalid}
        onChange={(event) => onChange(event.target.value)}
        className={className}
      />
      <p className={invalid ? "text-xs text-destructive" : "text-xs text-muted-foreground"}>
        {t(
          invalid
            ? "contracts.field.warrantyMonths.invalid"
            : "contracts.field.warrantyMonths.hint",
        )}
      </p>
    </div>
  );
}
