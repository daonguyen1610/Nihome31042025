import * as React from "react";
import { useGroupedCaret } from "@/components/ui/use-grouped-caret";
import { groupNumber, groupTyped, readTyped } from "@/lib/numberFormat";

/** Does the typed text still stand for the value the owner holds? */
const standsFor = (typed: string, value: unknown): boolean =>
  typed === "" ? groupNumber(value) === "" : Number(typed) === Number(value);

/**
 * A number field that groups thousands as the user types and always uses a dot for
 * decimals, which a native number input cannot do. It is used like one: `onChange`
 * receives a plain number string, and `min`, `max` and `step` still block submit.
 */
export const NumberInput = React.forwardRef<HTMLInputElement, React.ComponentProps<"input">>(
  ({ value, onChange, onFocus, onBlur, min, max, step, inputMode, ...props }, forwardedRef) => {
    const allowNegative = min === undefined || Number(min) < 0;
    const [focused, setFocused] = React.useState(false);
    const [typed, setTyped] = React.useState(() => groupNumber(value));
    // While focused, keep what was typed ("12.", "0.50") unless the owner changed the number.
    const keep =
      value === undefined || (focused && standsFor(readTyped(typed, allowNegative), value));
    const text = keep ? typed : groupNumber(value);
    const { inputRef, keepCaret } = useGroupedCaret();
    React.useImperativeHandle(forwardedRef, () => inputRef.current as HTMLInputElement);

    React.useEffect(() => {
      // A detached native input supplies the browser's own range and step messages.
      const probe = document.createElement("input");
      probe.type = "number";
      Object.entries({ min, max, step }).forEach(([name, limit]) => {
        if (limit !== undefined) probe.setAttribute(name, String(limit));
      });
      probe.value = readTyped(text, allowNegative);
      inputRef.current?.setCustomValidity(probe.validationMessage);
    }, [text, min, max, step, allowNegative, inputRef]);

    return (
      <input
        {...props}
        ref={inputRef}
        type="text"
        inputMode={inputMode ?? "decimal"}
        value={text}
        onFocus={(event) => {
          setTyped(groupNumber(value));
          setFocused(true);
          onFocus?.(event);
        }}
        onBlur={(event) => {
          setFocused(false);
          onBlur?.(event);
        }}
        onChange={(event) => {
          const raw = event.target.value;
          if (/[^\d.,\s-]/.test(raw)) return;
          const grouped = groupTyped(text, raw, 20, allowNegative);
          keepCaret(text, raw, grouped, event.target.selectionStart);
          setTyped(grouped);
          const target = {
            value: readTyped(grouped, allowNegative),
            id: event.target.id,
            name: event.target.name,
          } as HTMLInputElement;
          onChange?.({ ...event, target, currentTarget: target });
        }}
      />
    );
  },
);
NumberInput.displayName = "NumberInput";
