/**
 * Locale-aware number formatters shared across admin pages. Kept in one place
 * so money / percent / date formatting stays consistent — swap once here and
 * every table + card + dialog picks it up.
 *
 * The active currency comes from the global display settings (admin
 * configuration) and is applied to every money value. It can only be changed
 * through those settings; no page may hard-code a currency.
 */

export type CurrencyCode = "VND" | "USD";

let activeCurrency: CurrencyCode = "VND";

/** Set the system-wide currency. Unknown values fall back to VND. */
export function setActiveCurrency(code: string | null | undefined): void {
  activeCurrency = (code ?? "").trim().toUpperCase() === "USD" ? "USD" : "VND";
}

export function getActiveCurrency(): CurrencyCode {
  return activeCurrency;
}

/** Symbol used next to money inputs and totals for the active currency. */
export function currencySymbol(code: CurrencyCode = activeCurrency): string {
  return code === "USD" ? "$" : "₫";
}

// Every number groups thousands with a comma and uses a dot for decimals, in all four
// languages (product owner, 13/12/2026): 1000 reads as 1,000.
const vndFormatter = new Intl.NumberFormat("en-US", { maximumFractionDigits: 3 });
// Amounts convert to whole units when the currency changes, so USD is shown
// without fractional digits rather than as 100.00.
const usdFormatter = new Intl.NumberFormat("en-US", { maximumFractionDigits: 0 });

function formatDecimalString(value: string): string | null {
  const match = /^(-?)(\d+)(?:\.(\d+))?$/.exec(value.trim());
  if (!match) return null;

  const [, sign, integerDigits, fractionDigits = ""] = match;
  let integer = BigInt(integerDigits);
  let fraction = fractionDigits.slice(0, 3);
  if (fractionDigits.length > 3 && fractionDigits[3] >= "5") {
    const rounded = BigInt(fraction || "0") + 1n;
    if (rounded === 1000n) {
      integer += 1n;
      fraction = "";
    } else {
      fraction = rounded.toString().padStart(3, "0");
    }
  }
  fraction = fraction.replace(/0+$/, "");
  const formattedInteger = vndFormatter.format(sign ? -integer : integer);
  return fraction ? `${formattedInteger}.${fraction}` : formattedInteger;
}

function formatUsd(value: number | string | null | undefined): string {
  if (value == null || (typeof value === "string" && !value.trim())) return "—";
  const numeric = typeof value === "string" ? Number(value) : value;
  return Number.isFinite(numeric) ? usdFormatter.format(numeric) : "—";
}

/** Format a money amount in the system-wide currency (VND by default). */
export function formatVnd(value: number | string | null | undefined): string {
  if (activeCurrency === "USD") return formatUsd(value);
  if (value == null || (typeof value === "number" && Number.isNaN(value))) return "—";
  if (typeof value === "string") return formatDecimalString(value) ?? "—";
  return vndFormatter.format(value);
}

/** Format a money amount with the currency symbol, e.g. "1,234,567 ₫" or "$1,234". */
export function formatVndWithSymbol(value: number | string | null | undefined): string {
  const formatted = formatVnd(value);
  if (formatted === "—") return formatted;
  return activeCurrency === "USD" ? `$${formatted}` : `${formatted} ₫`;
}

export function formatFileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

/**
 * Parse a user-typed currency string ("1.234.567", "1,234,567", "1234567 đ",
 * even a raw "150tr" → 150 not 150_000_000; the multiplier suffix is left
 * for a follow-up when the sales team asks for it) into a plain integer.
 *
 * Returns 0 for empty input, or NaN for anything unparseable. Consumers
 * that accept the value into a numeric field should coerce NaN → 0 or
 * flag validation.
 */
/**
 * Applies a leading minus sign typed in a money field to the parsed amount.
 * parseVnd keeps digits only, so fields that allow decreases (e.g. a contract
 * appendix lowering the value) restore the sign here.
 */
export function withTypedSign(input: string, amount: number): number {
  return input.trim().startsWith("-") && amount > 0 ? -amount : amount;
}

export function parseVnd(input: string): number {
  if (!input) return 0;
  const digitsOnly = input.replace(/[^0-9]/g, "");
  if (digitsOnly.length === 0) return 0;
  const parsed = Number(digitsOnly);
  return Number.isFinite(parsed) ? parsed : Number.NaN;
}

/**
 * Parse a localized monetary amount while preserving a limited decimal part.
 * The shown format is English ("85,000.50"); the Vietnamese form ("85.000,50")
 * still reads correctly. A lone comma with three digits after it is a thousands
 * group, and a lone dot with three digits is a decimal when the field keeps
 * that many places, so "0.001" round-trips. Where it keeps fewer places,
 * "85.000" still means 85,000.
 */
export function parseVndDecimal(input: string, decimalScale = 2): number {
  const compact = input.trim().replace(/[\s₫đ]/gi, "");
  if (!compact) return 0;
  if (!/^\d+(?:[.,]\d+)*$/.test(compact)) return Number.NaN;

  const dot = compact.lastIndexOf(".");
  const comma = compact.lastIndexOf(",");
  const lastSeparator = Math.max(dot, comma);
  if (lastSeparator < 0) return Number(compact);

  const separator = compact[lastSeparator];
  const occurrences = [...compact].filter((char) => char === separator).length;
  const fractionLength = compact.length - lastSeparator - 1;
  const hasOtherSeparator = dot >= 0 && comma >= 0;
  const isDecimal =
    hasOtherSeparator ||
    (occurrences === 1 &&
      fractionLength > 0 &&
      fractionLength <= decimalScale &&
      (fractionLength !== 3 || separator === "."));

  if (isDecimal && fractionLength > decimalScale) return Number.NaN;

  const integerPart = isDecimal ? compact.slice(0, lastSeparator) : compact;
  const fractionPart = isDecimal ? compact.slice(lastSeparator + 1) : "";
  const groupingSeparator = integerPart.includes(".") ? "." : integerPart.includes(",") ? "," : "";
  if (groupingSeparator) {
    const groups = integerPart.split(groupingSeparator);
    if (!/^\d{1,3}$/.test(groups[0]) || groups.slice(1).some((group) => !/^\d{3}$/.test(group))) {
      return Number.NaN;
    }
  }
  const normalized = `${integerPart.replace(/[.,]/g, "")}${fractionPart ? `.${fractionPart}` : ""}`;
  const parsed = Number(normalized);
  return Number.isFinite(parsed) ? parsed : Number.NaN;
}
