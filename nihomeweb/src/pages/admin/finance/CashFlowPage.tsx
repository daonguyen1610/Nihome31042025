import { useCallback, useEffect, useState, type FormEvent } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ArrowLeft, Download, FileSpreadsheet, HandCoins, Wallet } from "lucide-react";
import { ListSkeleton, PageEmpty, PageError } from "@/components/PageState";
import AdminLayout from "@/components/layout/AdminLayout";
import { FinanceTabs } from "@/components/admin/finance/FinanceTabs";
import { PageHeader } from "@/components/admin/ListLayout";
import { Badge } from "@/components/ui/badge";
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
import { MoneyInput } from "@/components/ui/money-input";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { Textarea } from "@/components/ui/textarea";
import { useToast } from "@/hooks/use-toast";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { saveBlob } from "@/lib/boqWorkbook";
import { formatDate, formatMonthName, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import {
  adminApi,
  type CashFlowProject,
  type CashFlowReport,
  type CashFlowTotals,
  type CashFlowTransaction,
} from "@/services/adminApi";
import { AccountingExportDialog } from "./AccountingExportDialog";
import { vnd } from "./cashFlowFormat";

const ALL_MONTHS = 0;
const FIGURES = ["opening", "in", "out", "closing"] as const;
const YEARS_SHOWN = 6;

const monthOf = (isoDate: string) => Number(isoDate.slice(5, 7));

/** Month, year and project live in the URL, so a link or the back button returns to the same view. */
const CashFlowPage = () => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const [params, setParams] = useSearchParams();
  const currentYear = Number(todayIsoDate().slice(0, 4));
  const year = Number(params.get("year")) || currentYear;
  const projectId = Number(params.get("project")) || null;

  const [projects, setProjects] = useState<CashFlowProject[]>([]);
  const [report, setReport] = useState<CashFlowReport | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [exportDialog, setExportDialog] = useState(false);

  const load = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      if (projectId) setReport((await adminApi.getCashFlow(projectId, year)).data);
      else setProjects((await adminApi.listCashFlow(year)).data);
    } catch (err) {
      setError(uiError(err));
    } finally {
      setLoading(false);
    }
  }, [projectId, year, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const show = (next: { year?: number; project?: number | null }) => {
    const project = next.project === undefined ? projectId : next.project;
    setParams({
      year: String(next.year ?? year),
      ...(project ? { project: String(project) } : {}),
    });
  };

  const yearSelect = (
    <Select value={String(year)} onValueChange={(value) => show({ year: Number(value) })}>
      <SelectTrigger className="w-32" aria-label={t("cashFlow.field.year")}>
        <SelectValue />
      </SelectTrigger>
      <SelectContent>
        {Array.from({ length: YEARS_SHOWN }, (_, index) => currentYear - index).map((value) => (
          <SelectItem key={value} value={String(value)}>
            {t("cashFlow.yearLabel", { year: String(value) })}
          </SelectItem>
        ))}
      </SelectContent>
    </Select>
  );

  return (
    <AdminLayout>
      <div className="space-y-5">
        <PageHeader
          title={t("cashFlow.title")}
          description={t("cashFlow.subtitle")}
          actions={
            <div className="flex flex-wrap items-center gap-2">
              {yearSelect}
              <Button variant="outline" onClick={() => setExportDialog(true)}>
                <FileSpreadsheet className="mr-2 h-4 w-4" />
                {t("cashFlow.accounting.open")}
              </Button>
              {has(ADMIN_PERMS.financePaymentsManage) && (
                <Button asChild variant="outline">
                  <Link to="/admin/finance/contracts">
                    <HandCoins className="mr-2 h-4 w-4" />
                    {t("cashFlow.action.recordReceipt")}
                  </Link>
                </Button>
              )}
            </div>
          }
        />
        <FinanceTabs section="cash" />
        <p className="text-sm text-muted-foreground">{t("cashFlow.basis")}</p>

        {error ? (
          <PageError message={error} onRetry={() => void load()} />
        ) : loading ? (
          <ListSkeleton rows={5} />
        ) : projectId && report ? (
          <ProjectCashFlow
            key={`${report.project.projectId}-${report.year}`}
            report={report}
            onBack={() => show({ project: null })}
            reload={() => void load()}
          />
        ) : projects.length === 0 ? (
          <PageEmpty message={t("cashFlow.empty")} />
        ) : (
          <div className="overflow-hidden rounded-xl border bg-card">
            <FiguresHeader
              label={t("register.column.project")}
              columns="xl:grid-cols-[minmax(0,1fr)_minmax(0,2fr)]"
            />
            <ul className="divide-y">
              {projects.map((project) => (
                <li key={project.projectId}>
                  <button
                    type="button"
                    data-testid={`cash-flow-project-${project.projectCode}`}
                    className="grid w-full gap-3 px-4 py-3 text-left hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring xl:grid-cols-[minmax(0,1fr)_minmax(0,2fr)] xl:items-start"
                    onClick={() => show({ project: project.projectId })}
                  >
                    <span className="min-w-0">
                      <span className="block break-words font-semibold">{project.projectName}</span>
                      <span className="block text-sm text-muted-foreground">
                        {project.projectCode}
                      </span>
                    </span>
                    <Totals totals={project.totals} />
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}
        {exportDialog && <AccountingExportDialog onClose={() => setExportDialog(false)} />}
      </div>
    </AdminLayout>
  );
};

/** Names the four figure columns once on a wide screen; narrower rows label each figure. */
const FiguresHeader = ({ label, columns }: { label: string; columns: string }) => {
  const { t } = useI18n();
  return (
    <div
      aria-hidden
      className={`hidden gap-3 border-b bg-workspace px-4 py-2.5 text-xs font-medium text-muted-foreground xl:grid ${columns}`}
    >
      <span>{label}</span>
      <span className="grid grid-cols-4 gap-x-4 text-right">
        {FIGURES.map((key) => (
          <span key={key}>{t(`cashFlow.column.${key}`)}</span>
        ))}
      </span>
    </div>
  );
};

const Totals = ({ totals }: { totals: CashFlowTotals }) => {
  const { t } = useI18n();
  return (
    <span className="block xl:text-right">
      <span className="grid grid-cols-2 gap-x-4 gap-y-2 sm:grid-cols-4">
        {FIGURES.map((key) => (
          <span key={key} className="block min-w-0">
            <span className="block text-xs text-muted-foreground xl:sr-only">
              {t(`cashFlow.column.${key}`)}
            </span>
            <span className="block break-words font-medium tabular-nums">{vnd(totals[key])}</span>
          </span>
        ))}
      </span>
      {totals.unverifiedIn !== 0 && (
        <span className="mt-1 block text-xs text-warning-strong">
          {t("cashFlow.unverifiedIn", { amount: vnd(totals.unverifiedIn) })}
        </span>
      )}
      {!totals.hasTransactions && (
        <span className="mt-1 block text-xs text-muted-foreground">
          {t("cashFlow.noTransactions")}
        </span>
      )}
    </span>
  );
};

const ProjectCashFlow = ({
  report,
  onBack,
  reload,
}: {
  report: CashFlowReport;
  onBack: () => void;
  reload: () => void;
}) => {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const { has } = usePermissions();
  const [month, setMonth] = useState(ALL_MONTHS);
  const [exporting, setExporting] = useState(false);
  const [openingDialog, setOpeningDialog] = useState(false);
  const { project, year, openingBalance } = report;
  const documents = report.transactions.filter(
    (line) => month === ALL_MONTHS || monthOf(line.date) === month,
  );
  const monthLabel = (value: number) =>
    t("cashFlow.monthLabel", {
      month: String(value),
      year: String(year),
      name: formatMonthName(value, lang),
    });

  const download = async () => {
    setExporting(true);
    try {
      const { data } = await adminApi.exportCashFlow(project.projectId, year);
      saveBlob(data, `dong-tien-${project.projectCode}-${year}.xlsx`);
    } catch (err) {
      toast({ variant: "destructive", title: uiError(err) });
    } finally {
      setExporting(false);
    }
  };

  return (
    <div className="space-y-5">
      <div className="flex flex-col gap-3 sm:flex-row sm:items-center sm:justify-between">
        <div className="min-w-0">
          <Button variant="ghost" size="sm" className="-ml-3" onClick={onBack}>
            <ArrowLeft className="mr-2 h-4 w-4" />
            {t("cashFlow.action.back")}
          </Button>
          <h2 className="break-words text-lg font-semibold">{project.projectName}</h2>
          <p className="text-sm text-muted-foreground">
            {project.projectCode}
            {openingBalance
              ? ` · ${t("cashFlow.openingSince", {
                  date: formatDate(openingBalance.balanceDate, lang),
                  amount: vnd(openingBalance.amountVnd),
                })}`
              : ""}
          </p>
        </div>
        <div className="flex flex-wrap gap-2">
          {has(ADMIN_PERMS.financePaymentsManage) && (
            <Button variant="outline" onClick={() => setOpeningDialog(true)}>
              <Wallet className="mr-2 h-4 w-4" />
              {t("cashFlow.action.opening")}
            </Button>
          )}
          <Button onClick={() => void download()} disabled={exporting}>
            <Download className="mr-2 h-4 w-4" />
            {t("cashFlow.action.export")}
          </Button>
        </div>
      </div>

      <section
        aria-label={t("cashFlow.monthsTitle")}
        className="overflow-hidden rounded-xl border bg-card"
      >
        <FiguresHeader
          label={t("finance.field.month")}
          columns="xl:grid-cols-[10rem_minmax(0,1fr)]"
        />
        <ul className="divide-y">
          {report.months.map(({ month: value, totals }) => (
            <li key={value}>
              <button
                type="button"
                aria-pressed={month === value}
                className="grid w-full gap-2 p-3 text-left hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring aria-pressed:bg-muted xl:grid-cols-[10rem_minmax(0,1fr)] xl:items-start"
                onClick={() => setMonth(month === value ? ALL_MONTHS : value)}
              >
                <span className="font-medium">
                  {monthLabel(value)}
                  {totals.opening == null && (
                    <span className="block text-xs font-normal text-muted-foreground">
                      {t("cashFlow.beforeOpening")}
                    </span>
                  )}
                </span>
                <Totals totals={totals} />
              </button>
            </li>
          ))}
        </ul>
      </section>

      <section className="space-y-3">
        <h3 className="font-semibold">
          {month === ALL_MONTHS
            ? t("cashFlow.documentsYear", { year: String(year) })
            : t("cashFlow.documentsMonth", { month: monthLabel(month) })}
        </h3>
        {documents.length === 0 ? (
          <PageEmpty message={t("cashFlow.noTransactions")} />
        ) : (
          <ul className="divide-y rounded-xl border bg-card">
            {documents.map((line, index) => (
              <DocumentLine
                key={`${line.kind}-${line.sourceId}-${index}`}
                line={line}
                projectId={project.projectId}
              />
            ))}
          </ul>
        )}
      </section>

      {openingDialog && (
        <OpeningDialog
          report={report}
          onClose={() => setOpeningDialog(false)}
          onSaved={() => {
            setOpeningDialog(false);
            reload();
          }}
        />
      )}
    </div>
  );
};

const DocumentLine = ({ line, projectId }: { line: CashFlowTransaction; projectId: number }) => {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  const fine = line.kind.startsWith("ReceiptFine");
  const canOpen = fine
    ? has(ADMIN_PERMS.constructionHse)
    : line.kind.startsWith("Receipt") || has(ADMIN_PERMS.financePayments);
  const sourceLink = fine
    ? `/admin/construction/hse?projectId=${projectId}&violationId=${line.sourceId}`
    : line.kind.startsWith("Receipt")
      ? `/admin/contracts/${line.contractId}?tab=schedule`
      : `/admin/finance-control?tab=payments&request=${encodeURIComponent(line.sourceCode)}`;
  return (
    <li className="flex flex-col gap-1 p-3 sm:flex-row sm:items-start sm:justify-between">
      <div className="min-w-0">
        <p className="break-words font-medium">
          {t(`cashFlow.kind.${line.kind}`)} ·{" "}
          {canOpen ? (
            <Link className="text-primary underline-offset-2 hover:underline" to={sourceLink}>
              {line.sourceCode}
            </Link>
          ) : (
            line.sourceCode
          )}
        </p>
        <p className="break-words text-sm text-muted-foreground">
          {formatDate(line.date, lang)} · {line.counterparty} · {line.contractNumber}
        </p>
        <div className="mt-1 flex flex-wrap gap-1.5">
          {line.unverified && <Badge variant="outline">{t("cashFlow.unverified")}</Badge>}
          {!line.countedInBalance && <Badge variant="outline">{t("cashFlow.notCounted")}</Badge>}
        </div>
      </div>
      <div className="text-left sm:text-right">
        <p className="font-semibold tabular-nums">{vnd(line.amountVnd)}</p>
        {line.currency !== "VND" && (
          <p className="text-xs tabular-nums text-muted-foreground">
            {groupNumber(line.amount)} {line.currency} × {groupNumber(line.exchangeRateToVnd)}
          </p>
        )}
      </div>
    </li>
  );
};

const OpeningDialog = ({
  report,
  onClose,
  onSaved,
}: {
  report: CashFlowReport;
  onClose: () => void;
  onSaved: () => void;
}) => {
  const { t } = useI18n();
  const uiError = useUiError();
  const { toast } = useToast();
  const current = report.openingBalance;
  const [date, setDate] = useState(current?.balanceDate ?? `${todayIsoDate().slice(0, 7)}-01`);
  const [amount, setAmount] = useState(current?.amountVnd ?? 0);
  const [note, setNote] = useState(current?.note ?? "");
  const [error, setError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const save = async (event: FormEvent) => {
    event.preventDefault();
    if (!date.endsWith("-01")) return setError(t("cashFlow.validation.firstDay"));
    if (!note.trim()) return setError(t("cashFlow.validation.note"));
    setSaving(true);
    setError(null);
    try {
      await adminApi.saveCashOpening(report.project.projectId, {
        balanceDate: date,
        amountVnd: amount,
        note: note.trim(),
        rowVersion: current?.rowVersion,
      });
      toast({ title: t("cashFlow.success.opening") });
      onSaved();
    } catch (err) {
      setError(uiError(err));
      setSaving(false);
    }
  };

  return (
    <Dialog open onOpenChange={(open) => !open && !saving && onClose()}>
      <DialogContent>
        <DialogHeader>
          <DialogTitle>{t("cashFlow.action.opening")}</DialogTitle>
          <DialogDescription>{t("cashFlow.openingHelp")}</DialogDescription>
        </DialogHeader>
        <form className="space-y-4" onSubmit={(event) => void save(event)}>
          <div className="space-y-1.5">
            <Label htmlFor="cash-opening-date">{t("cashFlow.field.balanceDate")} *</Label>
            <Input
              id="cash-opening-date"
              type="date"
              required
              max={todayIsoDate()}
              value={date}
              onChange={(event) => setDate(event.target.value)}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="cash-opening-amount">{t("cashFlow.field.balanceAmount")} *</Label>
            <MoneyInput
              id="cash-opening-amount"
              allowNegative
              showZero
              value={amount}
              onChange={setAmount}
            />
          </div>
          <div className="space-y-1.5">
            <Label htmlFor="cash-opening-note">{t("cashFlow.field.note")} *</Label>
            <Textarea
              id="cash-opening-note"
              required
              maxLength={500}
              value={note}
              onChange={(event) => setNote(event.target.value)}
            />
          </div>
          {error && (
            <p className="text-sm text-destructive" role="alert">
              {error}
            </p>
          )}
          <DialogFooter>
            <Button type="button" variant="outline" onClick={onClose} disabled={saving}>
              {t("common.cancel")}
            </Button>
            <Button type="submit" disabled={saving}>
              {saving ? t("common.saving") : t("cashFlow.action.saveOpening")}
            </Button>
          </DialogFooter>
        </form>
      </DialogContent>
    </Dialog>
  );
};

export default CashFlowPage;
