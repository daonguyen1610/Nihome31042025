import { useLayoutEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { ChevronDown, Plus } from "lucide-react";
import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { StatusPill } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import { Checkbox } from "@/components/ui/checkbox";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { randomId } from "@/lib/randomId";
import { matchesAllTerms } from "@/lib/searchMatch";
import type {
  MaterialSample,
  MaterialSampleBoqLineOption,
  MaterialSampleLine,
  MaterialSampleLineInput,
  MaterialSampleRoundLine,
} from "@/services/materialSamplesApi";
import { MATERIAL_SAMPLE_STATUS_TONE } from "./constructionStatus";

export interface EditorRow {
  key: string;
  number: number;
  input: MaterialSampleLineInput;
  locked?: MaterialSampleLine;
}

export function editorRow(line?: MaterialSampleLine): EditorRow {
  return {
    key: line ? String(line.id) : randomId(),
    number: line?.lineNumber ?? 1,
    locked: line?.passed ? line : undefined,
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
      plannedSubmitDate: line ? line.plannedSubmitDate : "",
      boqLineIds: line?.boqLines.map((x) => String(x.projectBoqLineId)) ?? [],
    },
  };
}

export type Feedback = { id: string; message: string } | null;

export function SampleField({
  id,
  label,
  required = true,
  hint,
  error,
  children,
}: {
  id: string;
  label: string;
  required?: boolean;
  hint?: string;
  error: Feedback;
  children: (props: {
    id: string;
    "aria-required"?: true;
    "aria-invalid"?: true;
    "aria-describedby"?: string;
  }) => ReactNode;
}) {
  const invalid = error?.id === id;
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = invalid ? `${id}-error` : undefined;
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
        "aria-required": required || undefined,
        "aria-invalid": invalid || undefined,
        "aria-describedby": [hintId, errorId].filter(Boolean).join(" ") || undefined,
      })}
      {hint && (
        <p id={hintId} className="text-xs text-muted-foreground">
          {hint}
        </p>
      )}
      <AdminFieldError id={errorId} message={invalid ? error.message : null} />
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
const MAX_LINES = 50;
const MAX_BOQ_LINKS = 50;

function isRequired(field: (typeof fields)[number][0]) {
  return field !== "materialCode" && field !== "note" && field !== "contractStartDate";
}

export function lineFeedbackId(key: string, property?: string) {
  return property === "boqLineIds" || fields.some(([field]) => field === property)
    ? `line-${key}-${property}`
    : `line-${key}`;
}

function fieldLabel(key: (typeof fields)[number][0]) {
  return "materialSamples.field." + key.replace(/Date$/, "");
}

export function validateRows(rows: EditorRow[], t: ReturnType<typeof useI18n>["t"]): Feedback {
  if (rows.length < 1 || rows.length > MAX_LINES)
    return { id: "ms-error", message: t("materialSamples.error.fieldInvalid") };

  for (const { key, input, locked } of rows) {
    if (locked) continue;
    for (const [field, maxLength] of fields) {
      const value = input[field]?.trim() ?? "";
      if (isRequired(field) && !value)
        return {
          id: lineFeedbackId(key, field),
          message: t("materialSamples.validation.requiredField", { field: t(fieldLabel(field)) }),
        };
      if (maxLength && value.length > maxLength)
        return {
          id: lineFeedbackId(key, field),
          message: t("materialSamples.maxCharacters", { max: maxLength }),
        };
    }
  }
  return null;
}

function Outcome({ line }: { line?: MaterialSampleRoundLine }) {
  const { t } = useI18n();
  if (!line?.result) return null;
  return (
    <div className="space-y-1">
      <StatusPill tone={MATERIAL_SAMPLE_STATUS_TONE[line.result]}>
        {t(`materialSamples.result.${line.result}`)}
      </StatusPill>
      {line.resultComment && <p className="whitespace-pre-wrap text-sm">{line.resultComment}</p>}
    </div>
  );
}

