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

// One group per distinct sheet name on the lines (exact match). Sheets follow the revision's own
// sheet order first, then the names that only appear on lines; lines without a name come last.
export function groupBoqLinesBySheet<T extends BoqSheetLine>(
  lines: T[],
  sheetOrder: string[] = [],
): BoqLineGroup<T>[] {
  const byName = new Map<string | null, T[]>();
  for (const line of lines) {
    const name = line.sheetName || null;
    byName.set(name, [...(byName.get(name) ?? []), line]);
  }
  const named = [...byName.keys()].filter((name): name is string => name !== null);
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

export const hasSheetTabs = (lines: BoqSheetLine[]) => groupBoqLinesBySheet(lines).length >= 2;
