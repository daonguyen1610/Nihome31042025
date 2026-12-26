export interface BoqSheetLine {
  sheetName?: string | null;
  amount: number;
  priceMissing?: boolean;
}

export interface BoqLineGroup<T extends BoqSheetLine> {
  /** Sheet name, or null for lines that carry no sheet name. */
  name: string | null;
  lines: T[];
  missingPriceCount: number;
  total: number;
}

// One group per sheet: every sheet of the revision, even one without lines (NICON 31/10/2026: show
// all sheets), then the names that only appear on lines (exact match), then lines without a name.
export function groupBoqLinesBySheet<T extends BoqSheetLine>(
  lines: T[],
  sheetOrder: string[] = [],
): BoqLineGroup<T>[] {
  const byName = new Map<string | null, T[]>();
  for (const line of lines) {
    const name = line.sheetName || null;
    const group = byName.get(name);
    if (group) group.push(line);
    else byName.set(name, [line]);
  }
  const named = new Set(sheetOrder);
  for (const name of byName.keys()) if (name !== null) named.add(name);
  const rank = (name: string) => {
    const index = sheetOrder.indexOf(name);
    return index === -1 ? sheetOrder.length : index;
  };
  const names: (string | null)[] = [...named].sort((a, b) => rank(a) - rank(b));
  if (byName.has(null)) names.push(null);
  return names.map((name) => {
    const group = byName.get(name) ?? [];
    return {
      name,
      lines: group,
      missingPriceCount: group.filter((line) => line.priceMissing).length,
      total: group.reduce((sum, line) => sum + line.amount, 0),
    };
  });
}

// A line with no quantity (a discount, a VO reduction) cannot be bought, so no choice list offers it.
export const isSelectableBoqLine = (line: { approvedQuantity: number }) =>
  line.approvedQuantity > 0;

// Tabs appear only when the lines come from at least this many sheets.
export const MIN_SHEET_TABS = 2;

export const hasSheetTabs = (lines: BoqSheetLine[], sheetOrder?: string[]) =>
  groupBoqLinesBySheet(lines, sheetOrder).length >= MIN_SHEET_TABS;

// Nothing priced means the total is unknown, which must not read as 0.
export const isUnpriced = (lines: BoqSheetLine[]) => lines.every((line) => line.priceMissing);
