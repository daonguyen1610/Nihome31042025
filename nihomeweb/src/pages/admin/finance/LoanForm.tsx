import { useState, type FormEvent } from "react";
import { Plus, Trash2 } from "lucide-react";

import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { MoneyInput } from "@/components/ui/money-input";
import { SearchableSelect } from "@/components/ui/searchable-select";
import { Textarea } from "@/components/ui/textarea";
import { extractApiError } from "@/lib/apiError";
import { useI18n } from "@/lib/i18n";
import type { LoanScheduleLine } from "@/services/admin/financeApi";

export type LoanField = {
  /** Another label key, when the same field name means something else on this form. */
  labelKey?: string;
  name: string;
  type?: "text" | "textarea" | "date" | "money" | "select";
  required?: boolean;
  requiredWhen?: (values: LoanValues) => boolean;
  options?: { value: string; label: string }[];
  maxLength?: number;
};

export type LoanValues = Record<string, string | number>;

/** Every loan action is one short form, so they share one. */
export function LoanForm({
  fields,
  initial,
  note,
  submitLabel,
  onSubmit,
  onCancel,
}: {
  fields: LoanField[];
  initial?: LoanValues;
  note?: string;
  submitLabel: string;
  onSubmit: (values: LoanValues) => Promise<void>;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const [values, setValues] = useState<LoanValues>(initial ?? {});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (name: string, value: string | number) =>
    setValues((current) => ({ ...current, [name]: value }));
  const isRequired = (field: LoanField) => field.required || field.requiredWhen?.(values);

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    const missing = fields.find(
      (field) => isRequired(field) && !String(values[field.name] ?? "").trim(),
    );
    if (missing)
      return setError(
        t("loans.error.required").replace(
          "{field}",
          t(missing.labelKey ?? `loans.field.${missing.name}`),
        ),
      );
    setBusy(true);
    setError(null);
    try {
      await onSubmit(values);
    } catch (failure) {
      setError(extractApiError(failure, t("loans.error.save"), t));
      setBusy(false);
    }
  };

  return (
    <form className="space-y-4" onSubmit={submit} noValidate>
      {note && <p className="text-sm text-muted-foreground">{note}</p>}
      <div className="grid gap-4 sm:grid-cols-2">
        {fields.map((field) => {
          const id = `loan-${field.name}`;
          const value = values[field.name] ?? "";
          return (
            <div
              key={field.name}
              className={`min-w-0 space-y-1.5 ${field.type === "textarea" ? "sm:col-span-2" : ""}`}
            >
              <Label htmlFor={id}>
                {t(field.labelKey ?? `loans.field.${field.name}`)}
                {isRequired(field) ? " *" : ""}
              </Label>
              {field.type === "textarea" ? (
                <Textarea
                  id={id}
                  required={isRequired(field)}
                  maxLength={field.maxLength}
                  value={value}
                  onChange={(event) => set(field.name, event.target.value)}
                />
              ) : field.type === "money" ? (
                <MoneyInput
                  id={id}
                  decimalScale={2}
                  value={Number(value) || 0}
                  onChange={(next) => set(field.name, next)}
                />
              ) : field.type === "select" ? (
                <SearchableSelect
                  id={id}
                  placeholder={t("loans.choose")}
                  value={String(value)}
                  onChange={(next) => set(field.name, next)}
                  options={field.options ?? []}
                />
              ) : (
                <Input
                  id={id}
                  type={field.type === "date" ? "date" : "text"}
                  maxLength={field.maxLength}
                  value={value}
                  onChange={(event) => set(field.name, event.target.value)}
                />
              )}
            </div>
          );
        })}
      </div>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="flex flex-wrap justify-end gap-2">
        <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>
          {t("common.cancel")}
        </Button>
        <Button type="submit" disabled={busy}>
          {submitLabel}
        </Button>
      </div>
    </form>
  );
}

/** The repayment schedule as the bank announced it (007 FR-077). */
export function LoanScheduleForm({
  initial,
  onSubmit,
  onCancel,
}: {
  initial: LoanScheduleLine[];
  onSubmit: (lines: LoanScheduleLine[], reason: string) => Promise<void>;
  onCancel: () => void;
}) {
  const { t } = useI18n();
  const blank = { dueOn: "", principal: 0, interest: 0 };
  const [lines, setLines] = useState<LoanScheduleLine[]>(initial.length ? initial : [blank]);
  const [reason, setReason] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const set = (index: number, change: Partial<LoanScheduleLine>) =>
    setLines((current) =>
      current.map((line, at) => (at === index ? { ...line, ...change } : line)),
    );

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    if (lines.some((line) => !line.dueOn || line.principal + line.interest <= 0))
      return setError(t("loans.error.scheduleLine"));
    if (initial.length && reason.trim().length < 3)
      return setError(t("loans.error.REASON_REQUIRED"));
    setBusy(true);
    setError(null);
    try {
      await onSubmit(lines, reason.trim());
    } catch (failure) {
      setError(extractApiError(failure, t("loans.error.save"), t));
      setBusy(false);
    }
  };

  return (
    <form className="space-y-3" onSubmit={submit} noValidate>
      <p className="text-sm text-muted-foreground">{t("loans.scheduleNote")}</p>
      {lines.map((line, index) => (
        <div key={index} className="grid gap-2 sm:grid-cols-[1fr_1fr_1fr_auto] sm:items-end">
          <div className="space-y-1.5">
            <Label htmlFor={`loan-due-${index}`}>{t("loans.field.dueOn")}</Label>
            <Input
              id={`loan-due-${index}`}
              type="date"
              value={line.dueOn}
              onChange={(event) => set(index, { dueOn: event.target.value })}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor={`loan-principal-${index}`}>{t("loans.field.principal")}</Label>
            <MoneyInput
              id={`loan-principal-${index}`}
              decimalScale={2}
              value={line.principal}
              onChange={(principal) => set(index, { principal })}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor={`loan-interest-${index}`}>{t("loans.field.interest")}</Label>
            <MoneyInput
              id={`loan-interest-${index}`}
              decimalScale={2}
              value={line.interest}
              onChange={(interest) => set(index, { interest })}
            />
          </div>
          <Button
            type="button"
            variant="ghost"
            size="icon"
            aria-label={t("common.delete")}
            onClick={() => setLines((current) => current.filter((_, at) => at !== index))}
          >
            <Trash2 className="h-4 w-4" />
          </Button>
        </div>
      ))}
      <Button
        type="button"
        variant="outline"
        size="sm"
        onClick={() => setLines((current) => [...current, blank])}
      >
        <Plus className="mr-1 h-4 w-4" />
        {t("loans.addLine")}
      </Button>
      {initial.length > 0 && (
        <div className="space-y-1.5">
          <Label htmlFor="loan-schedule-reason">{t("loans.field.reason")} *</Label>
          <Textarea
            id="loan-schedule-reason"
            maxLength={500}
            value={reason}
            onChange={(event) => setReason(event.target.value)}
          />
        </div>
      )}
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="flex flex-wrap justify-end gap-2">
        <Button type="button" variant="outline" disabled={busy} onClick={onCancel}>
          {t("common.cancel")}
        </Button>
        <Button type="submit" disabled={busy}>
          {t("loans.saveSchedule")}
        </Button>
      </div>
    </form>
  );
}
