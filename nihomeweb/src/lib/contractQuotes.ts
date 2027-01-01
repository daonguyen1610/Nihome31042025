import { todayIsoDate } from "@/lib/displaySettings";
import type { QuoteMethod, QuoteStatus } from "@/services/adminApi";

/**
 * Quote statuses a customer contract may be raised from or linked to.
 * Mirrors ContractService.ContractReadyQuoteStatuses on the server.
 */
export const CONTRACT_READY_QUOTE_STATUSES: readonly QuoteStatus[] = [
  "Approved",
  "SentToCustomer",
  "CustomerApproved",
];

/** A quote is valid through its `validUntil` day, as the server checks it. */
export const isContractReadyQuote = (quote: {
  status: QuoteStatus;
  method?: QuoteMethod;
  operationalProjectId?: number | null;
  validUntil: string | null;
}): boolean =>
  (quote.method === "File"
    ? quote.status === "Approved" && quote.operationalProjectId != null
    : CONTRACT_READY_QUOTE_STATUSES.includes(quote.status)) &&
  (quote.status === "CustomerApproved" ||
    (quote.validUntil != null && quote.validUntil.slice(0, 10) >= todayIsoDate()));
