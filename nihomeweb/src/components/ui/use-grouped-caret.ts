import { useLayoutEffect, useRef } from "react";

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

/** Keeps the caret on the same digit when grouping rewrites the typed text. */
export function useGroupedCaret(text: string) {
  const inputRef = useRef<HTMLInputElement>(null);
  const caretDigits = useRef<number | null>(null);

  useLayoutEffect(() => {
    const digits = caretDigits.current;
    caretDigits.current = null;
    if (digits !== null && inputRef.current) {
      const caret = caretAfterDigits(text, digits);
      inputRef.current.setSelectionRange(caret, caret);
    }
  }, [text]);

  const keepCaret = (raw: string, grouped: string, caret: number | null) => {
    caretDigits.current =
      grouped === raw ? null : raw.slice(0, caret ?? raw.length).replace(/\D/g, "").length;
  };

  return { inputRef, keepCaret };
}
