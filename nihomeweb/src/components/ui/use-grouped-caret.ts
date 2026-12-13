import { useRef } from "react";

import { groupedCaret } from "@/lib/numberFormat";

/** Keeps the caret on the same character when grouping rewrites the typed text. */
export function useGroupedCaret() {
  const inputRef = useRef<HTMLInputElement>(null);

  const keepCaret = (raw: string, grouped: string, caret: number | null) => {
    if (grouped === raw) return;
    const next = groupedCaret(raw, grouped, caret ?? raw.length);
    // After React has written the value, also when it only put the old text back.
    queueMicrotask(() => inputRef.current?.setSelectionRange(next, next));
  };

  return { inputRef, keepCaret };
}
