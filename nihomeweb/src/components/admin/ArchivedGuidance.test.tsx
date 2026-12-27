import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";
import { QuoteProgressPanel } from "@/components/admin/QuoteProgressPanel";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "vi" }) };
});

const quote = {
  status: "Approved" as const,
  grandTotal: 810_000_000,
  priceSourceReady: true,
  financeApproved: false,
};

afterEach(cleanup);

describe("an archived record gives no step to take", () => {
  it("tells to restore the quote instead of naming the next action", () => {
    render(<QuoteProgressPanel {...quote} archived />);

    expect(screen.getByText("recordArchive.error.readOnly")).toBeTruthy();
    expect(screen.queryByText(/quotes\.progress\.next\./)).toBeNull();
  });

  it("still names the next action of an active quote", () => {
    render(<QuoteProgressPanel {...quote} />);

    expect(screen.getByText(/quotes\.progress\.next\./)).toBeTruthy();
  });
});
