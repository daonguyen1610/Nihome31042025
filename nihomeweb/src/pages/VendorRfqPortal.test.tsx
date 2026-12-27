import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import type { VendorPortalRfq } from "@/services/rfqApi";
import VendorRfqPortal from "./VendorRfqPortal";

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({ t: (key: string) => key, lang: "en" }),
}));
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Submission failed";
  return { useUiError: () => message };
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
  window.history.replaceState(null, "", "/");
});

it("sends the selected validity day as end of day", async () => {
  const user = userEvent.setup();
  const rfq: VendorPortalRfq = {
    code: "RFQ-01",
    title: "Material request",
    dueAt: "2099-01-02T09:00:00Z",
    currency: "VND",
    vendorName: "Vendor",
    canSubmit: true,
    lines: [{ id: 1, itemCode: "MAT-01", description: "Tile", unit: "box", quantity: 1 }],
    documents: [],
  };
  vi.spyOn(api, "get").mockResolvedValue({ data: rfq });
  const post = vi.spyOn(api, "post").mockResolvedValue({ data: rfq });
  window.history.replaceState(null, "", "/#token=vendor-token");

  render(<VendorRfqPortal />);
  await user.type(await screen.findByLabelText("rfq.field.unitPrice MAT-01"), "100");
  await user.type(screen.getByLabelText("rfq.field.paymentTerms"), "Net 30");
  fireEvent.change(screen.getByLabelText("rfq.field.validity"), {
    target: { value: "2099-01-02" },
  });
  await user.click(screen.getByRole("button", { name: "rfq.portal.submit" }));

  expect(post).toHaveBeenCalledWith(
    "/vendor-rfqs/bids",
    expect.objectContaining({ validUntil: "2099-01-02T23:59:59Z" }),
    expect.objectContaining({ headers: { "X-RFQ-Portal-Token": "vendor-token" } }),
  );
});
