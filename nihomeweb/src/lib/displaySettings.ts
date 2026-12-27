/**
 * System-wide display settings: the time zone every date/time is rendered in,
 * the currency every money value uses, and the language used for locale
 * formatting. Values are loaded once from the public
 * `GET /site-settings/display` endpoint and default to
 * Asia/Ho_Chi_Minh + VND when the API is unavailable.
 *
 * Formatting helpers read the current values at call time, so a settings
 * change in admin applies to every page without a reload.
 */
import { useSyncExternalStore } from "react";
import api from "@/lib/api";
import { formatVndWithSymbol, setActiveCurrency, type CurrencyCode } from "@/lib/numberFormat";

export const DEFAULT_TIME_ZONE = "Asia/Ho_Chi_Minh";
export const DEFAULT_CURRENCY: CurrencyCode = "VND";
/** VND per 1 USD used to convert recorded amounts to the active currency. */
export const DEFAULT_USD_VND_RATE = 25_000;

export type DisplaySettings = {
  timeZoneId: string;
  currency: CurrencyCode;
  language: string;
  usdVndRate: number;
};

export const DEFAULT_DISPLAY_SETTINGS: DisplaySettings = {
  timeZoneId: DEFAULT_TIME_ZONE,
  currency: DEFAULT_CURRENCY,
  language: "vi",
  usdVndRate: DEFAULT_USD_VND_RATE,
};

let current: DisplaySettings = DEFAULT_DISPLAY_SETTINGS;
let loading = false;
const listeners = new Set<() => void>();

function emit() {
  for (const listener of listeners) listener();
}

export function getDisplaySettings(): DisplaySettings {
  return current;
}

