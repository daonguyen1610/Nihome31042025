const VI_MONTHS = [
  "Một",
  "Hai",
  "Ba",
  "Bốn",
  "Năm",
  "Sáu",
  "Bảy",
  "Tám",
  "Chín",
  "Mười",
  "Mười Một",
  "Mười Hai",
];

const pad = (part: string | number) => String(part).padStart(2, "0");

/**
 * News and activities keep their date as free text: "15.12.2025" from the form, or
 * "15 Tháng Mười Hai 2025" in older rows. Show both as dd/mm/yyyy; any other text is shown as is.
 */
export function formatContentDate(raw: string): string {
  // Older rows were stored with decomposed accents, which a plain text match would miss.
  const value = raw.normalize("NFC");
  const dotted = value.match(/^(\d{1,2})\.(\d{1,2})\.(\d{4})$/);
  if (dotted) return `${pad(dotted[1])}/${pad(dotted[2])}/${dotted[3]}`;
  const words = value.match(/^(\d{1,2}) Tháng (.+) (\d{4})$/i);
  const month = words
    ? VI_MONTHS.findIndex((name) => name.toLowerCase() === words[2].toLowerCase())
    : -1;
  return words && month >= 0 ? `${pad(words[1])}/${pad(month + 1)}/${words[3]}` : raw;
}

/** Group dated posts by calendar month, keeping the most recent twelve populated months. */
export function recentPostMonths(posts: readonly { date: string }[]) {
  const buckets = new Map<string, number>();
  for (const { date } of posts) {
    if (!date) continue;
    const match = formatContentDate(date).match(/^\d{1,2}\/(\d{1,2})\/(\d{4})$/);
    if (!match || Number(match[1]) < 1 || Number(match[1]) > 12) continue;
    const key = `${match[2]}-${pad(match[1])}`;
    buckets.set(key, (buckets.get(key) ?? 0) + 1);
  }
  return Array.from(buckets.keys())
    .sort()
    .slice(-12)
    .map((key) => ({
      month: key.split("-").reverse().join("/"),
      count: buckets.get(key)!,
    }));
}
