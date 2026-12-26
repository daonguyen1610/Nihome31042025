import { useUiError } from "@/hooks/useUiError";
import { STATUS_TONE_CLASSES } from "@/components/admin/StatusPill";
import { getUiError } from "@/lib/apiError";
import { FieldScope } from "@/components/ui/field-scope";
import { useEffect, useRef, useState } from "react";
import { ChevronRight, Download, Loader2, Pencil, Plus, Save, Trash2, Upload } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirmation";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import {
  adminApi,
  type CsvImportError,
  type SurveyConditionCategory,
  type SurveyConditionOption,
  type SurveyConditionStatus,
  type SurveyResponse,
  type SurveySiteConditionRequest,
} from "@/services/adminApi";
import { groupNumber } from "@/lib/numberFormat";
import { InfoTip } from "@/components/ui/info-tip";

type Props = {
  survey: SurveyResponse;
  canManage: boolean;
  onRefresh: () => Promise<void>;
};

const CATEGORIES: SurveyConditionCategory[] = ["RightOfWay", "Elevation", "Infrastructure"];
const STATUSES: SurveyConditionStatus[] = [
  "Unknown",
  "Available",
  "Unavailable",
  "NeedsInvestigation",
];
const NO_UNIT = "none";
const UNITS = [
  { code: "m", label: "m" },
  { code: "mm", label: "mm" },
  { code: "cm", label: "cm" },
  { code: "km", label: "km" },
  { code: "m2", label: "m²" },
  { code: "m3", label: "m³" },
  { code: "percent", label: "%" },
];
const STATUS_TONE: Record<SurveyConditionStatus, string> = {
  Unknown: STATUS_TONE_CLASSES.muted,
  Available: STATUS_TONE_CLASSES.muted,
  Unavailable: STATUS_TONE_CLASSES.danger,
  NeedsInvestigation: STATUS_TONE_CLASSES.warning,
};
const conditionKey = (condition: { category: string; code: string }) =>
  `${condition.category}:${condition.code}`;
const emptyCondition = (): SurveySiteConditionRequest => ({
  category: "RightOfWay",
  code: "",
  statusCode: "Unknown",
  numericValue: null,
  unitCode: null,
  referenceCode: null,
  description: null,
  note: null,
});

const saveBlob = (blob: Blob, fileName: string) => {
  const url = URL.createObjectURL(blob);
  const anchor = document.createElement("a");
  anchor.href = url;
  anchor.download = fileName;
  anchor.click();
  URL.revokeObjectURL(url);
};

const responseErrors = (error: unknown): CsvImportError[] => {
  const data = (error as { response?: { data?: { errors?: CsvImportError[] } } }).response?.data;
  return Array.isArray(data?.errors) ? data.errors : [];
};

