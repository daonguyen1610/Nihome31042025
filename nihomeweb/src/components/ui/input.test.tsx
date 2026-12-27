import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { applyDisplaySettings } from "@/lib/displaySettings";
import { Input } from "./input";

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));

afterEach(() => {
  cleanup();
  applyDisplaySettings({ timeZoneId: "Asia/Ho_Chi_Minh" });
});

it("says so when the typed time does not exist in the company time zone", () => {
  applyDisplaySettings({ timeZoneId: "America/New_York" });
  const onChange = vi.fn();
  render(<Input aria-label="when" type="datetime-local" onChange={onChange} />);
  const input = screen.getByLabelText<HTMLInputElement>("when");

  fireEvent.change(input, { target: { value: "2026-03-08T02:30" } });
  expect(input.validationMessage).toBe("common.validation.skippedTime");

  fireEvent.change(input, { target: { value: "2026-03-08T03:30" } });
  expect(input.validationMessage).toBe("");
  expect(onChange).toHaveBeenCalledTimes(2);
});
