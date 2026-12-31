import { useCallback, useEffect, useState } from "react";
import { Input } from "@/components/ui/input";
import { useGroupedCaret } from "@/components/ui/use-grouped-caret";
import { groupTyped, parseVnd, parseVndDecimal, withTypedSign } from "@/lib/numberFormat";
import { formatNumber } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";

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
  const { inputRef, keepCaret } = useGroupedCaret();

  useEffect(() => {
    if (focused) return;
    setText(display(value));
  }, [value, focused, display]);

  // Existing integer-currency fields retain their established 0 fallback.
  // Decimal-aware fields preserve NaN so the quote validator can reject an
  // unreadable BOQ price instead of silently changing it to zero.
  const read = (raw: string): number => {
    // The parsers read digits only, so a typed minus sign is applied afterwards.
    // A separator still waiting for its decimals must not read as unreadable.
    const body = (allowNegative ? raw.replace(/^\s*-/, "") : raw).replace(/[.,]$/, "");
    const parsed = decimalScale > 0 ? parseVndDecimal(body, decimalScale) : parseVnd(body);
    if (!Number.isFinite(parsed)) return decimalScale > 0 ? Number.NaN : 0;
    return allowNegative ? withTypedSign(raw, parsed) : parsed;
  };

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
        // A digit typed in front of a shown zero replaces it: "50" there would mean ten times more.
        // Only a single keystroke: a paste or a whole value set at once stays as given.
        const { inputType, data } = e.nativeEvent as InputEvent;
        const keystroke = inputType === "insertText" && data?.length === 1;
        const replaceZero = keystroke && text === "0" && /^[1-9]0$/.test(e.target.value);
        const raw = replaceZero ? e.target.value[0] : e.target.value;
        // Grouping while typing keeps the amount readable (1000 shows as 1,000).
        const grouped = groupTyped(text, raw, decimalScale, allowNegative);
        keepCaret(text, raw, grouped, e.target.selectionStart);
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
