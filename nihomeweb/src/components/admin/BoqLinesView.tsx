import { BoqUsageIndicator } from "@/components/admin/BoqUsageIndicator";
import { useState, type ReactNode } from "react";
import { Search } from "lucide-react";
import { BoqLineDetailView } from "@/components/admin/BoqLineDetailView";
import { BoqSheetTable, PriceMissing } from "@/components/admin/BoqSheetTable";
import type { RegisterColumn } from "@/components/admin/RegisterTable";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { formatMoney, numberFormatter } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { matchesAllTerms } from "@/lib/searchMatch";
import { cn } from "@/lib/utils";
import type { ProjectBoqLineResponse } from "@/services/adminApi";

interface Props {
  lines: ProjectBoqLineResponse[];
  sheetOrder?: string[];
  currency: string;
  title?: ReactNode;
  revisionTotal?: number;
  renderForecast?: (line: ProjectBoqLineResponse) => ReactNode;
}

// The lines of one BOQ revision, with a search box over the open sheet. Used by the BOQ detail page,
// the project page and the work package preview.
export function BoqLinesView({
  lines,
  sheetOrder = [],
  currency,
  title,
  revisionTotal,
  renderForecast,
}: Props) {
  const { t } = useI18n();
  const [search, setSearch] = useState("");
  const money = (value: number) => formatMoney(value, currency);

  const percentFormat = numberFormatter({ style: "percent", maximumFractionDigits: 1 });
  const budgetShare = (line: ProjectBoqLineResponse) => {
    if (!revisionTotal || revisionTotal <= 0 || line.priceMissing) return null;
    const share = line.amount / revisionTotal;
    return (
      <span
        data-testid="boq-budget-share"
        className="mt-1 flex items-center justify-end gap-2 text-xs font-normal tabular-nums text-muted-foreground"
      >
        {share >= 0 && share <= 1 && (
          <span aria-hidden className="h-1.5 w-16 overflow-hidden rounded-full bg-muted">
            <span
              className="block h-full rounded-full bg-info"
              style={{ width: share * 100 + "%" }}
            />
          </span>
        )}
        <span className="sr-only">{t("procurement.field.total")} </span>
        {percentFormat.format(share)}
      </span>
    );
  };

  const columns: RegisterColumn<ProjectBoqLineResponse>[] = [
    {
      header: t("procurement.field.itemCode"),
      cellClassName: "md:whitespace-nowrap",
      cell: (line) => (
        <span className="rounded-md border border-info/25 bg-info-soft px-2 py-1 font-mono text-xs font-medium text-info-strong">
          {line.itemCode}
        </span>
      ),
    },
    {
      header: t("procurement.field.description"),
      cellClassName: "col-span-2",
      cell: (line) => (
        <>
          {line.description}
          <BoqUsageIndicator level={line.boqUsageLevel} />
          {renderForecast?.(line)}
          <BoqLineDetailView detail={line.detail} currency={currency} />
        </>
      ),
    },
    {
      header: t("procurement.field.quantity"),
      className: "text-right",
      cellClassName: "font-mono tabular-nums md:whitespace-nowrap md:text-right",
      cell: (line) => `${groupNumber(line.approvedQuantity)} ${line.unit}`,
    },
    {
      header: t("procurement.field.budgetPrice"),
      className: "text-right",
      cellClassName: "font-mono tabular-nums md:whitespace-nowrap md:text-right",
      cell: (line) => (line.priceMissing ? <PriceMissing /> : money(line.budgetUnitPrice)),
    },
    {
      header: t("procurement.field.total"),
      className: "text-right",
      cellClassName: "font-mono font-semibold tabular-nums md:whitespace-nowrap md:text-right",
      cell: (line) => (
        <>
          {line.priceMissing ? "—" : money(line.amount)}
          {budgetShare(line)}
        </>
      ),
    },
  ];
  // Five columns of BOQ figures need the tighter padding to fit between md and xl.
  const compact = columns.map((column) => ({
    ...column,
    className: cn("max-xl:px-2", column.className),
    cellClassName: cn("md:max-xl:px-2", column.cellClassName),
  }));
  const matches = search.trim()
    ? (line: ProjectBoqLineResponse) =>
        matchesAllTerms(`${line.itemCode} ${line.description}`, search)
    : undefined;

  const heading = title && (
    <div className="flex flex-wrap items-center gap-2">
      {title}
      <span className="text-sm tabular-nums text-muted-foreground">
        <span className="sr-only">{t("procurement.field.lines")}</span>({groupNumber(lines.length)})
      </span>
    </div>
  );
  if (lines.length === 0)
    return (
      <div className={title ? "space-y-3 p-4" : undefined}>
        {heading}
        <p className="text-sm text-muted-foreground">{t("boqWorkbook.noLines")}</p>
      </div>
    );
  return (
    <div className={title ? undefined : "space-y-3"}>
      <div className={title ? "flex flex-wrap items-center justify-between gap-3 p-4" : undefined}>
        {heading}
        <div className="relative w-full sm:max-w-sm">
          <Search
            className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
            aria-hidden="true"
          />
          <Input
            type="search"
            value={search}
            onChange={(event) => setSearch(event.target.value)}
            placeholder={
              title
                ? [t("procurement.field.itemCode"), t("procurement.field.description")].join(" · ")
                : t("common.search")
            }
            aria-label={t("common.search")}
            className="pl-9 pointer-coarse:h-11"
            data-testid="boq-line-search"
          />
        </div>
      </div>
      <div
        className={
          title ? "border-t" : "overflow-hidden rounded-xl border border-border/80 bg-card"
        }
      >
        <BoqSheetTable
          label={t("procurement.field.lines")}
          lines={lines}
          sheetOrder={sheetOrder}
          columns={compact}
          formatTotal={money}
          matches={matches}
          rowTestId={(line) => `boq-line-card-${line.id}`}
          scrollClassName="md:max-h-[70vh] md:overflow-y-auto"
        />
      </div>
    </div>
  );
}
