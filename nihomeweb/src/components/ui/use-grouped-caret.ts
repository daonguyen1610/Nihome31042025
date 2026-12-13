import { useRef } from "react";

import { groupedCaret } from "@/lib/numberFormat";

/** Keeps the caret on the same character when grouping rewrites the typed text. */
export function useGroupedCaret() {
  const inputRef = useRef<HTMLInputElement>(null);

  const keepCaret = (previous: string, raw: string, grouped: string, caret: number | null) => {
    if (grouped === raw) return;
    const at = caret ?? raw.length;
    // A refused keystroke changes nothing, so the caret stays where it was.
    const refused = grouped === previous && raw.length > previous.length;
    const next = refused ? at - (raw.length - previous.length) : groupedCaret(raw, grouped, at);
    // After React has written the value, also when it only put the old text back.
    queueMicrotask(() => inputRef.current?.setSelectionRange(next, next));
  };

  return { inputRef, keepCaret };
}
