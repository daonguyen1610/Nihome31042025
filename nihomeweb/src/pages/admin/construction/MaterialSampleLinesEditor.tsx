import type { ReactNode } from "react";
import { Plus } from "lucide-react";
import { Button } from "@/components/ui/button";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import type {
  MaterialSample,
  MaterialSampleBoqLineOption,
  MaterialSampleLine,
  MaterialSampleLineInput,
  MaterialSampleRoundLine,
} from "@/services/materialSamplesApi";

export interface EditorRow {
  key: string;
  number: number;
  input: MaterialSampleLineInput;
}

export function editorRow(line?: MaterialSampleLine): EditorRow {
  return {
    key: line ? String(line.id) : randomId(),
    number: line?.lineNumber ?? 1,
    input: {
      id: line ? String(line.id) : null,
      materialCode: line?.materialCode ?? null,
      name: line?.name ?? "",
      specification: line?.specification ?? "",
      brand: line?.brand ?? "",
      origin: line?.origin ?? "",
      supplier: line?.supplier ?? "",
      usageLocation: line?.usageLocation ?? "",
      note: line?.note ?? null,
      contractStartDate: line?.contractStartDate ?? null,
      plannedSubmitDate: line?.plannedSubmitDate ?? "",
      boqLineIds: line?.boqLines.map((x) => String(x.projectBoqLineId)) ?? [],
    },
  };
}

export type Feedback = { id: string; message: string } | null;

export function SampleField({
  id,
  label,
  required = true,
  error,
  children,
}: {
  id: string;
  label: string;
  required?: boolean;
  error: Feedback;
  children: (props: {
    id: string;
    "aria-required": boolean;
    "aria-invalid": boolean;
    "aria-describedby"?: string;
  }) => ReactNode;
}) {
  const invalid = error?.id === id;
  return (
    <FieldScope className="min-w-0 space-y-1.5">
      <Label htmlFor={id}>
        {label}
        {required && (
          <span aria-hidden="true" className="ml-1 text-destructive">
            *
          </span>
        )}
      </Label>
      {children({
        id,
        "aria-required": required,
        "aria-invalid": invalid,
        "aria-describedby": invalid ? id + "-error" : undefined,
      })}
      {invalid && (
        <p role="alert" className="text-sm text-danger-strong" id={id + "-error"}>
          {error.message}
        </p>
      )}
    </FieldScope>
  );
}

const fields = [
  ["materialCode", 100],
  ["name", 200],
  ["specification", 1000],
  ["brand", 200],
  ["origin", 200],
  ["supplier", 200],
  ["usageLocation", 300],
  ["note", 1000],
  ["contractStartDate", 0],
  ["plannedSubmitDate", 0],
] as const;

function fieldLabel(key: (typeof fields)[number][0]) {
  return "materialSamples.field." + key.replace(/Date$/, "");
}

export function validateRows(rows: EditorRow[], t: ReturnType<typeof useI18n>["t"]): Feedback {
  for (const { key, input } of rows) {
    for (const [field] of fields) {
      if (
        field !== "materialCode" &&
        field !== "note" &&
        field !== "contractStartDate" &&
        !input[field].trim()
      )
        return {
          id: `line-${key}-${field}`,
          message: t("materialSamples.validation.requiredField", { field: t(fieldLabel(field)) }),
        };
    }
  }
  return null;
}

function Outcome({ line }: { line?: MaterialSampleRoundLine }) {
  const { t } = useI18n();
  if (!line?.result) return null;
  return (
    <p className="whitespace-pre-wrap text-sm">
      <strong className={line.result === "Failed" ? "text-danger-strong" : undefined}>
        {t(`materialSamples.result.${line.result}`)}
      </strong>
      {line.resultComment && ` · ${line.resultComment}`}
    </p>
  );
}

export function SampleLineCard({
  line,
  children,
}: {
  line: MaterialSampleLine | MaterialSampleRoundLine;
  children?: ReactNode;
}) {
  const { t, lang } = useI18n();
  const codes =
    "boqLines" in line ? line.boqLines.map((x) => x.itemCode).join(", ") : line.boqItemCodes;
  return (
    <div className="min-w-0 space-y-2 rounded-md border p-3 text-sm [overflow-wrap:anywhere]">
      <h4 className="font-semibold">
        {[
          t("materialSamples.lineNumber", { number: formatNumber(line.lineNumber) }),
          line.materialCode,
          line.name,
        ]
          .filter(Boolean)
          .join(" · ")}
      </h4>
      <dl className="grid gap-2 sm:grid-cols-2">
        {fields.map(([key, length]) => {
          const value = line[key];
          if (!value || key === "materialCode" || key === "name") return null;
          return (
            <div key={key} className={length === 1000 ? "sm:col-span-2" : undefined}>
              <dt className="text-muted-foreground">{t(fieldLabel(key))}</dt>
              <dd className="whitespace-pre-wrap">
                {length ? value : formatDate(value, lang, { timeZone: "UTC" })}
              </dd>
            </div>
          );
        })}
      </dl>
      <p>{codes ? t("materialSamples.round.boq", { codes }) : t("materialSamples.boqLinesNone")}</p>
      {"result" in line && <Outcome line={line} />}
      {children}
    </div>
  );
}

