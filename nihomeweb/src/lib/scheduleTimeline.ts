// Date and pixel maths shared by the master schedule and the task Gantt. It imports nothing so the
// unit test can compile and load this one file.

const DAY_MS = 86_400_000;
/** Up to this many days the axis names each day; longer ranges name months. */
const DAY_LABEL_LIMIT = 62;
/** A partially typed year must not create thousands of month columns. */
const LONG_RANGE_LIMIT = 3660;

export interface TimelineFormatters {
  day: (date: Date) => string;
  month: (date: Date) => string;
}

export interface TimelineMonth {
  key: string;
  left: number;
  width: number;
  label: string;
  /** The range starts or ends inside this month, so the column is narrower. */
  partial: boolean;
}

export interface TimelineYear {
  key: string;
  left: number;
  width: number;
  label: string;
}

export interface Timeline {
  start: number;
  end: number;
  total: number;
  days: string[];
  months: TimelineMonth[];
  years: TimelineYear[];
  /** Label every n-th month. */
  labelEvery: number;
  todayLeft: number | null;
  frameLeft: number | null;
  frameWidth: number | null;
}

export interface DateRange {
  start: string;
  end: string;
}

/** UTC day number of a yyyy-MM-dd value; null when it is missing or unreadable. */
export function dayNumber(iso: string | null | undefined): number | null {
  if (!iso) return null;
  const time = Date.parse(`${iso.slice(0, 10)}T00:00:00Z`);
  return Number.isNaN(time) ? null : time / DAY_MS;
}

/** Inclusive days from start to end, at least one; null without both dates. */
export function durationDays(start?: string | null, end?: string | null): number | null {
  const startDay = dayNumber(start);
  const endDay = dayNumber(end);
  if (startDay == null || endDay == null) return null;
  return Math.max(1, endDay - startDay + 1);
}

export function isoFromDayNumber(day: number): string {
  return new Date(day * DAY_MS).toISOString().slice(0, 10);
}

export function buildTimeline(options: {
  starts: number[];
  ends: number[];
  frame?: { start: number | null; end: number | null };
  range?: { start?: number | null; end?: number | null };
  today?: number | null;
  format: TimelineFormatters;
}): Timeline | null {
  const { frame, range, format, today = null } = options;
  const starts = [...options.starts];
  const ends = [...options.ends];
  const frameStart = frame?.start ?? null;
  const frameEnd = frame?.end ?? null;
  if (frameStart != null) starts.push(frameStart);
  if (frameEnd != null) ends.push(frameEnd);
  if (starts.length === 0 || ends.length === 0) return null;

  const start = range?.start ?? Math.min(...starts);
  const end = range?.end ?? Math.max(...ends);
  if (end < start) return null;
  const total = Math.max(1, end - start + 1);
  const days =
    total <= DAY_LABEL_LIMIT
      ? Array.from({ length: total }, (_, index) => format.day(new Date((start + index) * DAY_MS)))
      : [];

  const longRange = total > LONG_RANGE_LIMIT;
  const months: TimelineMonth[] = [];
  const first = new Date(start * DAY_MS);
  let year = first.getUTCFullYear();
  let month = first.getUTCMonth();
  while (!days.length && !longRange) {
    const date = new Date(0);
    const monthStart = date.setUTCFullYear(year, month, 1) / DAY_MS;
    const nextMonthStart = new Date(date).setUTCMonth(month + 1) / DAY_MS;
    const visibleStart = Math.max(start, monthStart);
    const visibleEnd = Math.min(end + 1, nextMonthStart);
    if (visibleEnd > visibleStart) {
      months.push({
        key: `${year}-${month}`,
        left: ((visibleStart - start) / total) * 100,
        width: ((visibleEnd - visibleStart) / total) * 100,
        label: format.month(date),
        partial: visibleStart > monthStart || visibleEnd < nextMonthStart,
      });
    }
    if (nextMonthStart > end) break;
    month += 1;
    if (month > 11) {
      month = 0;
      year += 1;
    }
  }

  // The year sits in its own band above the months so a month label never has to carry four digits
  // and get clipped in a narrow column.
  const years: TimelineYear[] = [];
  if (longRange) {
    for (let i = 0; i < 5; i++) {
      const label = String(
        new Date((start + Math.floor((total * i) / 5)) * DAY_MS).getUTCFullYear(),
      );
      years.push({ key: label, label, left: i * 20, width: 20 });
    }
  }
  for (const item of months) {
    const yearKey = item.key.slice(0, item.key.indexOf("-"));
    const current = years[years.length - 1];
    if (current?.key === yearKey) current.width = item.left + item.width - current.left;
    else years.push({ key: yearKey, left: item.left, width: item.width, label: yearKey });
  }

  return {
    start,
    end,
    total,
    days,
    months,
    years,
    // Every month is labelled while the axis has room for it. Longer spans fall back to every second
    // or third month; each label then spans the months it stands for instead of being clipped.
    labelEvery: months.length > 12 ? Math.ceil(months.length / 12) : 1,
    todayLeft:
      today != null && today >= start && today <= end
        ? ((today - start + 0.5) / total) * 100
        : null,
    frameLeft: frameStart != null ? ((frameStart - start) / total) * 100 : null,
    frameWidth:
      frameStart != null && frameEnd != null ? ((frameEnd - frameStart + 1) / total) * 100 : null,
  };
}

/** The rows that match, with the parents that keep them in their place in the tree. */
export function rowsWithAncestors<T extends { nodeId: string; parentNodeId: string }>(
  rows: T[],
  matches: (row: T) => boolean,
): T[] {
  const byId = new Map(rows.map((row) => [row.nodeId, row]));
  const kept = new Set<string>();
  for (const row of rows.filter(matches))
    for (let next: T | undefined = row; next && !kept.has(next.nodeId);) {
      kept.add(next.nodeId);
      next = byId.get(next.parentNodeId);
    }
  return rows.filter((row) => kept.has(row.nodeId));
}

/** Where an inclusive day range sits on the axis, in percent. */
export function barPosition(timeline: Timeline, start: number, end: number) {
  return {
    left: ((start - timeline.start) / timeline.total) * 100,
    width: ((end - start + 1) / timeline.total) * 100,
  };
}

export function daysFromPixels(pixels: number, trackWidth: number, total: number): number {
  return trackWidth > 0 ? Math.round((pixels / trackWidth) * total) : 0;
}

export function shiftByDays(range: DateRange, days: number): DateRange {
  return {
    start: isoFromDayNumber(dayNumber(range.start)! + days),
    end: isoFromDayNumber(dayNumber(range.end)! + days),
  };
}

/** Moves the end date only; it never goes before the start. */
export function resizeEnd(range: DateRange, days: number): DateRange {
  const end = Math.max(dayNumber(range.start)!, dayNumber(range.end)! + days);
  return { start: range.start, end: isoFromDayNumber(end) };
}

/** One-day grid lines, drawn only while the axis names days. */
export function dayGridStyle(timeline: Timeline, always = false) {
  return always || timeline.days.length
    ? {
        backgroundImage: "linear-gradient(to right, hsl(var(--border)) 1px, transparent 1px)",
        backgroundSize: `${100 / timeline.total}% 100%`,
      }
    : undefined;
}
