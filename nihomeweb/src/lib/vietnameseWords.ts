const DIGITS = ["không", "một", "hai", "ba", "bốn", "năm", "sáu", "bảy", "tám", "chín"];
const GROUP_SUFFIX = ["", "nghìn", "triệu", "tỷ", "nghìn tỷ", "triệu tỷ"];

function readTriplet(n: number, isLeadingGroup: boolean): string {
  const hundreds = Math.floor(n / 100);
  const tens = Math.floor((n % 100) / 10);
  const units = n % 10;
  const parts: string[] = [];

  if (hundreds > 0) {
    parts.push(`${DIGITS[hundreds]} trăm`);
  } else if (!isLeadingGroup && (tens > 0 || units > 0)) {
    parts.push("không trăm");
  }

  if (tens === 0) {
    if (units > 0) {
      parts.push(parts.length > 0 ? `lẻ ${DIGITS[units]}` : DIGITS[units]);
    }
  } else if (tens === 1) {
    const ones = units === 5 ? " lăm" : units > 0 ? ` ${DIGITS[units]}` : "";
    parts.push(`mười${ones}`);
  } else {
    const ones = units === 1 ? " mốt" : units === 5 ? " lăm" : units > 0 ? ` ${DIGITS[units]}` : "";
    parts.push(`${DIGITS[tens]} mươi${ones}`);
  }

  return parts.join(" ").trim();
}

function convertInteger(value: bigint): string {
  if (value === 0n) return DIGITS[0];

  const groups: number[] = [];
  let remaining = value;
  while (remaining > 0n) {
    groups.push(Number(remaining % 1000n));
    remaining /= 1000n;
  }

  const parts: string[] = [];
  for (let i = groups.length - 1; i >= 0; i--) {
    const group = groups[i];
    if (group === 0) continue;
    let text = readTriplet(group, parts.length === 0);
    const suffix = GROUP_SUFFIX[i] ?? "";
    if (suffix) text = `${text} ${suffix}`;
    parts.push(text);
  }
  return parts.join(" ").trim();
}

/**
 * Converts a monetary amount into Vietnamese words matching
 * `VietnameseNumberFormatter.ToWords` and `QuoteService.CurrencyWords` on the server.
 */
export function toVietnameseCurrencyWords(amount: number, currency?: string | null): string {
  const safeAmount = Number.isFinite(amount) ? amount : 0;
  const truncated = BigInt(Math.trunc(Math.abs(safeAmount)));
  const sign = safeAmount < 0 ? "âm " : "";
  const currencySuffix = currency?.trim().toUpperCase() === "USD" ? "đô la Mỹ" : "đồng";
  const words = `${convertInteger(truncated)} ${currencySuffix}`;
  const result = `${sign}${words}`;
  return result.charAt(0).toUpperCase() + result.slice(1);
}
