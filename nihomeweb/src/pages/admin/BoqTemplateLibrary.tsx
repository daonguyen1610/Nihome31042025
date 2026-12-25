import { useUiError } from "@/hooks/useUiError";
import { useCallback, useEffect, useState } from "react";
import {
  ChevronDown,
  ChevronRight,
  Download,
  FileSpreadsheet,
  FolderOpen,
  Loader2,
} from "lucide-react";
import AdminLayout from "@/components/layout/AdminLayout";
import { MaterialRatesNav } from "@/components/admin/MaterialRatesNav";
import { PageError, PageLoading } from "@/components/PageState";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { useToast } from "@/hooks/use-toast";
import { saveBlob } from "@/lib/boqWorkbook";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import {
  adminApi,
  type BoqLibrarySheetOutline,
  type BoqLibraryTemplate,
} from "@/services/adminApi";
import { PageHeader } from "@/components/admin/ListLayout";
import { groupNumber } from "@/lib/numberFormat";

type Selection = { code: string; sheet?: string };

// Read-only library of the customer-format BOQ forms: one folder per form, one child per sheet.
// Procurement downloads a form here and uploads the filled file in the input-price work package.
const BoqTemplateLibrary = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const [templates, setTemplates] = useState<BoqLibraryTemplate[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [expanded, setExpanded] = useState<Set<string>>(new Set());
  const [selection, setSelection] = useState<Selection | null>(null);
  const [outline, setOutline] = useState<BoqLibrarySheetOutline | null>(null);
  const [outlineError, setOutlineError] = useState<string | null>(null);
  const [downloading, setDownloading] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      const { data } = await adminApi.listBoqLibrary();
      setTemplates(data);
      if (data[0]) {
        setExpanded(new Set([data[0].code]));
        setSelection({ code: data[0].code });
      }
    } catch (reason) {
      setError(uiError(reason));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(() => {
    setOutline(null);
    setOutlineError(null);
    if (!selection?.sheet) return;
    let active = true;
    adminApi
      .getBoqLibrarySheet(selection.code, selection.sheet)
      .then(({ data }) => active && setOutline(data))
      .catch((reason) => active && setOutlineError(uiError(reason)));
    return () => {
      active = false;
    };
  }, [selection]);

  const toggle = (code: string) =>
    setExpanded((current) => {
      const next = new Set(current);
      if (next.has(code)) next.delete(code);
      else next.add(code);
      return next;
    });

  const download = async (template: BoqLibraryTemplate) => {
    setDownloading(true);
    try {
      const { data } = await adminApi.downloadBoqLibraryFile(template.code);
      saveBlob(data, template.file);
    } catch (reason) {
      toast({ variant: "destructive", title: uiError(reason) });
    } finally {
      setDownloading(false);
    }
  };

  const selected = templates?.find((template) => template.code === selection?.code);

  return (
    <AdminLayout>
      <div className="space-y-4" data-testid="boq-library">
        <PageHeader title={t("boqLibrary.title")} description={t("boqLibrary.subtitle")} />
        <MaterialRatesNav active="boq" />
        <ol className="erp-surface grid gap-3 rounded-xl border border-t-[3px] border-t-warning/50 bg-card p-4 text-sm sm:grid-cols-3">
          {["download", "fill", "upload"].map((step, index) => (
            <li key={step} className="flex items-start gap-2.5">
              <span className="flex h-6 w-6 shrink-0 items-center justify-center rounded-full bg-warning font-mono text-xs font-semibold text-white shadow-xs">
                {groupNumber(index + 1)}
              </span>
              <span className="leading-snug text-foreground">{t(`boqLibrary.step.${step}`)}</span>
            </li>
          ))}
        </ol>

        {error ? (
          <PageError message={error} onRetry={() => void load()} />
        ) : !templates ? (
          <PageLoading />
        ) : (
          <div className="grid gap-4 lg:grid-cols-[minmax(260px,340px)_minmax(0,1fr)]">
            <nav
              className="erp-surface self-start rounded-xl border bg-card p-2.5"
              aria-label={t("boqLibrary.tree")}
              data-testid="boq-library-tree"
            >
              <ul role="tree" className="space-y-1">
                {templates.map((template) => {
                  const open = expanded.has(template.code);
                  return (
                    <li key={template.code} role="treeitem" aria-expanded={open}>
                      <div
                        className={cn(
                          "flex items-center gap-1 rounded-lg transition-colors hover:bg-info-soft",
                          selection?.code === template.code &&
                            !selection.sheet &&
                            "bg-warning-soft text-warning-strong ring-1 ring-warning/30",
                        )}
                      >
                        <button
                          type="button"
                          className="rounded-md p-1.5 text-muted-foreground transition-colors hover:bg-muted"
                          aria-label={t(open ? "boqLibrary.collapse" : "boqLibrary.expand")}
                          onClick={() => toggle(template.code)}
                        >
                          {open ? (
                            <ChevronDown className="h-4 w-4" />
                          ) : (
                            <ChevronRight className="h-4 w-4" />
                          )}
                        </button>
                        <button
                          type="button"
                          className="flex min-w-0 flex-1 items-center gap-2 py-2 pr-2 text-left text-sm font-semibold"
                          data-testid={`boq-library-template-${template.code}`}
                          onClick={() => {
                            setSelection({ code: template.code });
                            setExpanded((current) => new Set(current).add(template.code));
                          }}
                        >
                          <FolderOpen className="h-4 w-4 shrink-0 text-warning-strong" />
                          <span className="min-w-0 break-words">
                            {t(template.nameKey)}
                            {template.descriptionKey && (
                              <span className="block text-xs font-normal text-muted-foreground">
                                {t(template.descriptionKey)}
                              </span>
                            )}
                          </span>
                        </button>
                      </div>
                      {open && (
                        <ul
                          role="group"
                          className="ml-6 mt-1 space-y-0.5 border-l border-border/80 pl-2.5"
                        >
                          {template.sheets.map((sheet) => (
                            <li key={sheet.name} role="treeitem">
                              <button
                                type="button"
                                className={cn(
                                  "flex w-full items-center gap-2 rounded-lg px-2 py-1.5 text-left text-sm transition-colors hover:bg-info-soft",
                                  selection?.code === template.code &&
                                    selection.sheet === sheet.name &&
                                    "bg-warning-soft font-semibold text-warning-strong ring-1 ring-warning/30",
                                )}
                                data-testid={`boq-library-sheet-${template.code}-${sheet.name}`}
                                onClick={() =>
                                  setSelection({ code: template.code, sheet: sheet.name })
                                }
                              >
                                <FileSpreadsheet className="h-4 w-4 shrink-0 text-success-strong" />
                                <span className="min-w-0 flex-1 break-words">{sheet.name}</span>
                                <span className="shrink-0 font-mono text-[11px] tabular-nums text-muted-foreground">
                                  {sheet.isData
                                    ? t("boqLibrary.itemCount", { count: sheet.itemCount })
                                    : t("boqLibrary.summarySheet")}
                                </span>
                              </button>
                            </li>
                          ))}
                        </ul>
                      )}
                    </li>
                  );
                })}
              </ul>
              {templates.length === 0 && (
                <p className="p-3 text-sm text-muted-foreground">{t("boqLibrary.empty")}</p>
              )}
            </nav>

            {selected && (
              <section className="erp-surface min-w-0 space-y-4 rounded-xl border bg-card p-5">
                <div className="flex flex-wrap items-start justify-between gap-3">
                  <div className="min-w-0">
                    <span className="inline-flex items-center rounded-md border border-success/30 bg-success-soft px-2 py-0.5 font-mono text-[11px] font-medium text-success-strong">
                      {selection?.sheet
                        ? `${t(selected.nameKey)} / ${selection.sheet}`
                        : selected.file}
                    </span>
                    <h2 className="mt-1.5 break-words text-base font-semibold tracking-tight text-foreground">
                      {selection?.sheet ?? t(selected.nameKey)}
                    </h2>
                  </div>
                  <Button
                    onClick={() => void download(selected)}
                    disabled={downloading}
                    data-testid="boq-library-download"
                  >
                    {downloading ? (
                      <Loader2 className="mr-2 h-4 w-4 animate-spin" />
                    ) : (
                      <Download className="mr-2 h-4 w-4" />
                    )}
                    {t("boqLibrary.download")}
                  </Button>
                </div>

                {!selection?.sheet ? (
                  <ul className="divide-y divide-border/70 overflow-hidden rounded-xl border text-sm">
                    {selected.sheets.map((sheet) => (
                      <li key={sheet.name}>
                        <button
                          type="button"
                          className="flex w-full items-center justify-between gap-3 px-4 py-3 text-left transition-colors hover:bg-info-soft"
                          onClick={() => setSelection({ code: selected.code, sheet: sheet.name })}
                        >
                          <span className="flex min-w-0 items-center gap-2.5">
                            <FileSpreadsheet className="h-4 w-4 shrink-0 text-success-strong" />
                            <span className="break-words font-semibold text-foreground">
                              {sheet.name}
                            </span>
                          </span>
                          <Badge
                            variant="outline"
                            className="rounded-md px-2 shrink-0 border-warning/30 bg-warning-soft font-mono text-xs text-warning-strong"
                          >
                            {sheet.isData
                              ? t("boqLibrary.itemCount", { count: sheet.itemCount })
                              : t("boqLibrary.summarySheet")}
                          </Badge>
                        </button>
                      </li>
                    ))}
                  </ul>
                ) : outlineError ? (
                  <p role="alert" className="text-sm text-destructive">
                    {outlineError}
                  </p>
                ) : !outline ? (
                  <PageLoading />
                ) : !outline.isData ? (
                  <p className="rounded-lg border border-border/60 bg-workspace/50 p-3.5 text-sm text-muted-foreground">
                    {t("boqLibrary.summaryHint")}
                  </p>
                ) : (
                  <div className="space-y-2">
                    <p className="text-xs text-muted-foreground">{t("boqLibrary.outlineHint")}</p>
                    <ol
                      className="divide-y divide-border/70 overflow-hidden rounded-xl border text-sm"
                      data-testid="boq-library-outline"
                    >
                      {outline.rows.map((row) => (
                        <li
                          key={row.row}
                          className={cn(
                            "grid grid-cols-[3rem_minmax(0,1fr)_auto] gap-2 px-3.5 py-2 transition-colors hover:bg-info-soft",
                            row.kind === "group" && "bg-workspace/90 font-semibold text-foreground",
                            row.kind === "subtotal" && "italic text-muted-foreground",
                            row.kind === "total" && "bg-info-soft font-semibold text-info-strong",
                          )}
                        >
                          <span className="font-mono text-xs tabular-nums text-muted-foreground">
                            {row.stt}
                          </span>
                          <span className="break-words">{row.description}</span>
                          <span className="font-mono text-xs text-muted-foreground">
                            {row.unit}
                          </span>
                        </li>
                      ))}
                    </ol>
                  </div>
                )}
              </section>
            )}
          </div>
        )}
      </div>
    </AdminLayout>
  );
};

export default BoqTemplateLibrary;
