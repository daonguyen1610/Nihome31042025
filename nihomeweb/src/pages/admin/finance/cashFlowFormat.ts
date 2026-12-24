import { groupNumber } from "@/lib/numberFormat";

/** A converted total. Always VND, whatever the display currency: the server used the stored rates. */
export const vnd = (value: number | null | undefined): string =>
  value == null ? "—" : `${groupNumber(value)} ₫`;
