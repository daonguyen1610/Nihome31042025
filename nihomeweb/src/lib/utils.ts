import { clsx, type ClassValue } from "clsx";
import type { KeyboardEvent } from "react";
import { twMerge } from "tailwind-merge";

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}

/** Lowercase + strip Vietnamese diacritics for accent-insensitive search. */
export function normalizeSearch(value: string | null | undefined): string {
  if (!value) return "";
  return value
    .toString()
    .toLowerCase()
    .normalize("NFD")
    .replace(/[\u0300-\u036f]/g, "")
    .replace(/đ/g, "d");
}

/** True when haystack contains needle (both diacritic-insensitive). Empty needle returns true. */
export function matchesSearch(haystack: string | null | undefined, needle: string): boolean {
  const n = normalizeSearch(needle);
  if (!n) return true;
  return normalizeSearch(haystack).includes(n);
}

/**
 * True while an input method editor (Chinese, Japanese, Korean) is converting text. Its confirming
 * Enter must not submit: Chrome and Firefox set isComposing, and Safari reports keyCode 229.
 */
export function isImeComposing(e: KeyboardEvent<HTMLElement>) {
  return e.nativeEvent.isComposing || e.keyCode === 229;
}

/** Click and keyboard (Enter/Space) props for a table row or list item that opens a record. */
export function rowAction(open: () => void) {
  return {
    tabIndex: 0,
    onClick: open,
    onKeyDown: (e: KeyboardEvent<HTMLElement>) => {
      // Keys pressed on buttons or inputs inside the row keep their own behaviour.
      if (e.target !== e.currentTarget || (e.key !== "Enter" && e.key !== " ")) return;
      e.preventDefault();
      open();
    },
  };
}
