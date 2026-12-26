import { useState } from "react";
import { ListTabs } from "@/components/admin/ListLayout";
import { RegisterTable, type RegisterColumn } from "@/components/admin/RegisterTable";
import {
  groupBoqLinesBySheet,
  isUnpriced,
  MIN_SHEET_TABS,
  type BoqSheetLine,
} from "@/lib/boqSheets";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";

const ALL_TAB = "all";
const OTHER_TAB = "other";
const sheetTab = (name: string | null) => (name === null ? OTHER_TAB : `sheet:${name}`);

// A line with no price is named in words, so it is never read as a price of 0.
export function PriceMissing() {
  const { t } = useI18n();
  return (
    <span className="whitespace-normal text-xs font-medium text-warning-strong">
      {t("boqWorkbook.missingPrices")}
    </span>
  );
}

interface Props<T> {
  label: string;
  lines: T[];
  sheetOrder?: string[];
  columns: RegisterColumn<T>[];
  formatTotal: (total: number) => string;
  /** Narrows the open sheet, such as by a search box. The tab counts and totals keep every line. */
  matches?: (line: T) => boolean;
  rowTestId?: (line: T) => string;
  scrollClassName?: string;
}

// The one way BOQ lines are listed: a quick view per Excel sheet when the lines come from two or
// more sheets, on the same ListTabs and RegisterTable the CM registers use. Key it per revision so
// a new revision starts on its first sheet.
export function BoqSheetTable<T extends BoqSheetLine & { id: number }>({
  label,
  lines,
  sheetOrder,
  columns,
  formatTotal,
  matches,
  rowTestId,
  scrollClassName,
}: Props<T>) {
  const { t } = useI18n();
  const [picked, setPicked] = useState<string | null>(null);
  const groups = groupBoqLinesBySheet(lines, sheetOrder);
  const tabbed = groups.length >= MIN_SHEET_TABS;
  const current = groups.find((group) => sheetTab(group.name) === picked);
  // Opens on the first sheet that has lines.
  const first = groups.find((group) => group.lines.length > 0) ?? groups[0];
  const value = current || picked === ALL_TAB ? picked! : sheetTab(first?.name ?? null);
  const open = tabbed && value !== ALL_TAB ? groups.find((g) => sheetTab(g.name) === value) : null;
  const tabLines = open ? open.lines : lines;
  const summary = open ?? {
    missingPriceCount: groups.reduce((sum, group) => sum + group.missingPriceCount, 0),
    total: groups.reduce((sum, group) => sum + group.total, 0),
  };
  const tabLabel = (name: string, missing: number) =>
    missing > 0
      ? `${name} · ${t("boqWorkbook.tab.missing", { count: groupNumber(missing) })}`
      : name;

  return (
    <>
      {tabbed && (
        <>
          <div className="px-3 pt-1">
            <ListTabs
              label={label}
              value={value}
              onChange={setPicked}
              // Sheet names are long: wrapping them on a phone keeps the next tab in sight.
              tabClassName="max-md:max-w-[70vw] max-md:whitespace-normal max-md:text-left"
              tabs={[
                ...groups.map((group) => ({
                  value: sheetTab(group.name),
                  label: tabLabel(
                    group.name ?? t("boqWorkbook.tab.other"),
                    group.missingPriceCount,
                  ),
                  count: group.lines.length,
                })),
                {
                  value: ALL_TAB,
                  label: tabLabel(
                    t("common.all"),
                    groups.reduce((sum, group) => sum + group.missingPriceCount, 0),
                  ),
                  count: lines.length,
                },
              ]}
            />
          </div>
          <dl
            className="flex flex-wrap gap-x-6 gap-y-1 border-b bg-muted/40 px-4 py-2.5 text-sm"
            data-testid="boq-sheet-summary"
          >
            <div className="flex gap-1.5">
              <dt className="text-muted-foreground">{t("boqWorkbook.items")}</dt>
              <dd className="tabular-nums">{groupNumber(tabLines.length)}</dd>
            </div>
            <div className="flex gap-1.5">
              <dt className="text-muted-foreground">{t("boqWorkbook.missingPrices")}</dt>
              <dd
                className={
                  summary.missingPriceCount > 0
                    ? "font-medium tabular-nums text-warning-strong"
                    : "tabular-nums"
                }
              >
                {groupNumber(summary.missingPriceCount)}
              </dd>
            </div>
            <div className="flex gap-1.5">
              <dt className="text-muted-foreground">{t("boqWorkbook.total")}</dt>
              <dd className="font-mono font-semibold tabular-nums">
                {/* Nothing priced is a missing total, not a total of 0. */}
                {isUnpriced(tabLines) ? "—" : formatTotal(summary.total)}
              </dd>
            </div>
          </dl>
        </>
      )}
      <RegisterTable
        // A new scroll frame per sheet, so each one opens at its top.
        key={value}
        label={label}
        rows={matches ? tabLines.filter(matches) : tabLines}
        columns={columns}
        emptyMessage={t(tabLines.length === 0 ? "boqWorkbook.tab.empty" : "common.noResults")}
        rowTestId={rowTestId}
        scrollClassName={scrollClassName}
      />
    </>
  );
}