export function SampleLineCard({
  line,
  showBoqInSummary = false,
  children,
}: {
  line: MaterialSampleLine | MaterialSampleRoundLine;
  showBoqInSummary?: boolean;
  children?: ReactNode;
}) {
  const { t, lang } = useI18n();
  const codes =
    "boqLines" in line ? line.boqLines.map((x) => x.itemCode).join(", ") : line.boqItemCodes;
  const outcome = "result" in line && <Outcome line={line} />;
  const boq = (
    <p>{codes ? t("materialSamples.round.boq", { codes }) : t("materialSamples.boqLinesNone")}</p>
  );
  return (
    <div className="min-w-0 space-y-2 rounded-lg border border-border/80 bg-card p-3 text-sm [overflow-wrap:anywhere]">
      <h4 className="font-semibold">
        {t("materialSamples.lineNumber", { number: line.lineNumber })} · {line.name}
      </h4>
      <p>
        <span className="text-muted-foreground">{t(fieldLabel("materialCode"))}</span>
        {" · "}
        <span className="font-mono">{line.materialCode || "—"}</span>
      </p>
      {showBoqInSummary && boq}
      {outcome}
      <details>
        <summary className="w-fit cursor-pointer rounded py-1 font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring [@media(pointer:coarse)]:min-h-11 [@media(pointer:coarse)]:py-3">
          {t(
            showBoqInSummary ? "materialSamples.lineDetails" : "materialSamples.round.lineDetails",
          )}
        </summary>
        <div className="space-y-2 pt-2">
          <dl className="grid gap-2 sm:grid-cols-2">
            {fields.map(([key, length]) => {
              if (key === "name" || key === "materialCode") return null;
              const value = line[key];
              return (
                <div key={key} className={length === 1000 ? "min-w-0 sm:col-span-2" : "min-w-0"}>
                  <dt className="text-muted-foreground">{t(fieldLabel(key))}</dt>
                  <dd className={length ? "whitespace-pre-wrap" : "font-mono tabular-nums"}>
                    {value ? (length ? value : formatDate(value, lang, { timeZone: "UTC" })) : "—"}
                  </dd>
                </div>
              );
            })}
          </dl>
          {!showBoqInSummary && boq}
        </div>
      </details>
      {children}
    </div>
  );
}

