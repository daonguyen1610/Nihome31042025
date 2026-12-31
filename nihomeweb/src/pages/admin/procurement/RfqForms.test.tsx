import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { RfqDraftForm } from "./RfqForms";

vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

afterEach(cleanup);

const references = { revisions: [], owners: [], vendors: [], documents: [], tenders: [] };
const tender = { id: 42, code: "TD-42", name: "Nhà máy An Phú" };

it("blocks a new RFQ when the tender filter points to an unavailable tender", () => {
  const onSave = vi.fn();
  const props = { detail: null, references, busy: false, onSave };
  const { rerender } = render(<RfqDraftForm {...props} defaultTenderId={tender.id} />);

  expect(screen.getByText("rfq.tender.unavailable")).toBeTruthy();
  expect(screen.getByRole("button", { name: "rfq.save" }).matches(":disabled")).toBe(true);

  rerender(<RfqDraftForm {...props} />);
  expect(screen.queryByText("rfq.tender.unavailable")).toBeNull();
  expect(screen.getByRole("button", { name: "rfq.save" }).matches(":disabled")).toBe(false);
});

it("keeps the scoped tender selected and blocks the open form if it becomes unavailable", () => {
  const onSave = vi.fn();
  const props = { detail: null, defaultTenderId: tender.id, busy: false, onSave };
  const { rerender } = render(
    <RfqDraftForm {...props} references={{ ...references, tenders: [tender] }} />,
  );

  const select = screen.getByLabelText<HTMLSelectElement>("rfq.tender.source");
  expect(select.value).toBe(String(tender.id));
  expect(select.disabled).toBe(true);

  rerender(<RfqDraftForm {...props} references={references} />);
  expect(screen.getByText("rfq.tender.unavailable")).toBeTruthy();
  expect(screen.getByRole("button", { name: "rfq.save" }).matches(":disabled")).toBe(true);
});
