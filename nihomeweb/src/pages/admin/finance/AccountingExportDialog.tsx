import { useState } from "react";
import { ArrowDown, ArrowUp, Download, Plus, Trash2 } from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Input } from "@/components/ui/input";
import { Label } from "@/components/ui/label";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { extractDownloadError } from "@/lib/apiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { adminApi, type AccountingColumn, type AccountingLayout } from "@/services/adminApi";

const SHEETS = ["receipt", "payment"] as const;
type Sheet = (typeof SHEETS)[number];

/** Must match the fields AccountingExport knows on the server. */
const FIELDS = [
  "Date",
  "VoucherNumber",
  "Kind",
  "Counterparty",
  "TaxCode",
  "ContractNumber",
  "InvoiceNumber",
  "ProjectCode",
  "ProjectName",
  "Description",
  "Amount",
  "Currency",
  "ExchangeRate",
  "AmountVnd",
  "Blank",
];
const MAX_COLUMNS = 40;

/** Receipt and payment vouchers of a date range, in the columns ADMIN set (FR-062). */
export const AccountingExportDialog = ({ onClose }: { onClose: () => void }) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const today = todayIsoDate();
  const [from, setFrom] = useState(`${today.slice(0, 7)}-01`);
  const [to, setTo] = useState(today);
  const [busy, setBusy] = useState(false);
  const [layout, setLayout] = useState<AccountingLayout | null>(null);
  const [sheet, setSheet] = useState<Sheet>("receipt");
  // The file follows the saved columns, so unsaved edits must be saved first.
  const [dirty, setDirty] = useState(false);
  const rangeValid = !!from && from <= to && from.slice(0, 4) === to.slice(0, 4);

  const run = async (action: () => Promise<void>) => {
    setBusy(true);
    try {
      await action();
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setBusy(false);
    }
  };

  const download = () =>
    run(async () => {
      try {
        const { data } = await adminApi.exportVouchers(from, to);
        saveBlob(data, `phieu-thu-chi-${from}-${to}.xlsx`);
      } catch (err) {
        // The body of a failed download is a Blob, which uiError cannot read.
        toast({
          variant: "destructive",
          title: await extractDownloadError(err, t("common.error"), t),
        });
      }
    });

  const openColumns = () => run(async () => setLayout((await adminApi.getAccountingLayout()).data));

  const save = () =>
    run(async () => {
      if (!layout) return;
      setLayout((await adminApi.saveAccountingLayout(layout)).data);
      setDirty(false);
      toast({ title: t("cashFlow.accounting.saved") });
    });

  const columns = layout?.[sheet] ?? [];
  const change = (next: AccountingColumn[]) => {
    if (!layout) return;
    setLayout({ ...layout, [sheet]: next });
    setDirty(true);
  };
  const update = (index: number, patch: Partial<AccountingColumn>) =>
    change(columns.map((column, i) => (i === index ? { ...column, ...patch } : column)));
  const move = (index: number, step: number) => {
    const next = [...columns];
    [next[index], next[index + step]] = [next[index + step], next[index]];
    change(next);
  };

  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[90vh] overflow-y-auto sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle>{t("cashFlow.accounting.open")}</DialogTitle>
          <DialogDescription>{t("cashFlow.accounting.hint")}</DialogDescription>
        </DialogHeader>

        <div className="grid gap-3 sm:grid-cols-2">
          <div className="space-y-1.5">
            <Label htmlFor="voucher-from">{t("cashFlow.accounting.from")}</Label>
            <Input
              id="voucher-from"
              type="date"
              value={from}
              onChange={(event) => setFrom(event.target.value)}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="voucher-to">{t("cashFlow.accounting.to")}</Label>
            <Input
              id="voucher-to"
              type="date"
              value={to}
              onChange={(event) => setTo(event.target.value)}
            />
          </div>
        </div>
        {!rangeValid && (
          <p role="alert" className="text-sm text-destructive">
            {t("cashFlow.accounting.invalidRange")}
          </p>
        )}

        {layout && (
          <section className="space-y-3 border-t pt-4">
            <p className="text-sm text-muted-foreground">{t("cashFlow.accounting.columnsHint")}</p>
            <div className="flex gap-2">
              {SHEETS.map((value) => (
                <Button
                  key={value}
                  type="button"
                  size="sm"
                  variant={sheet === value ? "secondary" : "ghost"}
                  aria-pressed={sheet === value}
                  onClick={() => setSheet(value)}
                >
                  {t(`cashFlow.accounting.${value}`)}
                </Button>
              ))}
            </div>
            <ol className="space-y-4 sm:space-y-2">
              {columns.map((column, index) => {
                const number = String(index + 1);
                return (
                  <li
                    key={index}
                    className="grid grid-cols-[minmax(0,1fr)_auto] gap-2 sm:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_auto]"
                  >
                    <Input
                      className="col-span-2 sm:col-span-1"
                      aria-label={t("cashFlow.accounting.columnName", { number })}
                      value={column.name}
                      maxLength={100}
                      onChange={(event) => update(index, { name: event.target.value })}
                    />
                    <Select
                      value={column.field}
                      onValueChange={(field) => update(index, { field })}
                    >
                      <SelectTrigger aria-label={t("cashFlow.accounting.columnField", { number })}>
                        <SelectValue />
                      </SelectTrigger>
                      <SelectContent>
                        {FIELDS.map((field) => (
                          <SelectItem key={field} value={field}>
                            {t(`cashFlow.accounting.field.${field}`)}
                          </SelectItem>
                        ))}
                      </SelectContent>
                    </Select>
                    <div className="flex justify-end">
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        disabled={index === 0}
                        aria-label={t("cashFlow.accounting.moveUp", { number })}
                        onClick={() => move(index, -1)}
                      >
                        <ArrowUp className="h-4 w-4" />
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        disabled={index === columns.length - 1}
                        aria-label={t("cashFlow.accounting.moveDown", { number })}
                        onClick={() => move(index, 1)}
                      >
                        <ArrowDown className="h-4 w-4" />
                      </Button>
                      <Button
                        type="button"
                        variant="ghost"
                        size="icon"
                        disabled={columns.length === 1}
                        aria-label={t("cashFlow.accounting.remove", { number })}
                        onClick={() => change(columns.filter((_, i) => i !== index))}
                      >
                        <Trash2 className="h-4 w-4" />
                      </Button>
                    </div>
                  </li>
                );
              })}
            </ol>
            <div className="flex flex-wrap justify-between gap-2">
              <Button
                type="button"
                variant="outline"
                size="sm"
                disabled={columns.length >= MAX_COLUMNS}
                onClick={() => change([...columns, { name: "", field: "Blank" }])}
              >
                <Plus className="mr-2 h-4 w-4" />
                {t("cashFlow.accounting.add")}
              </Button>
              <Button type="button" variant="outline" size="sm" disabled={busy} onClick={save}>
                {t("cashFlow.accounting.save")}
              </Button>
            </div>
          </section>
        )}

        {dirty && (
          <p className="text-sm text-muted-foreground">{t("cashFlow.accounting.unsaved")}</p>
        )}

        <DialogFooter className="gap-2 sm:justify-between">
          {has(ADMIN_PERMS.settingsManage) && !layout ? (
            <Button type="button" variant="ghost" disabled={busy} onClick={openColumns}>
              {t("cashFlow.accounting.columns")}
            </Button>
          ) : (
            <span />
          )}
          <Button type="button" disabled={busy || !rangeValid || dirty} onClick={download}>
            <Download className="mr-2 h-4 w-4" />
            {t("cashFlow.accounting.download")}
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
};
