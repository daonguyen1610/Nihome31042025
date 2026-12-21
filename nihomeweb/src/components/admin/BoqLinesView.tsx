import { BoqUsageIndicator } from "@/components/admin/BoqUsageIndicator";
import { useState } from "react";
import { Search } from "lucide-react";
import { BoqLineDetailView } from "@/components/admin/BoqLineDetailView";
import { BoqSheetTabs } from "@/components/admin/BoqSheetTabs";
import { Badge } from "@/components/ui/badge";
import { Input } from "@/components/ui/input";
import { groupBoqLinesBySheet, MIN_SHEET_TABS } from "@/lib/boqSheets";
import { formatMoney } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import { matchesAllTerms } from "@/lib/searchMatch";
import type { ProjectBoqLineResponse } from "@/services/adminApi";

// A line with no price is named in words, so it stands out without colour carrying the meaning.
function PriceMissing({ label }: { label: string }) {
  return <span className="text-xs font-medium text-warning-strong">{label}</span>;
}

interface Props {
  lines: ProjectBoqLineResponse[];
  sheetOrder?: string[];
  currency: string;
}

// The lines of one BOQ revision: one tab per Excel sheet when the lines come from two or more
// sheets, a search box over the visible tab, and a scroll frame so a long BOQ never stretches the
// page. Used by the BOQ detail page and the project page.
export function BoqLinesView({ lines, sheetOrder = [], currency }: Props) {
  const { t } = useI18n();
  const [search, setSearch] = useState("");
  const groups = groupBoqLinesBySheet(lines, sheetOrder);
  const money = (value: number) => formatMoney(value, currency);
  const missing = t("boqWorkbook.missingPrices");

  const renderLines = (tabLines: ProjectBoqLineResponse[]) => {
    const visible = search.trim()
      ? tabLines.filter((line) => matchesAllTerms(`${line.itemCode} ${line.description}`, search))
      : tabLines;
    if (visible.length === 0)
      return (
        <p className="px-4 py-10 text-center text-sm text-muted-foreground">
          {t("common.noResults")}
        </p>
      );
    return (
      <>
        <div className="grid gap-2 p-3 xl:hidden">
          {visible.map((line) => (
            <article
              className="rounded-lg border bg-card p-3"
              data-testid={`boq-line-card-${line.id}`}
              key={line.id}
            >
              <div className="flex items-start justify-between gap-3">
                <div className="min-w-0">
                  <h3 className="break-words text-sm font-semibold">{line.itemCode}</h3>
                  <p className="mt-0.5 break-words text-sm text-muted-foreground">
                    {line.description}
                    <BoqUsageIndicator level={line.boqUsageLevel} />
                  </p>
                </div>
                <Badge variant="outline" className="shrink-0">
                  {line.unit}
                </Badge>
              </div>
              <dl className="mt-3 grid grid-cols-2 gap-x-4 gap-y-2 text-sm">
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("procurement.field.quantity")}
                  </dt>
                  <dd className="tabular-nums">{groupNumber(line.approvedQuantity)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("procurement.field.budgetPrice")}
                  </dt>
                  <dd className="tabular-nums">
                    {line.priceMissing ? (
                      <PriceMissing label={missing} />
                    ) : (
                      money(line.budgetUnitPrice)
                    )}
                  </dd>
                </div>
                <div className="col-span-2 border-t pt-2">
                  <dt className="text-xs text-muted-foreground">{t("procurement.field.total")}</dt>
                  <dd className="font-medium tabular-nums">
                    {line.priceMissing ? "—" : money(line.amount)}
                  </dd>
                </div>
              </dl>
              <BoqLineDetailView detail={line.detail} currency={currency} />
            </article>
          ))}
        </div>
        <div className="hidden max-h-[70vh] overflow-auto xl:block">
          <table className="w-full min-w-[760px] text-sm">
            <thead className="sticky top-0 z-10 bg-card">
              <tr className="border-b text-left text-xs text-muted-foreground">
                <th className="px-4 py-3 font-medium">{t("procurement.field.itemCode")}</th>
                <th className="px-3 py-3 font-medium">{t("procurement.field.description")}</th>
                <th className="px-3 py-3 font-medium">{t("procurement.field.unit")}</th>
                <th className="px-3 py-3 text-right font-medium">
                  {t("procurement.field.quantity")}
                </th>
                <th className="px-3 py-3 text-right font-medium">
                  {t("procurement.field.budgetPrice")}
                </th>
                <th className="px-4 py-3 text-right font-medium">{t("procurement.field.total")}</th>
              </tr>
            </thead>
            <tbody>
              {visible.map((line) => (
                <tr
                  key={line.id}
                  className="border-b transition-colors last:border-0 hover:bg-muted/40"
                >
                  <td className="whitespace-nowrap px-4 py-2.5 font-medium">{line.itemCode}</td>
                  <td className="px-3 py-2.5">
                    {line.description}
                    <BoqUsageIndicator level={line.boqUsageLevel} />
                    <BoqLineDetailView detail={line.detail} currency={currency} />
                  </td>
                  <td className="px-3 py-2.5 text-muted-foreground">{line.unit}</td>
                  <td className="px-3 py-2.5 text-right tabular-nums">
                    {groupNumber(line.approvedQuantity)}
                  </td>
                  <td className="px-3 py-2.5 text-right tabular-nums">
                    {line.priceMissing ? (
                      <PriceMissing label={missing} />
                    ) : (
                      money(line.budgetUnitPrice)
                    )}
                  </td>
                  <td className="px-4 py-2.5 text-right font-medium tabular-nums">
                    {line.priceMissing ? "—" : money(line.amount)}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </>
    );
  };

  if (lines.length === 0)
    return <p className="text-sm text-muted-foreground">{t("boqWorkbook.noLines")}</p>;
  return (
    <div className="space-y-3">
      <div className="relative max-w-sm">
        <Search
          className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
          aria-hidden="true"
        />
        <Input
          value={search}
          onChange={(event) => setSearch(event.target.value)}
          placeholder={t("common.search")}
          aria-label={t("common.search")}
          className="pl-9"
          data-testid="boq-line-search"
        />
      </div>
      <div className="overflow-hidden rounded-xl border border-border/80 bg-card">
        {groups.length >= MIN_SHEET_TABS ? (
          <BoqSheetTabs groups={groups} lines={lines} formatTotal={money}>
            {renderLines}
          </BoqSheetTabs>
        ) : (
          renderLines(lines)
        )}
      </div>
    </div>
  );
}
