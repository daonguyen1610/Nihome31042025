function wbsParts(code: string): Array<string | number> {
  return code
    .trim()
    .toLocaleLowerCase()
    .split(/[.\-_/]/)
    .filter(Boolean)
    .map((part) => (/^\d+$/.test(part) ? Number(part) : part));
}

/** Sort numeric WBS segments so 1.2 precedes 1.10. */
export function compareWbsCode(left: string, right: string): number {
  const a = wbsParts(left);
  const b = wbsParts(right);
  for (let index = 0; index < Math.max(a.length, b.length); index += 1) {
    if (a[index] === undefined) return -1;
    if (b[index] === undefined) return 1;
    if (typeof a[index] === "number" && typeof b[index] === "number") {
      const difference = (a[index] as number) - (b[index] as number);
      if (difference !== 0) return difference;
      continue;
    }
    const leftPart = String(a[index]);
    const rightPart = String(b[index]);
    if (leftPart !== rightPart) {
      return leftPart.localeCompare(rightPart, undefined, { numeric: true });
    }
  }
  return 0;
}

interface ScheduleNode {
  nodeId: string;
  parentNodeId: string;
  wbsCode: string;
}

interface ScheduleTreeRow<T> {
  item: T;
  depth: number;
  hasChildren: boolean;
}

export function buildTreeRows<T extends ScheduleNode>(items: T[]): ScheduleTreeRow<T>[] {
  const ids = new Set(items.map((item) => item.nodeId));
  const children = new Map<string, T[]>();
  for (const item of items) {
    const parent = item.parentNodeId && ids.has(item.parentNodeId) ? item.parentNodeId : "";
    const siblings = children.get(parent) ?? [];
    siblings.push(item);
    children.set(parent, siblings);
  }
  for (const siblings of children.values()) {
    siblings.sort((left, right) => compareWbsCode(left.wbsCode, right.wbsCode));
  }

  const rows: ScheduleTreeRow<T>[] = [];
  const visited = new Set<string>();
  const stack = (children.get("") ?? []).map((item) => ({ item, depth: 0 })).reverse();
  while (stack.length) {
    const { item, depth } = stack.pop()!;
    if (visited.has(item.nodeId)) continue;
    visited.add(item.nodeId);
    const branch = children.get(item.nodeId) ?? [];
    rows.push({ item, depth, hasChildren: branch.length > 0 });
    for (let i = branch.length - 1; i >= 0; i--) {
      stack.push({ item: branch[i], depth: depth + 1 });
    }
  }

  // A corrupt parent cycle must not hide rows from the person fixing it.
  for (const item of items) {
    if (!visited.has(item.nodeId)) rows.push({ item, depth: 0, hasChildren: false });
  }
  return rows;
}

/** Descendants are contiguous in WBS order. Resume at the next sibling or ancestor. */
export function visibleTreeRows<T extends ScheduleNode>(
  rows: ScheduleTreeRow<T>[],
  collapsed: ReadonlySet<string>,
) {
  if (!collapsed.size) return rows;
  let collapsedDepth = Infinity;
  return rows.filter(({ item, depth }) => {
    if (depth > collapsedDepth) return false;
    collapsedDepth = collapsed.has(item.nodeId) ? depth : Infinity;
    return true;
  });
}
