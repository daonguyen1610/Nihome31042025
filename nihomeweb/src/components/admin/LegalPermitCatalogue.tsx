import { useState } from "react";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { localizedName } from "@/lib/category";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { adminApi } from "@/services/adminApi";
import type { LegalPermitCatalogueItem } from "@/services/legalChecklistTypes";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
  DialogTrigger,
} from "@/components/ui/dialog";
import { FieldScope } from "@/components/ui/field-scope";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import { Textarea } from "@/components/ui/textarea";
import { PageEmpty } from "@/components/PageState";

const DOCUMENTS_LIMIT = 2000;
const MAX_PROCESSING_DAYS = 3650;

export function LegalPermitCatalogueDetails({ item }: { item: LegalPermitCatalogueItem }) {
  const { t, lang } = useI18n();
  const documents = localizedName(
    {
      nameVi: item.requiredDocuments,
      nameEn: item.requiredDocumentsEn,
      nameZh: item.requiredDocumentsZh,
      nameJa: item.requiredDocumentsJa,
    },
    lang,
  );

  return (
    <>
      {item.processingDays != null ? (
        <span className="block text-sm text-muted-foreground">
          {t("legalTemplates.catalogue.daysValue", { days: groupNumber(item.processingDays) })}
        </span>
      ) : null}
      {documents ? (
        <span className="mt-1 block break-words text-sm">
          <span className="block font-medium">{t("legalTemplates.catalogue.documents")}</span>
          <span className="block whitespace-pre-wrap">{documents}</span>
        </span>
      ) : null}
    </>
  );
}

export default function LegalPermitCatalogue({
  items,
  canManage,
  onSaved,
}: {
  items: LegalPermitCatalogueItem[];
  canManage: boolean;
  onSaved: (item: LegalPermitCatalogueItem) => void;
}) {
  const { t, lang } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [editing, setEditing] = useState<LegalPermitCatalogueItem | null>(null);
  const [documents, setDocuments] = useState("");
  const [days, setDays] = useState("");
  const [error, setError] = useState("");
  const [saving, setSaving] = useState(false);

  const save = async () => {
    if (!canManage || !editing || saving) return;
    const processingDays = days === "" ? null : Number(days);
    if (
      processingDays != null &&
      (!Number.isInteger(processingDays) ||
        processingDays < 1 ||
        processingDays > MAX_PROCESSING_DAYS)
    ) {
      setError(t("legalTemplates.catalogue.daysHint"));
      return;
    }

    setError("");
    setSaving(true);
    try {
      const { data } = await adminApi.saveLegalPermitCatalogueItem(
        editing.code,
        {
          editVersion: editing.editVersion,
          requiredDocuments: documents.trim() || null,
          processingDays,
        },
        lang,
      );
      onSaved(data);
      setEditing(null);
      toast({ title: t("legalTemplates.catalogue.saved") });
    } catch (cause) {
      setError(uiError(cause));
    } finally {
      setSaving(false);
    }
  };

  return (
    <details className="rounded-lg border bg-card">
      <summary className="min-h-11 cursor-pointer rounded-lg px-4 py-3 text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring">
        {t("legalTemplates.catalogue.title")}
      </summary>
      {items.length === 0 ? (
        <PageEmpty message={t("legalTemplates.catalogue.empty")} />
      ) : (
        <ul className="divide-y border-t">
          {items.map((item) => (
            <li
              key={item.code}
              className="flex flex-wrap items-start justify-between gap-2 px-4 py-3"
            >
              <div className="min-w-0 flex-1 basis-44">
                <p className="break-words text-sm font-medium">{item.name}</p>
                <LegalPermitCatalogueDetails item={item} />
              </div>
              {canManage ? (
                <Dialog
                  open={editing?.code === item.code}
                  onOpenChange={(open) => {
                    if (saving) return;
                    setEditing(open ? item : null);
                    if (!open) return;
                    setDocuments(item.requiredDocuments ?? "");
                    setDays(String(item.processingDays ?? ""));
                    setError("");
                  }}
                >
                  <DialogTrigger asChild>
                    <Button
                      variant="outline"
                      aria-label={t("legalTemplates.catalogue.editName", { name: item.name })}
                    >
                      {t("common.edit")}
                    </Button>
                  </DialogTrigger>
                  {editing?.code === item.code ? (
                    <DialogContent className="flex max-h-[calc(100dvh-2rem)] w-[calc(100%-2rem)] flex-col overflow-hidden">
                      <form
                        className="flex min-h-0 flex-col gap-4"
                        noValidate
                        onSubmit={(event) => {
                          event.preventDefault();
                          void save();
                        }}
                      >
                        <DialogHeader className="shrink-0 break-words pr-6">
                          <DialogTitle>{t("legalTemplates.catalogue.edit")}</DialogTitle>
                          <DialogDescription>{item.name}</DialogDescription>
                        </DialogHeader>
                        <div className="min-h-0 space-y-3 overflow-y-auto overscroll-contain p-1">
                          <FieldScope className="space-y-1">
                            <Label>{t("legalTemplates.catalogue.documentsVi")}</Label>
                            <Textarea
                              maxLength={DOCUMENTS_LIMIT}
                              disabled={saving}
                              value={documents}
                              onChange={(event) => setDocuments(event.target.value)}
                            />
                          </FieldScope>
                          <FieldScope className="space-y-1">
                            <Label>{t("legalTemplates.catalogue.days")}</Label>
                            <Input
                              type="number"
                              min={1}
                              max={MAX_PROCESSING_DAYS}
                              step={1}
                              disabled={saving}
                              value={days}
                              onChange={(event) => setDays(event.target.value)}
                            />
                            <p className="text-sm text-muted-foreground">
                              {t("legalTemplates.catalogue.daysHint")}
                            </p>
                          </FieldScope>
                          {error ? (
                            <p role="alert" className="text-sm text-destructive">
                              {error}
                            </p>
                          ) : null}
                        </div>
                        <DialogFooter className="shrink-0">
                          <Button
                            type="button"
                            variant="outline"
                            disabled={saving}
                            onClick={() => setEditing(null)}
                          >
                            {t("common.cancel")}
                          </Button>
                          <Button type="submit" disabled={saving}>
                            {t("legalTemplates.catalogue.save")}
                          </Button>
                        </DialogFooter>
                      </form>
                    </DialogContent>
                  ) : null}
                </Dialog>
              ) : null}
            </li>
          ))}
        </ul>
      )}
    </details>
  );
}