function BoqOptions({
  id,
  choices,
  selected,
  atLimit,
  onChange,
}: {
  id: string;
  choices: Map<string, MaterialSampleBoqLineOption>;
  selected: string[];
  atLimit: boolean;
  onChange: (ids: string[]) => void;
}) {
  const { t } = useI18n();
  const [query, setQuery] = useState("");
  const visible = Array.from(choices.entries()).filter(([, link]) =>
    matchesAllTerms(`${link.itemCode} ${link.description}`, query),
  );
  const searchId = `${id}-search`;

  return (
    <div id={id} className="space-y-2">
      <Label htmlFor={searchId}>{t("materialSamples.boqPicker.search")}</Label>
      <Input
        id={searchId}
        type="search"
        className="min-w-0 max-md:text-base"
        value={query}
        onChange={(event) => setQuery(event.target.value)}
        onKeyDown={(event) => {
          if (event.key === "Enter" && !event.nativeEvent.isComposing) event.preventDefault();
        }}
      />
      {visible.length ? (
        <div className="max-h-48 space-y-1 overflow-y-auto overscroll-contain rounded-md border p-2 text-sm">
          {visible.map(([value, link]) => {
            const checked = selected.includes(value);
            const controlId = `${id}-${value}`;
            return (
              <div
                key={value}
                className="flex items-start gap-2 pointer-coarse:min-h-11 pointer-coarse:items-center"
              >
                <Checkbox
                  id={controlId}
                  className="mt-0.5"
                  checked={checked}
                  disabled={!checked && atLimit}
                  onCheckedChange={(on) =>
                    onChange(
                      on === true ? [...selected, value] : selected.filter((x) => x !== value),
                    )
                  }
                />
                <Label
                  htmlFor={controlId}
                  className="min-w-0 flex-1 py-1 font-normal pointer-coarse:min-h-11 pointer-coarse:py-3"
                >
                  <span className="font-mono">{link.itemCode}</span> · {link.description}
                  {link.unit && ` (${link.unit})`}
                </Label>
              </div>
            );
          })}
        </div>
      ) : (
        <p role="status" className="text-sm text-muted-foreground">
          {t("common.noResults")}
        </p>
      )}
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
  const [openRow, setOpenRow] = useState<string | null>(null);
  const focusLine = useRef<string | null>(null);
  useLayoutEffect(() => {
    const key = focusLine.current;
    if (!key) return;
    focusLine.current = null;
    (
      document.getElementById(lineFeedbackId(key, "materialCode")) ??
      document.getElementById(lineFeedbackId(key))
    )?.focus();
  }, [rows]);
  const failed = item?.status === "Failed";
  const outcomes = new Map<number, MaterialSampleRoundLine>();
  if (failed) {
    for (const round of item.rounds)
      for (const line of round.lines) if (line.result) outcomes.set(line.lineNumber, line);
  }
  const count = rows.reduce((sum, row) => sum + (row.input.boqLineIds?.length ?? 0), 0);
  const choices = useMemo(() => {
    const choices = new Map(options.map((option) => [String(option.id), option]));
    // A previously linked item can move to another line even after a BOQ revision.
    for (const line of item?.lines ?? [])
      for (const link of line.boqLines) {
        const id = String(link.projectBoqLineId);
        if (!choices.has(id)) choices.set(id, { ...link, id: link.projectBoqLineId });
      }
    return choices;
  }, [item, options]);
  return (
    <>
      {rows.map(({ key, number, input, locked }, index) => {
        const outcome = outcomes.get(number);
        const selected = input.boqLineIds ?? [];
        const rowId = lineFeedbackId(key);
        const rowError = error?.id === rowId ? error.message : null;
        if (locked) {
          return (
            <div key={key} id={rowId} tabIndex={-1}>
              <SampleLineCard line={locked} showBoqInSummary>
                <p className="text-muted-foreground">{t("materialSamples.lockedLine")}</p>
                <AdminFieldError message={rowError} />
              </SampleLineCard>
            </div>
          );
        }
        const linksId = lineFeedbackId(key, "boqLineIds");
        const linksError = error?.id === linksId ? error.message : null;
        const pickerId = `${linksId}-options`;
        const open = openRow === key;
        const codes = selected
          .map((id) => choices.get(id)?.itemCode)
          .filter(Boolean)
          .join(", ");
        const change = (patch: Partial<MaterialSampleLineInput>) =>
          onChange(
            rows.map((row) => (row.key === key ? { ...row, input: { ...input, ...patch } } : row)),
          );
        return (
          <fieldset
            key={key}
            id={rowId}
            tabIndex={-1}
            aria-describedby={rowError ? `${rowId}-error` : undefined}
            className="min-w-0 space-y-3 rounded-lg border border-border/80 bg-card p-3 [overflow-wrap:anywhere]"
          >
            <legend className="px-1 font-semibold">
              {t("materialSamples.lineNumber", {
                number: formatNumber(failed ? number : index + 1),
              })}
            </legend>
            <AdminFieldError id={`${rowId}-error`} message={rowError} />
            <Outcome line={outcome} />
            <div className="grid gap-3 sm:grid-cols-2">
              {fields.map(([field, length]) => (
                <div key={field} className={length === 1000 ? "min-w-0 sm:col-span-2" : "min-w-0"}>
                  <SampleField
                    id={`line-${key}-${field}`}
                    label={t(fieldLabel(field))}
                    error={error}
                    required={isRequired(field)}
                    hint={
                      field === "materialCode" || field === "note"
                        ? t("materialSamples.maxCharacters", { max: length })
                        : undefined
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
                          className="min-w-0"
                          value={input[field] ?? ""}
                          maxLength={length || undefined}
                          autoCapitalize={field === "materialCode" ? "none" : undefined}
                          spellCheck={field === "materialCode" ? false : undefined}
                          onChange={(e) => change({ [field]: e.target.value })}
                        />
                      )
                    }
                  </SampleField>
                </div>
              ))}
            </div>
            <fieldset
              id={linksId}
              tabIndex={-1}
              aria-invalid={linksError ? true : undefined}
              aria-describedby={`${linksId}-hint${linksError ? ` ${linksId}-error` : ""}`}
              className="min-w-0 space-y-2"
            >
              <legend className="text-sm font-medium">{t("materialSamples.boqLinesLabel")}</legend>
              <p id={`${linksId}-hint`} className="text-xs text-muted-foreground">
                {t("materialSamples.boqLinesHint")}
              </p>
              {choices.size ? (
                <>
                  <Button
                    type="button"
                    variant="outline"
                    className="h-auto min-h-9 max-w-full whitespace-normal text-left"
                    aria-expanded={open}
                    aria-controls={open ? pickerId : undefined}
                    onClick={() => setOpenRow(open ? null : key)}
                  >
                    {t("materialSamples.boqPicker.choose", { count: selected.length })}
                    <ChevronDown className={open ? "rotate-180" : undefined} aria-hidden="true" />
                  </Button>
                  {codes && <p className="font-mono text-xs">{codes}</p>}
                  {open && (
                    <BoqOptions
                      id={pickerId}
                      choices={choices}
                      selected={selected}
                      atLimit={count >= MAX_BOQ_LINKS}
                      onChange={(boqLineIds) => change({ boqLineIds })}
                    />
                  )}
                </>
              ) : (
                <p className="text-sm text-muted-foreground">
                  {t("materialSamples.boqLinesEmpty")}
                </p>
              )}
              <AdminFieldError id={`${linksId}-error`} message={linksError} />
            </fieldset>
            {rows.length > 1 && (!failed || outcome?.result === "Failed") && (
              <Button
                type="button"
                variant="ghost"
                className="text-danger-strong"
                onClick={() => {
                  const next = rows.filter((row) => row.key !== key);
                  focusLine.current = next[Math.min(index, next.length - 1)].key;
                  onChange(next);
                }}
              >
                {t("materialSamples.removeLine")}
              </Button>
            )}
          </fieldset>
        );
      })}
      <p className="text-sm text-muted-foreground">
        {t("materialSamples.lineCountLabel")} · {formatNumber(rows.length)} /{" "}
        {formatNumber(MAX_LINES)}
      </p>
      <p className="text-sm text-muted-foreground">{t("materialSamples.linkCount", { count })}</p>
      {!failed && (
        <Button
          type="button"
          variant="outline"
          disabled={rows.length >= MAX_LINES}
          onClick={() => {
            const row = editorRow();
            focusLine.current = row.key;
            onChange([...rows, row]);
          }}
        >
          <Plus className="mr-2 h-4 w-4" />
          {t("materialSamples.addLine")}
        </Button>
      )}
    </>
  );
}
