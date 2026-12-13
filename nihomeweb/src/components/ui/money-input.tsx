import { useCallback, useEffect, useLayoutEffect, useRef, useState } from "react";
import { Input } from "@/components/ui/input";
import { parseVnd, parseVndDecimal, withTypedSign } from "@/lib/numberFormat";
import { formatNumber } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";

const GROUP_PATTERN = /\B(?=(\d{3})+(?!\d))/g;
/** The caret index in `text` that sits after the first `count` digits. */
const caretAfterDigits = (text: string, count: number): number => {
  if (count <= 0) return text.startsWith("-") ? 1 : 0;
  let seen = 0;
  for (let index = 0; index < text.length; index += 1) {
    if (/\d/.test(text[index])) seen += 1;
    if (seen === count) return index + 1;
  }
  return text.length;
};
type MoneyInputProps = {
  value: number;
  onChange: (next: number) => void;
  id?: string;
  disabled?: boolean;
  className?: string;
  decimalScale?: number;
  showZero?: boolean;
  formatValue?: (value: number) => string;
  /** Accept a leading minus sign, e.g. a contract appendix that lowers the value. */
  allowNegative?: boolean;
  placeholder?: string;
  "aria-label"?: string;
  "aria-invalid"?: boolean;
  "aria-describedby"?: string;
  "data-testid"?: string;
};

/**
 * VND amount field with thousands separators, built on formatVnd/parseVnd so it
 * reads the same as every other amount in admin.
 *
 * The in-progress string lives in its own state rather than being reformatted on
 * each keystroke: reformatting mid-typing pushes the caret to the end every time
 * the length changes. It reformats on blur, and when an outside value arrives
 * while the field is not focused — a form prefilled from a quote, say.
 */
export const MoneyInput = ({
  value,
  onChange,
  id,
  disabled,
  className,
  decimalScale = 0,
  showZero = false,
  formatValue,
  allowNegative = false,
  placeholder,
  "aria-label": ariaLabel,
  "aria-invalid": ariaInvalid,
  "aria-describedby": ariaDescribedBy,
  "data-testid": testId,
}: MoneyInputProps) => {
  // The field shows the same grouping as every other number, and keeps up to
  // decimalScale places so the parser reads back exactly what the user sees.
  const formatRef = useCallback(
    (amount: number) =>
      (
        formatValue ??
        ((value: number) => formatNumber(value, null, { maximumFractionDigits: decimalScale }))
      )(amount),
    [formatValue, decimalScale],
  );

  // Amounts render an em dash for null/NaN, which suits a display but not a
  // field — nobody can backspace a dash away. Empty stays empty here.

  const display = useCallback(
    (amount: number) => (amount || (showZero && amount === 0) ? formatRef(amount) : ""),
    [formatRef, showZero],
  );

  const [text, setText] = useState(() => display(value));
  const [focused, setFocused] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  const caretDigits = useRef<number | null>(null);
  // Grouping while typing keeps the amount readable (1000 shows as 1,000). A decimal
  // field stops regrouping once a separator is typed and settles on blur instead.
  const groupWhileTyping = (raw: string): string => {
    if (decimalScale > 0 && /[.,]/.test(raw)) return raw;
    const negative = allowNegative && raw.trim().startsWith("-");
    const digits = raw.replace(/\D/g, "");
    return `${negative ? "-" : ""}${digits.replace(GROUP_PATTERN, ",")}`;
  };

  useEffect(() => {
    if (focused) return;
    setText(display(value));
  }, [value, focused, display]);

  // Existing integer-currency fields retain their established 0 fallback.
  // Decimal-aware fields preserve NaN so the quote validator can reject an
  // unreadable BOQ price instead of silently changing it to zero.
  const read = (raw: string): number => {
    // The parsers read digits only, so a typed minus sign is applied afterwards.
    const body = allowNegative ? raw.replace(/^\s*-/, "") : raw;
    const parsed = decimalScale > 0 ? parseVndDecimal(body, decimalScale) : parseVnd(body);
    if (!Number.isFinite(parsed)) return decimalScale > 0 ? Number.NaN : 0;
    return allowNegative ? withTypedSign(raw, parsed) : parsed;
  };

  useLayoutEffect(() => {
    const digits = caretDigits.current;
    caretDigits.current = null;
    if (digits !== null && inputRef.current) {
      const caret = caretAfterDigits(text, digits);
      inputRef.current.setSelectionRange(caret, caret);
    }
  }, [text]);
  return (
    <Input
      ref={inputRef}
      id={id}
      aria-label={ariaLabel}
      aria-invalid={ariaInvalid}
      aria-describedby={ariaDescribedBy}
      disabled={disabled}
      inputMode={decimalScale > 0 ? "decimal" : "numeric"}
      className={cn("text-right tabular-nums", className)}
      data-testid={testId}
      placeholder={placeholder}
      value={text}
      onFocus={() => setFocused(true)}
      onChange={(e) => {
        const raw = e.target.value;
        const grouped = groupWhileTyping(raw);
        if (grouped !== raw) {
          caretDigits.current = raw
            .slice(0, e.target.selectionStart ?? raw.length)
            .replace(/\D/g, "").length;
        }
        setText(grouped);
        onChange(read(grouped));
      }}
      onBlur={() => {
        setFocused(false);
        const parsed = read(text);
        setText(display(parsed));
        onChange(parsed);
      }}
    />
  );
};
