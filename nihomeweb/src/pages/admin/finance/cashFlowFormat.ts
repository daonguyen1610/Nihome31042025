import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { groupNumber } from "@/lib/numberFormat";

/** A converted total. Always VND, whatever the display currency: the server used the stored rates. */
export const vnd = (value: number | null | undefined): string =>
  value == null ? "—" : `${groupNumber(value)} ₫`;

/** The record behind a money line, or null when this person cannot open it. */
export function cashSourceLink(
  line: { kind: string; sourceId: number; sourceCode: string; contractId: number },
  projectId: number | null,
  has: (code: string) => boolean,
): string | null {
  if (line.kind.startsWith("ReceiptFine"))
    return projectId && has(ADMIN_PERMS.constructionHse)
      ? `/admin/construction/hse?projectId=${projectId}&violationId=${line.sourceId}`
      : null;
  if (line.kind.startsWith("Receipt")) {
    if (
      !has(ADMIN_PERMS.contracts) ||
      !(has(ADMIN_PERMS.financePayments) || has(ADMIN_PERMS.financeCashFlow))
    )
      return null;
    const target =
      line.kind === "ReceiptReversal" ? `reversal-${line.sourceId}` : `receipt-${line.sourceId}`;
    return `/admin/contracts/${line.contractId}?tab=schedule&receipt=${target}`;
  }
  return has(ADMIN_PERMS.financePayments)
    ? `/admin/finance-control?tab=payments&request=${encodeURIComponent(line.sourceCode)}`
    : null;
}
