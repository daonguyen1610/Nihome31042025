import { useState, type ReactNode } from "react";
import { ScrollableTabsList } from "@/components/ui/scrollable-tabs-list";
import { Tabs, TabsContent, TabsTrigger } from "@/components/ui/tabs";
import type { BoqLineGroup } from "@/lib/boqSheets";
import { useI18n } from "@/lib/i18n";
import { groupNumber } from "@/lib/numberFormat";
import type { ProjectBoqLineResponse } from "@/services/adminApi";

const ALL_TAB = "all";
const OTHER_TAB = "other";
const sheetTab = (name: string | null) => (name === null ? OTHER_TAB : `sheet:${name}`);

interface Props {
  groups: BoqLineGroup<ProjectBoqLineResponse>[];
  lines: ProjectBoqLineResponse[];
  formatTotal: (total: number) => string;
  children: (visibleLines: ProjectBoqLineResponse[]) => ReactNode;
}

// One tab per Excel sheet so a long BOQ is read one sheet at a time. The caller shows it only when
// there are at least MIN_SHEET_TABS groups, and remounts it per revision (key on the revision id)
// so a new revision starts on its first sheet.
export function BoqSheetTabs({ groups, lines, formatTotal, children }: Props) {
  const { t } = useI18n();
  const firstTab = sheetTab(groups[0].name);
  const [picked, setPicked] = useState(firstTab);
  const current = groups.find((group) => sheetTab(group.name) === picked);
  const value = current || picked === ALL_TAB ? picked : firstTab;
  const allMissingPriceCount = groups.reduce((sum, group) => sum + group.missingPriceCount, 0);
  const summary = current ?? {
    lines,
    missingPriceCount: allMissingPriceCount,
    total: groups.reduce((sum, group) => sum + group.total, 0),
  };
  return (
    <Tabs value={value} onValueChange={setPicked}>
      <div className="border-b px-3 pt-1">
        <ScrollableTabsList previousLabel={t("common.prev")} nextLabel={t("common.next")}>
          {groups.map((group) => (
            <TabsTrigger key={sheetTab(group.name)} value={sheetTab(group.name)}>
              {group.name ?? t("boqWorkbook.tab.other")}
              <span className="ml-1 text-xs text-muted-foreground">
                ({groupNumber(group.lines.length)}
                {group.missingPriceCount > 0
                  ? ` · ${t("boqWorkbook.tab.missing", { count: groupNumber(group.missingPriceCount) })}`
                  : ""}
                )
              </span>
            </TabsTrigger>
          ))}
          <TabsTrigger value={ALL_TAB}>
            {t("common.all")}
            <span className="ml-1 text-xs text-muted-foreground">
              ({groupNumber(lines.length)}
              {allMissingPriceCount > 0
                ? ` · ${t("boqWorkbook.tab.missing", { count: groupNumber(allMissingPriceCount) })}`
                : ""}
              )
            </span>
          </TabsTrigger>
        </ScrollableTabsList>
      </div>
      <TabsContent value={value} className="mt-0">
        <dl
          className="flex flex-wrap gap-x-6 gap-y-1 border-b bg-muted/40 px-4 py-2.5 text-sm"
          data-testid="boq-sheet-summary"
        >
          <div className="flex gap-1.5">
            <dt className="text-muted-foreground">{t("boqWorkbook.items")}</dt>
            <dd className="tabular-nums">{groupNumber(summary.lines.length)}</dd>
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
            <dd className="font-semibold tabular-nums">{formatTotal(summary.total)}</dd>
          </div>
        </dl>
        {children(current ? current.lines : lines)}
      </TabsContent>
    </Tabs>
  );
}
