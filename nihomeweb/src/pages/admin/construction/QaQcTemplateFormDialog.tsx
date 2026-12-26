import { AdminFieldError } from "@/components/admin/AdminFieldError";
import { AdminFormFooter } from "@/components/admin/AdminFormFooter";
import { useState, type FormEvent } from "react";
import { Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import {
  parseQaQcTemplateSchema,
  serializeQaQcTemplateSchema,
  type QaQcTemplateItem,
} from "./qaQcChecklist";
import {
  nextChecklistItem,
  type QaQcTemplateSeed,
  type QaQcTemplateValues,
} from "./qaQcTemplateSeed";

interface DialogProps {
  seed: QaQcTemplateSeed | null;
  acting: boolean;
  canEditJson: boolean;
  onClose: () => void;
  onSubmit: (values: QaQcTemplateValues) => Promise<void>;
}

/** Add a template or make the next version of one. It owns the form state, so each opening starts clean. */
export function QaQcTemplateFormDialog({ seed, acting, onClose, ...rest }: DialogProps) {
  return (
    <Dialog open={seed !== null} onOpenChange={(open) => !open && !acting && onClose()}>
      <DialogContent
        className="max-h-[calc(100dvh-2rem)] overflow-hidden p-0 sm:max-w-3xl"
        onEscapeKeyDown={(event) => acting && event.preventDefault()}
        onInteractOutside={(event) => acting && event.preventDefault()}
      >
        {seed && (
          <TemplateForm
            key={seed.versionOf ? `${seed.code}-next` : "new"}
            seed={seed}
            acting={acting}
            onClose={onClose}
            {...rest}
          />
        )}
      </DialogContent>
    </Dialog>
  );
}

function TemplateForm({
  seed,
  acting,
  canEditJson,
  onClose,
  onSubmit,
}: DialogProps & { seed: QaQcTemplateSeed }) {
  const { t } = useI18n();
  const { toast } = useToast();
  const { versionOf } = seed;
  const [form, setForm] = useState({ code: seed.code, nameVi: seed.nameVi });
  const [checklistAttempted, setChecklistAttempted] = useState(false);
  const [jsonError, setJsonError] = useState(false);
  const [checklistItems, setChecklistItems] = useState(seed.items);
  const [advancedJson, setAdvancedJson] = useState(() => serializeQaQcTemplateSchema(seed.items));

  const changeItems = (next: QaQcTemplateItem[]) => {
    setJsonError(false);
    setChecklistItems(next);
    setAdvancedJson(serializeQaQcTemplateSchema(next));
  };
  const updateChecklistItem = (index: number, patch: Partial<QaQcTemplateItem>) =>
    changeItems(
      checklistItems.map((item, itemIndex) => (itemIndex === index ? { ...item, ...patch } : item)),
    );
  const applyAdvancedJson = () => {
    try {
      const items = parseQaQcTemplateSchema(advancedJson);
      if (items.length === 0) throw new Error("empty-checklist");
      changeItems(items);
      toast({ title: t("construction.qaQc.advancedApplied") });
    } catch {
      setJsonError(true);
    }
  };
  const missingCriteria = checklistItems.filter((item) => !item.acceptanceCriteria.trim()).length;
  const submit = (event: FormEvent) => {
    event.preventDefault();
    if (acting) return;
    if (
      checklistItems.length === 0 ||
      checklistItems.some((item) => !item.title.trim() || !item.acceptanceCriteria.trim())
    ) {
      setChecklistAttempted(true);
      return;
    }
    void onSubmit({
      code: form.code.trim(),
      nameVi: form.nameVi.trim(),
      schemaJson: serializeQaQcTemplateSchema(checklistItems),
    });
  };

  return (
    <form
      onSubmit={submit}
      className="flex max-h-[calc(100dvh-2rem)] min-h-0 min-w-0 flex-col"
      aria-busy={acting}
    >
      <div className="min-h-0 space-y-5 overflow-y-auto overflow-x-hidden overscroll-contain [overflow-wrap:anywhere] px-4 pb-6 pt-5 sm:px-6 sm:pt-6">
        <DialogHeader className="pr-8 text-left">
          <DialogTitle>
            {versionOf
              ? t("construction.qaQc.newVersionTitle", { code: versionOf.code })
              : t("construction.qaQc.newTemplate")}
          </DialogTitle>
          <DialogDescription>
            {versionOf
              ? t("construction.qaQc.newVersionIntro", { code: versionOf.code })
              : t("construction.qaQc.templateFormIntro")}
          </DialogDescription>
        </DialogHeader>
        <div className="grid gap-4 sm:grid-cols-2">
          <div className="space-y-1.5">
            <Label htmlFor="qa-template-code">{t("construction.qaQc.templateCode")} *</Label>
            <Input
              id="qa-template-code"
              required
              maxLength={60}
              disabled={versionOf !== null}
              value={form.code}
              onChange={(event) => setForm({ ...form, code: event.target.value })}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="qa-template-nameVi">{t("construction.qaQc.nameVi")} *</Label>
            <Input
              id="qa-template-nameVi"
              required
              maxLength={200}
              value={form.nameVi}
              onChange={(event) => setForm({ ...form, nameVi: event.target.value })}
            />
          </div>
        </div>
        {versionOf && missingCriteria > 0 && (
          <p
            role="status"
            className="rounded-lg border border-warning/30 bg-warning-soft/60 px-3 py-2 text-sm"
          >
            {t("construction.qaQc.criteriaMissingHint", { count: missingCriteria })}
          </p>
        )}
        <fieldset className="min-w-0 max-w-full rounded-lg border">
          <legend className="ml-3 px-1 text-sm font-semibold">
            {t("construction.qaQc.checklistDefinition")}
          </legend>
          <div className="space-y-4 p-4 pt-2">
            <p className="text-sm text-muted-foreground">
              {t("construction.qaQc.checklistDefinitionHint")}
            </p>
            <ol className="divide-y rounded-md border">
              {checklistItems.map((item, index) => (
                <li key={`${item.code}-${index}`} className="space-y-3 p-3 sm:p-4">
                  <div className="flex items-center justify-between gap-3">
                    <p className="text-sm font-medium">
                      {t("construction.qaQc.inspectionItem")} {groupNumber(index + 1)}
                    </p>
                    <Button
                      type="button"
                      size="icon"
                      variant="ghost"
                      className="h-11 w-11 shrink-0 text-muted-foreground"
                      disabled={checklistItems.length === 1}
                      aria-label={t("construction.qaQc.removeInspectionItem")}
                      onClick={() => {
                        const next = checklistItems.filter((_, itemIndex) => itemIndex !== index);
                        changeItems(next);
                      }}
                    >
                      <Trash2 className="h-4 w-4" />
                    </Button>
                  </div>
                  <div className="grid gap-3 sm:grid-cols-2">
                    <div className="space-y-1.5">
                      <Label htmlFor={`qa-item-${index}`}>
                        {t("construction.qaQc.inspectionItem")} *
                      </Label>
                      <Input
                        aria-invalid={(checklistAttempted && !item.title.trim()) || undefined}
                        aria-describedby={
                          checklistAttempted && !item.title.trim()
                            ? `qa-item-${index}-error`
                            : undefined
                        }
                        id={`qa-item-${index}`}
                        required
                        maxLength={300}
                        placeholder={t("construction.qaQc.inspectionItemExample")}
                        value={item.title}
                        onChange={(event) =>
                          updateChecklistItem(index, { title: event.target.value })
                        }
                      />
                      {checklistAttempted && !item.title.trim() && (
                        <AdminFieldError
                          id={`qa-item-${index}-error`}
                          message={t("form.required")}
                        />
                      )}
                    </div>
                    <div className="space-y-1.5">
                      <Label htmlFor={`qa-criteria-${index}`}>
                        {t("construction.qaQc.acceptanceCriteria")} *
                      </Label>
                      <Input
                        aria-invalid={
                          (checklistAttempted && !item.acceptanceCriteria.trim()) || undefined
                        }
                        aria-describedby={
                          checklistAttempted && !item.acceptanceCriteria.trim()
                            ? `qa-criteria-${index}-error`
                            : undefined
                        }
                        id={`qa-criteria-${index}`}
                        required
                        maxLength={1000}
                        placeholder={t("construction.qaQc.acceptanceCriteriaExample")}
                        value={item.acceptanceCriteria}
                        onChange={(event) =>
                          updateChecklistItem(index, {
                            acceptanceCriteria: event.target.value,
                          })
                        }
                      />
                      {checklistAttempted && !item.acceptanceCriteria.trim() && (
                        <AdminFieldError
                          id={`qa-criteria-${index}-error`}
                          message={t("form.required")}
                        />
                      )}
                    </div>
                  </div>
                </li>
              ))}
            </ol>
            <Button
              type="button"
              variant="outline"
              onClick={() => {
                const next = [...checklistItems, nextChecklistItem(checklistItems)];
                changeItems(next);
              }}
            >
              <Plus className="mr-2 h-4 w-4" />
              {t("construction.qaQc.addInspectionItem")}
            </Button>
          </div>
        </fieldset>
        {canEditJson && (
          <details className="rounded-lg border bg-muted/30 px-4 py-3">
            <summary className="cursor-pointer text-sm font-medium">
              {t("construction.qaQc.advancedJson")}
            </summary>
            <div className="mt-3 space-y-3">
              <p className="text-xs text-muted-foreground">
                {t("construction.qaQc.advancedJsonHint")}
              </p>
              <Textarea
                aria-label={t("a11yUi.checklistSchema")}
                maxLength={20000}
                spellCheck={false}
                className="min-h-36 font-mono text-xs"
                value={advancedJson}
                aria-invalid={jsonError || undefined}
                aria-describedby={jsonError ? "qa-advanced-json-error" : undefined}
                onChange={(event) => {
                  setAdvancedJson(event.target.value);
                  setJsonError(false);
                }}
              />
              <AdminFieldError
                id="qa-advanced-json-error"
                message={jsonError ? t("construction.qaQc.invalidSchemaJson") : null}
              />
              <Button type="button" size="sm" variant="outline" onClick={applyAdvancedJson}>
                {t("construction.qaQc.applyJson")}
              </Button>
            </div>
          </details>
        )}
      </div>
      {checklistAttempted && checklistItems.length === 0 && (
        <AdminFieldError message={t("construction.qaQc.checklistRequired")} />
      )}
      <AdminFormFooter className="shrink-0 gap-2 border-t bg-background px-4 py-3 sm:px-6">
        <Button type="button" variant="outline" disabled={acting} onClick={onClose}>
          {t("common.cancel")}
        </Button>
        <Button type="submit" disabled={acting}>
          {t("construction.qaQc.saveTemplate")}
        </Button>
      </AdminFormFooter>
    </form>
  );
}
