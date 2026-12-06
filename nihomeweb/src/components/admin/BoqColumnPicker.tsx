import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { useI18n } from "@/lib/i18n";
import type { BoqSheetLayout, BoqSheetMapping } from "@/services/adminApi";

export const selectClass = "h-10 w-full min-w-0 rounded-md border bg-background px-3 text-sm";

type ColumnRole = "stt" | "description" | "unit" | "quantity" | "unitPrice" | "amount";

// The name and the quantity are all an item needs; the other columns can be left out.
const ROLES: { key: ColumnRole; required: boolean }[] = [
  { key: "stt", required: false },
  { key: "description", required: true },
  { key: "unit", required: false },
  { key: "quantity", required: true },
  { key: "unitPrice", required: false },
  { key: "amount", required: false },
];

// The sheets of a workbook that is not one of the templates, with the columns found in each.
// The person ticks the sheets to read and fixes any column that was guessed wrong.
export function BoqColumnPicker({
  layouts,
  mapping,
  disabled,
  onChange,
}: {
  layouts: BoqSheetLayout[];
  mapping: BoqSheetMapping[];
  disabled: boolean;
  onChange: (mapping: BoqSheetMapping[]) => void;
}) {
  const { t } = useI18n();
  const update = (layout: BoqSheetLayout, next: BoqSheetMapping | null) =>
    onChange([...mapping.filter((item) => item.sheet !== layout.sheet), ...(next ? [next] : [])]);

  return (
    <section className="space-y-3 rounded-lg border p-3" data-testid="boq-column-picker">
      <div>
        <h3 className="text-sm font-semibold">{t("boqWorkbook.columns.title")}</h3>
        <p className="text-xs text-muted-foreground">{t("boqWorkbook.columns.hint")}</p>
      </div>
      {layouts.map((layout, index) => {
        const chosen = mapping.find((item) => item.sheet === layout.sheet);
        const id = `boq-sheet-${index}`;
        return (
          <fieldset key={layout.sheet} className="space-y-2 rounded-md border p-2">
            <legend className="sr-only">{layout.sheet}</legend>
            <label className="flex items-center gap-2 text-sm font-medium">
              <input
                type="checkbox"
                checked={Boolean(chosen)}
                disabled={disabled}
                onChange={(event) =>
                  update(
                    layout,
                    event.target.checked
                      ? (layout.detected ?? {
                          sheet: layout.sheet,
                          headerRow: layout.suggestedHeaderRow,
                          description: "",
                          quantity: "",
                        })
                      : null,
                  )
                }
              />
              {layout.sheet}
              {layout.hidden && (
                <span className="text-xs font-normal text-muted-foreground">
                  {t("boqWorkbook.columns.hidden")}
                </span>
              )}
              {!layout.detected && (
                <span className="text-xs font-normal text-muted-foreground">
                  {t("boqWorkbook.columns.notFound")}
                </span>
              )}
            </label>
            {chosen && (
              <div className="grid gap-2 sm:grid-cols-2">
                <div className="grid gap-1">
                  <Label htmlFor={`${id}-row`}>{t("boqWorkbook.columns.headerRow")}</Label>
                  <Input
                    id={`${id}-row`}
                    type="number"
                    min={1}
                    max={1000}
                    value={chosen.headerRow}
                    disabled={disabled}
                    onChange={(event) =>
                      update(layout, {
                        ...chosen,
                        headerRow: Math.min(1000, Math.max(1, Number(event.target.value) || 1)),
                      })
                    }
                  />
                </div>
                {ROLES.map((role) => (
                  <div key={role.key} className="grid gap-1">
                    <Label htmlFor={`${id}-${role.key}`}>
                      {t(`boqWorkbook.columns.${role.key}`)}
                      {role.required && " *"}
                    </Label>
                    <select
                      id={`${id}-${role.key}`}
                      className={selectClass}
                      aria-required={role.required}
                      value={chosen[role.key] ?? ""}
                      disabled={disabled}
                      onChange={(event) =>
                        update(layout, { ...chosen, [role.key]: event.target.value || null })
                      }
                    >
                      <option value="">
                        {t(
                          role.required ? "boqWorkbook.columns.choose" : "boqWorkbook.columns.none",
                        )}
                      </option>
                      {layout.columns.map((column) => (
                        <option key={column.letter} value={column.letter}>
                          {column.header ? `${column.letter} · ${column.header}` : column.letter}
                        </option>
                      ))}
                    </select>
                  </div>
                ))}
              </div>
            )}
          </fieldset>
        );
      })}
    </section>
  );
}