export function MaterialSampleLinesEditor({
  item,
  rows,
  options,
  error,
  onChange,
}: {
  item: MaterialSample | null;
  rows: EditorRow[];
  options: MaterialSampleBoqLineOption[];
  error: Feedback;
  onChange: (rows: EditorRow[]) => void;
}) {
  const { t } = useI18n();
  const failed = item?.status === "Failed";
  const latest = failed ? item.rounds[item.rounds.length - 1] : null;
  const count = rows.reduce((sum, row) => sum + (row.input.boqLineIds?.length ?? 0), 0);
  // A previously linked item can move to another line even after a BOQ revision.
  const choices = new Map(options.map((option) => [option.id, option]));
  for (const line of item?.lines ?? [])
    for (const link of line.boqLines) {
      if (!choices.has(link.projectBoqLineId))
        choices.set(link.projectBoqLineId, { ...link, id: link.projectBoqLineId });
    }
  const links = Array.from(choices.values());
  return (
    <>
      {rows.map(({ key, number, input }, index) => {
        const outcome = latest?.lines.find((x) => x.lineNumber === number);
        const selected = input.boqLineIds ?? [];
        const change = (patch: Partial<MaterialSampleLineInput>) =>
          onChange(
            rows.map((row) => (row.key === key ? { ...row, input: { ...input, ...patch } } : row)),
          );
        return (
          <fieldset
            key={key}
            className="min-w-0 space-y-3 rounded-md border p-3 [overflow-wrap:anywhere]"
          >
            <legend className="px-1 font-semibold">
              {t("materialSamples.lineNumber", {
                number: formatNumber(failed ? number : index + 1),
              })}
            </legend>
            <Outcome line={outcome} />
            <div className="grid gap-3 sm:grid-cols-2">
              {fields.map(([field, length]) => (
                <div key={field} className={length === 1000 ? "sm:col-span-2" : undefined}>
                  <SampleField
                    id={`line-${key}-${field}`}
                    label={t(fieldLabel(field))}
                    error={error}
                    required={
                      field !== "materialCode" && field !== "note" && field !== "contractStartDate"
                    }
                  >
                    {(props) =>
                      length === 1000 ? (
                        <Textarea
                          {...props}
                          value={input[field] ?? ""}
                          maxLength={length}
                          onChange={(e) => change({ [field]: e.target.value })}
                        />
                      ) : (
                        <Input
                          {...props}
                          type={length ? "text" : "date"}
                          value={input[field] ?? ""}
                          maxLength={length || undefined}
                          onChange={(e) => change({ [field]: e.target.value })}
                        />
                      )
                    }
                  </SampleField>
                </div>
              ))}
            </div>
            <SampleField
              id={`line-${key}-boqLineIds`}
              label={t("materialSamples.boqLinesLabel")}
              required={false}
              error={error}
            >
              {(props) => (
                <div
                  {...props}
                  role="group"
                  aria-label={t("materialSamples.boqLinesLabel")}
                  tabIndex={-1}
                  className="max-h-48 space-y-1 overflow-y-auto rounded-md border p-2 text-sm focus:ring-2"
                >
                  {!links.length && <p>{t("materialSamples.boqLinesEmpty")}</p>}
                  {links.map((link) => {
                    const id = String(link.id);
                    const checked = selected.includes(id);
                    return (
                      <label key={id} className="flex items-start gap-2 py-1">
                        <input
                          type="checkbox"
                          className="mt-1"
                          checked={checked}
                          disabled={!checked && count >= 50}
                          onChange={() =>
                            change({
                              boqLineIds: checked
                                ? selected.filter((x) => x !== id)
                                : [...selected, id],
                            })
                          }
                        />
                        <span>
                          <strong>{link.itemCode}</strong> · {link.description}
                          {link.unit && ` (${link.unit})`}
                        </span>
                      </label>
                    );
                  })}
                </div>
              )}
            </SampleField>
            <p className="text-sm text-muted-foreground">
              {t("materialSamples.linkCount", { count: formatNumber(count) })}
            </p>
            {rows.length > 1 && (!failed || outcome?.result === "Failed") && (
              <Button
                type="button"
                variant="ghost"
                className="text-danger-strong"
                onClick={() => onChange(rows.filter((row) => row.key !== key))}
              >
                {t("materialSamples.removeLine")}
              </Button>
            )}
          </fieldset>
        );
      })}
      {!failed && (
        <Button
          type="button"
          variant="outline"
          disabled={rows.length >= 50}
          onClick={() => {
            const row = editorRow();
            onChange([...rows, row]);
            requestAnimationFrame(() =>
              document.getElementById(`line-${row.key}-materialCode`)?.focus(),
            );
          }}
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("materialSamples.addLine")}
        </Button>
      )}
    </>
  );
}