export function subscribeDisplaySettings(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

/** Normalize a currency code coming from the API or local state. */
export function normalizeCurrency(code: string | null | undefined): CurrencyCode {
  return (code ?? "").trim().toUpperCase() === "USD" ? "USD" : "VND";
}

function isValidTimeZone(id: string): boolean {
  try {
    new Intl.DateTimeFormat("en-US", { timeZone: id });
    return true;
  } catch {
    return false;
  }
}

function normalizeRate(rate: number | null | undefined): number {
  return typeof rate === "number" && Number.isFinite(rate) && rate > 0
    ? rate
    : DEFAULT_USD_VND_RATE;
}

/** Apply time zone + currency. Unknown values fall back to the defaults. */
export function applyDisplaySettings(next: {
  timeZoneId?: string | null;
  currency?: string | null;
  usdVndRate?: number | null;
}): void {
  const requested = next.timeZoneId?.trim();
  const timeZoneId = requested && isValidTimeZone(requested) ? requested : DEFAULT_TIME_ZONE;
  const currency = normalizeCurrency(next.currency);
  const usdVndRate = normalizeRate(next.usdVndRate);
  if (
    current.timeZoneId === timeZoneId &&
    current.currency === currency &&
    current.usdVndRate === usdVndRate
  )
    return;
  current = { ...current, timeZoneId, currency, usdVndRate };
  setActiveCurrency(currency);
  emit();
}

/** Keep locale formatting in step with the selected UI language. */
export function setDisplayLanguage(language: string): void {
  if (current.language === language) return;
  current = { ...current, language };
  emit();
}

/**
 * Load the configured display settings. The public endpoint needs no auth and
 * any failure keeps the Vietnamese defaults, so the app always renders.
 */
export async function loadDisplaySettings(): Promise<DisplaySettings> {
  loading = true;
  try {
    const { data } = await api.get<{
      timeZoneId?: string | null;
      currency?: string | null;
      usdVndRate?: number | null;
    }>("/site-settings/display", { timeout: 10_000 });
    applyDisplaySettings(data);
  } catch {
    applyDisplaySettings({
      timeZoneId: DEFAULT_TIME_ZONE,
      currency: DEFAULT_CURRENCY,
      usdVndRate: DEFAULT_USD_VND_RATE,
    });
  } finally {
    loading = false;
    emit();
  }
  return current;
}

export function useDisplaySettings(): DisplaySettings {
  return useSyncExternalStore(subscribeDisplaySettings, getDisplaySettings, getDisplaySettings);
}

const isLoading = () => loading;

/** True while the first load runs. Forms opened before it would read the default time zone. */
export function useDisplaySettingsLoading(): boolean {
  return useSyncExternalStore(subscribeDisplaySettings, isLoading, isLoading);
}

const DATE_LOCALES: Record<string, string> = {
  vi: "vi-VN",
  en: "en-US",
  zh: "zh-CN",
  ja: "ja-JP",
};

/** Map an i18n language code to a BCP 47 locale; explicit locales pass through. */
export function localeFor(language?: string | null): string {
  const value = (language ?? current.language ?? "vi").trim();
  if (!value) return DATE_LOCALES.vi;
  const mapped = DATE_LOCALES[value.toLowerCase()];
  if (mapped) return mapped;
  return value.includes("-") ? value : DATE_LOCALES.vi;
}

export type DateInput = Date | string | number | null | undefined;

const DATE_ONLY = /^\d{4}-\d{2}-\d{2}$/;
const BARE_MIDNIGHT = /^\d{4}-\d{2}-\d{2}T00:00(?::00(?:\.0+)?)?$/;
/** Date pickers that mean "valid through this day" save the day at 23:59:59 UTC. */
const BARE_END_OF_DAY = /^\d{4}-\d{2}-\d{2}T23:59:59(?:\.9*)?$/;
const HAS_ZONE = /(?:[zZ]|[+-]\d{2}:?\d{2})$/;

/**
 * Date-only strings, bare UTC-midnight and bare UTC end-of-day values are
 * calendar dates, not instants: the API serializes date fields at midnight
 * UTC, and "valid until" pickers save the chosen day at 23:59:59 UTC.
 */
function isCalendarValue(value: DateInput): boolean {
  if (typeof value !== "string") return false;
  const text = value.trim();
  return DATE_ONLY.test(text) || BARE_MIDNIGHT.test(text) || BARE_END_OF_DAY.test(text);
}

/**
 * Parse a backend value. Date-only strings are calendar values, and bare
 * date-times are UTC (the API serializes UTC instants without an offset).
 */
export function toDate(value: Exclude<DateInput, null | undefined>): Date | null {
  if (value instanceof Date) return Number.isNaN(value.getTime()) ? null : value;
  if (typeof value === "number") {
    const fromNumber = new Date(value);
    return Number.isNaN(fromNumber.getTime()) ? null : fromNumber;
  }
  const text = value.trim();
  if (!text) return null;
  const normalized = DATE_ONLY.test(text)
    ? `${text}T00:00:00Z`
    : HAS_ZONE.test(text)
      ? text
      : `${text}Z`;
  const parsed = new Date(normalized);
  return Number.isNaN(parsed.getTime()) ? null : parsed;
}

/** Whole days until (or since, negative) an instant. It is overdue from its first minute. */
export function daysUntil(value: string): number {
  const days = ((toDate(value)?.getTime() ?? Number.NaN) - Date.now()) / 86_400_000;
  return days < 0 ? Math.floor(days) : Math.ceil(days);
}

const EMPTY_DATE = "—";

type DateOptions = Intl.DateTimeFormatOptions;

const FORMAT_FIELDS = [
  "weekday",
  "era",
  "year",
  "month",
  "day",
  "dayPeriod",
  "hour",
  "minute",
  "second",
  "fractionalSecondDigits",
  "timeZoneName",
];

/**
 * Callers that choose the displayed fields (`{ month: "short" }`) or a preset
 * style own the whole format; callers that only override the zone still get
 * the base fields for the helper they called.
 */
function withDefaults(
  options: DateOptions | undefined,
  defaults: DateOptions,
): Intl.DateTimeFormatOptions {
  if (!options) return defaults;
  if (options.dateStyle || options.timeStyle) return options;
  const definesFormat = FORMAT_FIELDS.some((field) => field in options);
  return definesFormat ? options : { ...defaults, ...options };
}

function formatWith(
  value: DateInput,
  language: string | null | undefined,
  options: Intl.DateTimeFormatOptions | undefined,
  defaults: Intl.DateTimeFormatOptions,
): string {
  if (value == null || value === "") return EMPTY_DATE;
  const date = toDate(value);
  if (!date) return EMPTY_DATE;
  const merged = withDefaults(options, defaults);
  // A value shown with its time is an instant even at 00:00 UTC; shown as a date it is a date field.
  const showsTime = Boolean(merged.hour || merged.minute || merged.timeStyle);
  const calendar =
    isCalendarValue(value) && !(showsTime && BARE_MIDNIGHT.test(String(value).trim()));
  const timeZone = merged.timeZone ?? (calendar ? "UTC" : current.timeZoneId);
  try {
    return new Intl.DateTimeFormat(localeFor(language), { ...merged, timeZone }).format(date);
  } catch {
    return new Intl.DateTimeFormat(localeFor(language), { ...merged, timeZone: "UTC" }).format(
      date,
    );
  }
}

/** dd/mm/yyyy with zero-padded day and month: the one date shape the admin lists and records show. */
export const DATE_2DIGIT: Intl.DateTimeFormatOptions = {
  day: "2-digit",
  month: "2-digit",
  year: "numeric",
};

/** `DATE_2DIGIT` with hours and minutes. */
export const DATE_TIME_2DIGIT: Intl.DateTimeFormatOptions = {
  ...DATE_2DIGIT,
  hour: "2-digit",
  minute: "2-digit",
};

/** Format a date (no time) in the configured time zone. */
export function formatDate(
  value: DateInput,
  language?: string | null,
  options?: Intl.DateTimeFormatOptions,
): string {
  return formatWith(value, language, options, {
    year: "numeric",
    month: "numeric",
    day: "numeric",
  });
}

/** The name of a month (1–12) in the given language, e.g. "November" or "Tháng 11". */
export function formatMonthName(month: number, language?: string | null): string {
  return new Intl.DateTimeFormat(localeFor(language), { month: "long", timeZone: "UTC" }).format(
    new Date(Date.UTC(2000, month - 1, 1)),
  );
}

/** Format a date and time in the configured time zone. */
export function formatDateTime(
  value: DateInput,
  language?: string | null,
  options?: Intl.DateTimeFormatOptions,
): string {
  return formatWith(value, language, options, {
    year: "numeric",
    month: "numeric",
    day: "numeric",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  });
}

/** Format only the time of day in the configured time zone. */
export function formatTime(
  value: DateInput,
  language?: string | null,
  options?: Intl.DateTimeFormatOptions,
): string {
  return formatWith(value, language, options, {
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
  });
}

/** Numbers read the same in every language: 1,234,567.5 (product owner, 13/12/2026). */
export const NUMBER_LOCALE = "en-US";
/** A number formatter with the shared grouping; build it once per render or memoize it. */
export function numberFormatter(options?: Intl.NumberFormatOptions): Intl.NumberFormat {
  return new Intl.NumberFormat(NUMBER_LOCALE, options);
}
/**
 * Number formatting shared by every screen. `language` is accepted so callers need not
 * change, but it no longer alters the grouping.
 */
export function formatNumber(
  value: number | string | null | undefined,
  _language?: string | null,
  options?: Intl.NumberFormatOptions,
): string {
  if (value == null) return "—";
  const numeric = typeof value === "string" ? Number(value) : value;
  if (!Number.isFinite(numeric)) return "—";
  return numberFormatter(options).format(numeric);
}

/**
 * Convert an amount recorded in `currency` to the active display currency,
 * rounded to whole units. A missing currency means the amount predates
 * per-record currency tracking and is already in the active currency.
 */
export function convertToDisplayCurrency(amount: number, currency?: string | null): number {
  if (!Number.isFinite(amount) || !currency) return amount;
  const from = normalizeCurrency(currency);
  if (from === current.currency) return amount;
  const rate = current.usdVndRate > 0 ? current.usdVndRate : DEFAULT_USD_VND_RATE;
  const converted = current.currency === "USD" ? amount / rate : amount * rate;
  return Math.round(converted);
}

/**
 * Format an amount recorded in `currency` after converting it to the active
 * currency. Two million five hundred thousand đồng reads as "100 $" when USD
 * is active at the configured rate.
 */
export function formatMoney(
  value: number | string | null | undefined,
  currency?: string | null,
): string {
  const numeric = typeof value === "string" ? Number(value) : value;
  if (numeric == null || !Number.isFinite(numeric)) return "—";
  return formatVndWithSymbol(convertToDisplayCurrency(numeric, currency));
}

function zonedParts(date: Date, extra: Intl.DateTimeFormatOptions) {
  try {
    return new Intl.DateTimeFormat("en-CA", {
      ...extra,
      timeZone: current.timeZoneId,
    }).formatToParts(date);
  } catch {
    // An unparseable zone must not break date input prefill/submit.
    return new Intl.DateTimeFormat("en-CA", { ...extra, timeZone: "UTC" }).formatToParts(date);
  }
}

function part(parts: Intl.DateTimeFormatPart[], type: Intl.DateTimeFormatPartTypes): string {
  return parts.find((item) => item.type === type)?.value ?? "";
}

/** Today's calendar date (YYYY-MM-DD) in the configured time zone. */
export function todayIsoDate(): string {
  const parts = zonedParts(new Date(), { year: "numeric", month: "2-digit", day: "2-digit" });
  return `${part(parts, "year")}-${part(parts, "month")}-${part(parts, "day")}`;
}

/**
 * Convert an instant to the `YYYY-MM-DDTHH:mm` value a datetime-local input
 * expects, using the configured time zone instead of the browser's.
 */
export function toDateTimeLocalValue(value: DateInput): string {
  if (value == null || value === "") return "";
  const date = toDate(value);
  if (!date) return "";
  const parts = zonedParts(date, {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    hourCycle: "h23",
  });
  return `${part(parts, "year")}-${part(parts, "month")}-${part(parts, "day")}T${part(
    parts,
    "hour",
  )}:${part(parts, "minute")}`;
}

/** Offset (ms) of the configured zone from UTC at the given instant. */
function zoneOffsetMs(date: Date): number {
  const parts = zonedParts(date, {
    year: "numeric",
    month: "2-digit",
    day: "2-digit",
    hour: "2-digit",
    minute: "2-digit",
    second: "2-digit",
    hourCycle: "h23",
  });
  const wallClock = Date.UTC(
    Number(part(parts, "year")),
    Number(part(parts, "month")) - 1,
    Number(part(parts, "day")),
    Number(part(parts, "hour")),
    Number(part(parts, "minute")),
    Number(part(parts, "second")),
  );
  return wallClock - Math.floor(date.getTime() / 1000) * 1000;
}

const LOCAL_DATE_TIME = /^(\d{4})-(\d{2})-(\d{2})T(\d{2}):(\d{2})(?::(\d{2}))?/;

/**
 * Convert a `datetime-local` value (wall time in the configured time zone) to
 * the UTC ISO instant the API stores. The browser's own offset never applies.
 * Keep the original timestamp when the displayed minute is unchanged.
 * Null for a wall time that daylight saving skips.
 */
export function dateTimeLocalToIso(
  value: string | null | undefined,
  originalInstant?: string | null,
): string | null {
  const original = originalInstant?.trim();
  if (value && original && value === toDateTimeLocalValue(original)) {
    if (HAS_ZONE.test(original)) return original;
    return DATE_ONLY.test(original) ? `${original}T00:00:00Z` : `${original}Z`;
  }
  const match = LOCAL_DATE_TIME.exec((value ?? "").trim());
  if (!match) return null;
  const wallClock = Date.UTC(
    Number(match[1]),
    Number(match[2]) - 1,
    Number(match[3]),
    Number(match[4]),
    Number(match[5]),
    Number(match[6] ?? 0),
  );
  if (Number.isNaN(wallClock)) return null;
  // Resolve the offset twice so times near a DST change use the offset in force.
  let offset = zoneOffsetMs(new Date(wallClock));
  const secondOffset = zoneOffsetMs(new Date(wallClock - offset));
  if (secondOffset !== offset) offset = secondOffset;
  // A skipped wall time has no instant: refuse it instead of moving it.
  if (zoneOffsetMs(new Date(wallClock - offset)) !== offset) return null;
  return new Date(wallClock - offset).toISOString();
}
