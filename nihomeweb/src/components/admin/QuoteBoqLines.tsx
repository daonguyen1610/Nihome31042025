import { useState } from "react";
import { ChevronDown, ChevronUp } from "lucide-react";
import { BoqSheetTable, PriceMissing } from "@/components/admin/BoqSheetTable";
import type { RegisterColumn } from "@/components/admin/RegisterTable";
import { Button } from "@/components/ui/button";
import { hasSheetTabs, isUnpriced } from "@/lib/boqSheets";
import { formatMoney } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";

const BOQ_PREVIEW_ROWS = 8;

// The quote page sends decimals as strings, the project page as numbers.
interface QuoteLine {
  id: number;
  itemCode?: string | null;
  name: string;
  unit: string;
  quantity: string | number;
  unitPrice: string | number;
  amount: string | number;
  sheetName?: string | null;
  priceMissing?: boolean;
}

// Lines are copied from the approved project BOQ and are read-only on the quote. Two or more Excel
// sheets get one tab each. `items` is null while a newly applied BOQ revision waits to be saved.
export function QuoteBoqLines({
  items,
  currency,
}: {
  items: QuoteLine[] | null;
  currency: string;
}) {
  const { t } = useI18n();
  const [expanded, setExpanded] = useState(false);
  // Display-only row ids: lines in an old version snapshot can share an id.
  const lines =
    items?.map((item, index) => ({ ...item, id: index, amount: Number(item.amount) })) ?? [];
  const total = lines.reduce((sum, row) => sum + row.amount, 0);
  const tabbed = hasSheetTabs(lines);
  // A sheet tab already shortens the list, so only an untabbed long list is cut to a preview.
  const collapsible = !tabbed && lines.length > BOQ_PREVIEW_ROWS;
  const rows = collapsible && !expanded ? lines.slice(0, BOQ_PREVIEW_ROWS) : lines;
  const money = (value: string | number) => formatMoney(value, currency);
  const columns: RegisterColumn<(typeof lines)[number]>[] = [
    {
      header: t("quotes.boq.name"),
      cell: (row) => (
        <>
          <div>{row.name}</div>
          {row.itemCode && <div className="text-xs text-muted-foreground">{row.itemCode}</div>}
        </>
      ),
    },
    {
      header: t("quotes.boq.qty"),
      className: "text-right",
      cellClassName: "font-mono tabular-nums md:whitespace-nowrap md:text-right",
      cell: (row) => `${groupNumber(row.quantity)} ${row.unit}`,
    },
    {
      header: `${t("quotes.boq.unitPrice")} (${currency})`,
      className: "text-right",
      cellClassName: "font-mono tabular-nums md:whitespace-nowrap md:text-right",
      cell: (row) => (row.priceMissing ? <PriceMissing /> : money(row.unitPrice)),
    },
    {
      header: t("quotes.boq.amount"),
      className: "text-right",
      cellClassName: "font-mono font-medium tabular-nums md:whitespace-nowrap md:text-right",
      cell: (row) => (row.priceMissing ? "—" : money(row.amount)),
    },
  ];

  return (
    <div className="rounded-lg border bg-card" data-testid="quote-boq-lines">
      <div className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-1 border-b px-4 py-3">
        <h3 className="text-sm font-medium">{t("quotes.boq.title")}</h3>
        {lines.length > 0 && (
          <span className="text-xs text-muted-foreground">
            {t("quotes.boq.summary", {
              count: lines.length,
              total: isUnpriced(lines) ? "—" : money(total),
            })}
          </span>
        )}
      </div>
      {items === null ? (
        <p className="p-4 text-sm text-muted-foreground">{t("quotes.projectBoq.pendingSave")}</p>
      ) : lines.length === 0 ? (
        <p className="p-4 text-center text-sm text-muted-foreground">
          {t("quotes.projectBoq.noLines")}
        </p>
      ) : (
        <>
          <BoqSheetTable
            label={t("quotes.boq.title")}
            lines={rows}
            columns={columns}
            formatTotal={money}
            scrollClassName={
              // On a phone an open sheet scrolls with the page, as on the BOQ pages.
              tabbed
                ? "md:max-h-[32rem] md:overflow-y-auto"
                : expanded
                  ? "max-h-[32rem] overflow-y-auto"
                  : undefined
            }
          />

          {collapsible && (
            <div className="flex flex-wrap items-center justify-between gap-2 border-t px-4 py-2">
              <span className="text-xs text-muted-foreground">
                {t("quotes.boq.showing", { shown: rows.length, count: lines.length })}
              </span>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-expanded={expanded}
                onClick={() => setExpanded((open) => !open)}
              >
                {expanded ? (
                  <ChevronUp className="mr-1.5 h-4 w-4" />
                ) : (
                  <ChevronDown className="mr-1.5 h-4 w-4" />
                )}
                {expanded
                  ? t("quotes.boq.collapse")
                  : t("quotes.boq.showAll", { count: lines.length })}
              </Button>
            </div>
          )}
        </>
      )}
    </div>
  );
}
