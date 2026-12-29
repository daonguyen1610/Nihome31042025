import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, expect, it, vi } from "vitest";
import { MoneyInput } from "./money-input";

afterEach(cleanup);

it("does not multiply by ten when a digit is typed in front of a shown zero", () => {
  const onChange = vi.fn();
  render(<MoneyInput aria-label="amount" value={0} showZero onChange={onChange} />);
  const input = screen.getByLabelText<HTMLInputElement>("amount");

  fireEvent.focus(input);
  fireEvent.input(input, { inputType: "insertText", data: "5", target: { value: "50" } });
  expect(input.value).toBe("5");
  expect(onChange).toHaveBeenLastCalledWith(5);
});

it("keeps a whole value set at once over a shown zero", () => {
  const onChange = vi.fn();
  render(<MoneyInput aria-label="amount" value={0} showZero onChange={onChange} />);
  const input = screen.getByLabelText<HTMLInputElement>("amount");

  fireEvent.focus(input);
  fireEvent.input(input, { inputType: "insertText", data: "20", target: { value: "20" } });
  expect(input.value).toBe("20");
  fireEvent.input(input, { inputType: "insertText", data: "50", target: { value: "50" } });
  expect(input.value).toBe("50");
  expect(onChange).toHaveBeenLastCalledWith(50);
});

it("keeps the trailing zero when pasting over a shown zero", () => {
  const onChange = vi.fn();
  render(<MoneyInput aria-label="amount" value={0} showZero onChange={onChange} />);
  const input = screen.getByLabelText<HTMLInputElement>("amount");

  fireEvent.focus(input);
  fireEvent.input(input, { inputType: "insertFromPaste", target: { value: "50" } });
  expect(input.value).toBe("50");
  expect(onChange).toHaveBeenLastCalledWith(50);
});
