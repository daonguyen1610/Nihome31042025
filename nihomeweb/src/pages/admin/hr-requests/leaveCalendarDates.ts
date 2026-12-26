const DAY_MS = 86_400_000;
const dateAtUtc = (day: string) => new Date(`${day}T00:00:00Z`);
const isoDay = (day: Date) => day.toISOString().slice(0, 10);

export function isCalendarDate(day: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(day) || day.startsWith("0000-")) return false;
  const date = dateAtUtc(day);
  return Number.isFinite(date.getTime()) && isoDay(date) === day;
}

export function shiftCalendarMonth(day: string, offset: number): string {
  const date = dateAtUtc(`${day.slice(0, 7)}-01`);
  date.setUTCMonth(date.getUTCMonth() + offset);
  const year = date.getUTCFullYear();
  return year >= 1 && year <= 9999 ? isoDay(date) : `${day.slice(0, 7)}-01`;
}

export function calendarMonth(day: string) {
  const from = shiftCalendarMonth(day, 0);
  const first = dateAtUtc(from);
  const date = new Date(first);
  date.setUTCMonth(date.getUTCMonth() + 1, 0);
  const to = isoDay(date);
  const leading = (first.getUTCDay() + 6) % 7;
  const days = date.getUTCDate();
  const weeks = Array.from({ length: Math.ceil((leading + days) / 7) }, (_, week) =>
    Array.from({ length: 7 }, (_, weekday) => {
      const number = week * 7 + weekday - leading + 1;
      return number >= 1 && number <= days
        ? `${from.slice(0, 7)}-${String(number).padStart(2, "0")}`
        : null;
    }),
  );
  return { from, to, weeks };
}

export function leaveRangeChunks(from: string, to: string) {
  if (!isCalendarDate(from) || !isCalendarDate(to)) return [];
  const first = dateAtUtc(from).getTime();
  const last = dateAtUtc(to).getTime();
  const days = (last - first) / DAY_MS + 1;
  if (days < 1 || days > 366) return [];

  const chunkSize = 62;
  return Array.from({ length: Math.ceil(days / chunkSize) }, (_, index) => {
    const start = first + index * chunkSize * DAY_MS;
    return {
      from: isoDay(new Date(start)),
      to: isoDay(new Date(Math.min(last, start + (chunkSize - 1) * DAY_MS))),
    };
  });
}