export default function SurveyConditionsPanel({ survey, canManage, onRefresh }: Props) {
  const uiError = useUiError();
  const { t } = useI18n();
  const { toast } = useToast();
  const fileRef = useRef<HTMLInputElement>(null);
  const [rows, setRows] = useState<SurveySiteConditionRequest[]>(survey.siteConditions ?? []);
  const [errors, setErrors] = useState<CsvImportError[]>([]);
  const [formError, setFormError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [options, setOptions] = useState<SurveyConditionOption[]>([]);
  const confirmAction = useConfirm();
  // A card is read-only until its pencil is pressed; only one card is edited at a time.
  const [openIndex, setOpenIndex] = useState<number | null>(null);
  const [editing, setEditing] = useState<number | null>(null);
  const [draft, setDraft] = useState<SurveySiteConditionRequest>(emptyCondition());
  useEffect(() => {
    adminApi
      .getSurveyConditionOptions()
      .then((response) => setOptions(response.data))
      .catch((error) => setFormError(uiError(error)));
    // The pick-list comes from the server once per page.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  useEffect(() => {
    const next = survey.siteConditions ?? [];
    setRows(next);
  }, [survey.siteConditions]);

  const validate = (conditions: SurveySiteConditionRequest[]) => {
    if (conditions.length === 0) return t("surveys.conditions.validation.oneRequired");
    if (
      conditions.some(
        (row) =>
          !CATEGORIES.includes(row.category) ||
          !STATUSES.includes(row.statusCode) ||
          !row.code.trim(),
      )
    ) {
      return t("surveys.conditions.validation.required");
    }
    if (conditions.some((row) => row.numericValue != null && !Number.isFinite(row.numericValue))) {
      return t("surveys.conditions.validation.numeric");
    }
    return null;
  };

  const save = async (conditions: SurveySiteConditionRequest[]) => {
    const validation = validate(conditions);
    setFormError(validation);
    if (validation) return false;
    setBusy(true);
    try {
      await adminApi.replaceSurveyConditions(
        survey.id,
        conditions.map((row) => ({
          ...row,
          code: row.code.trim(),
          unitCode: row.unitCode?.trim() || null,
          referenceCode: row.referenceCode?.trim() || null,
          description: row.description?.trim() || null,
          note: row.note?.trim() || null,
        })),
      );
      toast({ title: t("surveys.conditions.saved") });
      await onRefresh();
      return true;
    } catch (error) {
      setFormError(uiError(error));
      return false;
    } finally {
      setBusy(false);
    }
  };

  const download = async () => {
    setBusy(true);
    try {
      saveBlob(
        (await adminApi.downloadSurveyConditionsTemplate()).data,
        "mau-dieu-kien-khao-sat.xlsx",
      );
    } catch (error) {
      toast({
        title: t("common.error"),
        description: uiError(error),
        variant: "destructive",
      });
    } finally {
      setBusy(false);
    }
  };

  const importCsv = async (file?: File) => {
    if (!file) return;
    setBusy(true);
    setErrors([]);
    try {
      await adminApi.importSurveyConditions(survey.id, file);
      toast({ title: t("surveys.conditions.imported") });
      await onRefresh();
    } catch (error) {
      const nextErrors = responseErrors(error);
      setErrors(nextErrors);
      if (nextErrors.length === 0) setFormError(uiError(error));
    } finally {
      setBusy(false);
      if (fileRef.current) fileRef.current.value = "";
    }
  };

  // Keep saved conditions identifiable when their options are unavailable.
  const savedConditionLabel = (row: SurveySiteConditionRequest) =>
    row.description?.trim() || row.code || "—";
  const conditionChoices = (row: SurveySiteConditionRequest) =>
    !row.code || options.some((option) => conditionKey(option) === conditionKey(row))
      ? options
      : [...options, { label: savedConditionLabel(row), category: row.category, code: row.code }];
  const conditionLabel = (row: SurveySiteConditionRequest) =>
    options.find((option) => conditionKey(option) === conditionKey(row))?.label ??
    savedConditionLabel(row);
  const pickCondition = (key: string) => {
    const option = options.find((item) => conditionKey(item) === key);
    if (!option) return;
    update({
      category: option.category,
      code: option.code,
      referenceCode: option.reference,
      ...(option.unit ? { unitCode: option.unit } : {}),
    });
  };
  const update = (patch: Partial<SurveySiteConditionRequest>) =>
    setDraft((row) => ({ ...row, ...patch }));

  const startEdit = (index: number) => {
    setFormError(null);
    setDraft({ ...(index < rows.length ? rows[index] : emptyCondition()) });
    setEditing(index);
    setOpenIndex(null);
  };
  const saveDraft = async () => {
    if (editing === null) return;
    const next =
      editing < rows.length
        ? rows.map((row, i) => (i === editing ? draft : row))
        : [...rows, draft];
    if (await save(next)) setEditing(null);
  };
  const removeRow = async (index: number) => {
    if (!(await confirmAction(t("form.confirmDelete")))) return;
    if (await save(rows.filter((_, i) => i !== index))) setEditing(null);
  };

  return (
    <div className="space-y-4" data-testid="survey-conditions">
      <section className="rounded-lg border bg-card p-4">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div>
            <h2 className="font-semibold flex items-center gap-2">
              {t("surveys.conditions.title")}
              <InfoTip>{t("surveys.conditions.hintExcel")}</InfoTip>
            </h2>
          </div>
          <div className="flex flex-wrap gap-2">
            <Button variant="outline" size="sm" disabled={busy} onClick={() => void download()}>
              <Download className="mr-2 h-4 w-4" />
              {t("surveys.conditions.downloadExcelTemplate")}
            </Button>
            {canManage && (
              <>
                <input
                  ref={fileRef}
                  type="file"
                  accept=".xlsx,.csv,text/csv"
                  className="hidden"
                  onChange={(event) => void importCsv(event.target.files?.[0])}
                />
                <Button
                  size="sm"
                  variant="outline"
                  disabled={busy}
                  onClick={() => fileRef.current?.click()}
                >
                  <Upload className="mr-2 h-4 w-4" />
                  {t("surveys.conditions.importExcel")}
                </Button>
              </>
            )}
          </div>
        </div>

        {canManage && (
          <p className="mt-2 text-sm text-muted-foreground">
            {t("surveys.conditions.uploadRequirements")}
          </p>
        )}

        {errors.length > 0 && (
          <div
            className="mt-3 rounded-md border border-destructive/20 bg-destructive/10 p-3"
            role="alert"
          >
            <p className="font-medium text-danger-strong">
              {t("surveys.conditions.importFileErrors")}
            </p>
            <ul className="mt-1 space-y-1 text-sm text-destructive">
              {errors.map((error, index) => (
                <li key={`${error.row}-${error.column}-${index}`}>
                  {error.row && error.column
                    ? `${t("surveys.conditions.errorLocation")
                        .replace("{row}", groupNumber(error.row))
                        .replace("{column}", groupNumber(error.column))}: `
                    : ""}
                  {error.message}
                </li>
              ))}
            </ul>
          </div>
        )}
        {formError && editing === null && (
          <p className="mt-3 text-sm text-destructive" role="alert">
            {formError}
          </p>
        )}

        <div className="mt-4 space-y-2">
          {rows.length === 0 && editing === null && (
            <p className="rounded-md border border-dashed p-5 text-center text-sm text-muted-foreground">
              {t("surveys.conditions.emptyExcel")}
            </p>
          )}
          <ul className="space-y-2">
            {rows.map((row, index) => (
              <li key={`${conditionKey(row)}-${index}`}>
                {editing === index ? (
                  <ConditionForm
                    draft={draft}
                    error={formError}
                    choices={conditionChoices(draft)}
                    busy={busy}
                    onPick={pickCondition}
                    onChange={update}
                    onSave={() => void saveDraft()}
                    onCancel={() => setEditing(null)}
                    onDelete={() => void removeRow(index)}
                  />
                ) : (
                  <ConditionCard
                    row={row}
                    label={conditionLabel(row)}
                    open={openIndex === index}
                    canEdit={canManage && editing === null}
                    onToggle={() => setOpenIndex(openIndex === index ? null : index)}
                    onEdit={() => startEdit(index)}
                  />
                )}
              </li>
            ))}
            {editing === rows.length && (
              <li>
                <ConditionForm
                  draft={draft}
                  error={formError}
                  choices={conditionChoices(draft)}
                  busy={busy}
                  onPick={pickCondition}
                  onChange={update}
                  onSave={() => void saveDraft()}
                  onCancel={() => setEditing(null)}
                />
              </li>
            )}
          </ul>
          {canManage && editing === null && (
            <Button
              variant="outline"
              size="sm"
              disabled={busy}
              onClick={() => startEdit(rows.length)}
            >
              <Plus className="mr-2 h-4 w-4" />
              {t("surveys.conditions.add")}
            </Button>
          )}
        </div>
      </section>
    </div>
  );
}

type CardProps = {
  row: SurveySiteConditionRequest;
  label: string;
  open: boolean;
  canEdit: boolean;
  onToggle: () => void;
  onEdit: () => void;
};

function ConditionCard({ row, label, open, canEdit, onToggle, onEdit }: CardProps) {
  const { t } = useI18n();
  const unit = UNITS.find((item) => item.code === row.unitCode)?.label;
  const value =
    row.numericValue == null ? "—" : `${groupNumber(row.numericValue)}${unit ? ` ${unit}` : ""}`;
  return (
    <div className="min-w-0 rounded-lg border bg-card [overflow-wrap:anywhere]">
      <div className="flex items-center gap-1 pr-2">
        <button
          type="button"
          aria-expanded={open}
          onClick={onToggle}
          className="grid min-w-0 flex-1 grid-cols-[1rem_1fr] items-center gap-x-3 sm:grid-cols-[1rem_1fr_auto] rounded-lg px-4 py-2.5 text-left hover:bg-muted/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        >
          <ChevronRight
            className={`h-4 w-4 text-muted-foreground transition-transform ${open ? "rotate-90" : ""}`}
          />
          <span className="min-w-0 font-medium">{label}</span>
          <span className="col-start-2 mt-1.5 flex flex-wrap items-center justify-between gap-x-3 gap-y-1 sm:col-start-3 sm:mt-0">
            <Badge variant="outline" className={STATUS_TONE[row.statusCode]}>
              {t(`surveys.conditions.status.${row.statusCode}`)}
            </Badge>
            <span
              className={`min-w-20 text-right text-sm tabular-nums ${row.numericValue == null ? "text-muted-foreground" : ""}`}
            >
              {value}
            </span>
          </span>
        </button>
        {canEdit && (
          <Button
            variant="ghost"
            size="icon"
            aria-label={`${t("common.edit")}: ${label}`}
            onClick={onEdit}
          >
            <Pencil className="h-4 w-4 text-muted-foreground" />
          </Button>
        )}
      </div>
      {open && (
        <dl className="space-y-2 border-t px-4 py-3 text-sm">
          {row.description && (
            <Detail term={t("surveys.conditions.field.description")} text={row.description} />
          )}
          {row.note && <Detail term={t("surveys.conditions.field.note")} text={row.note} />}
          {!row.description && !row.note && (
            <p className="text-muted-foreground">{t("surveys.conditions.noDetail")}</p>
          )}
        </dl>
      )}
    </div>
  );
}

function Detail({ term, text }: { term: string; text: string }) {
  return (
    <div>
      <dt className="text-xs text-muted-foreground">{term}</dt>
      <dd className="whitespace-pre-line">{text}</dd>
    </div>
  );
}

type FormProps = {
  draft: SurveySiteConditionRequest;
  error: string | null;
  choices: Pick<SurveyConditionOption, "label" | "category" | "code">[];
  busy: boolean;
  onPick: (key: string) => void;
  onChange: (patch: Partial<SurveySiteConditionRequest>) => void;
  onSave: () => void;
  onCancel: () => void;
  onDelete?: () => void;
};

function ConditionForm({
  draft,
  error,
  choices,
  busy,
  onPick,
  onChange,
  onSave,
  onCancel,
  onDelete,
}: FormProps) {
  const { t } = useI18n();
  const conditionError =
    !draft.code && error === t("surveys.conditions.validation.required") ? error : null;
  const numericError =
    draft.numericValue != null &&
    !Number.isFinite(draft.numericValue) &&
    error === t("surveys.conditions.validation.numeric")
      ? error
      : null;
  return (
    <div className="rounded-lg border border-ring/40 bg-card p-3">
      <div className="grid min-w-0 gap-3 sm:grid-cols-2 lg:grid-cols-5 [&>*]:min-w-0">
        <FieldScope className="sm:col-span-2">
          <Label>{t("surveys.conditions.field.condition")} *</Label>
          <Select value={draft.code ? conditionKey(draft) : ""} onValueChange={onPick} required>
            <SelectTrigger
              aria-invalid={!!conditionError}
              aria-describedby={conditionError ? "survey-condition-choice-error" : undefined}
            >
              <SelectValue placeholder={t("surveys.conditions.pickCondition")} />
            </SelectTrigger>
            <SelectContent>
              {choices.map((option) => (
                <SelectItem key={conditionKey(option)} value={conditionKey(option)}>
                  {option.label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
          {conditionError && (
            <p id="survey-condition-choice-error" role="alert" className="text-sm text-destructive">
              {conditionError}
            </p>
          )}
        </FieldScope>
        <FieldScope>
          <Label>
            {t("surveys.conditions.field.status")} <span aria-hidden>*</span>
          </Label>
          <Select
            value={draft.statusCode}
            required
            onValueChange={(value) => onChange({ statusCode: value as SurveyConditionStatus })}
          >
            <SelectTrigger>
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              {STATUSES.map((status) => (
                <SelectItem key={status} value={status}>
                  {t(`surveys.conditions.status.${status}`)}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </FieldScope>
        <FieldScope>
          <Label>{t("surveys.conditions.field.numericValue")}</Label>
          <Input
            type="number"
            aria-invalid={!!numericError}
            aria-describedby={numericError ? "survey-condition-quantity-error" : undefined}
            value={draft.numericValue ?? ""}
            onChange={(event) =>
              onChange({
                numericValue: event.target.value === "" ? null : Number(event.target.value),
              })
            }
          />
          {numericError && (
            <p
              id="survey-condition-quantity-error"
              role="alert"
              className="text-sm text-destructive"
            >
              {numericError}
            </p>
          )}
        </FieldScope>
        <FieldScope>
          <Label>{t("surveys.conditions.field.unit")}</Label>
          <Select
            value={draft.unitCode ?? NO_UNIT}
            onValueChange={(value) => onChange({ unitCode: value === NO_UNIT ? null : value })}
          >
            <SelectTrigger>
              <SelectValue />
            </SelectTrigger>
            <SelectContent>
              <SelectItem value={NO_UNIT}>{t("surveys.conditions.unit.none")}</SelectItem>
              {UNITS.map((unit) => (
                <SelectItem key={unit.code} value={unit.code}>
                  {unit.label}
                </SelectItem>
              ))}
            </SelectContent>
          </Select>
        </FieldScope>
        <FieldScope className="sm:col-span-2 lg:col-span-5">
          <Label>{t("surveys.conditions.field.description")}</Label>
          <Input
            maxLength={1000}
            value={draft.description ?? ""}
            onChange={(event) => onChange({ description: event.target.value })}
          />
        </FieldScope>
        <FieldScope className="sm:col-span-2 lg:col-span-5">
          <Label>{t("surveys.conditions.field.note")}</Label>
          <Textarea
            rows={2}
            maxLength={2000}
            value={draft.note ?? ""}
            onChange={(event) => onChange({ note: event.target.value })}
          />
        </FieldScope>
      </div>
      {error && !conditionError && !numericError && (
        <p role="alert" className="mt-2 text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="mt-3 flex flex-wrap items-center justify-between gap-2">
        {onDelete ? (
          <Button variant="ghost" size="sm" disabled={busy} onClick={onDelete}>
            <Trash2 className="mr-1 h-4 w-4" />
            {t("common.delete")}
          </Button>
        ) : (
          <span />
        )}
        <div className="flex flex-wrap gap-2">
          <Button variant="outline" size="sm" disabled={busy} onClick={onCancel}>
            {t("common.cancel")}
          </Button>
          <Button size="sm" disabled={busy} onClick={onSave}>
            {busy ? (
              <Loader2 className="mr-2 h-4 w-4 animate-spin" />
            ) : (
              <Save className="mr-2 h-4 w-4" />
            )}
            {t("common.save")}
          </Button>
        </div>
      </div>
    </div>
  );
}
