import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, expect, it, vi } from "vitest";
import { editorRow, lineFeedbackId, MaterialSampleLinesEditor } from "./MaterialSampleLinesEditor";

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({ t: (key: string) => key }),
}));

afterEach(cleanup);

it("only mounts BOQ checkboxes on the open line", async () => {
  const user = userEvent.setup();
  const rows = Array.from({ length: 3 }, () => editorRow());
  const options = Array.from({ length: 3 }, (_, index) => ({
    id: index + 1,
    itemCode: `BOQ-${String(index + 1).padStart(3, "0")}`,
    description: index === 0 ? "Đá granite" : "Concrete",
    unit: "m²",
  }));
  const errorId = lineFeedbackId(rows[1].key, "boqLineIds");
  const onChange = vi.fn();
  const { container, rerender } = render(
    <MaterialSampleLinesEditor
      item={null}
      rows={rows}
      options={options}
      error={null}
      onChange={onChange}
    />,
  );
  expect(container.querySelectorAll('[role="checkbox"]')).toHaveLength(0);
  const [firstPicker, secondPicker] = screen.getAllByRole("button", {
    name: "materialSamples.boqPicker.choose",
  });
  firstPicker.focus();
  await user.keyboard("{Enter}{Tab}");
  const search = screen.getByRole("searchbox");
  expect(document.activeElement).toBe(search);
  expect(container.querySelectorAll('[role="checkbox"]')).toHaveLength(3);
  await user.type(search, "no match");
  expect(screen.queryByRole("checkbox")).toBeNull();
  await user.clear(search);
  await user.type(search, "boq-001");
  expect(screen.getAllByRole("checkbox")).toHaveLength(1);
  await user.clear(search);
  await user.type(search, "da granite");
  await user.keyboard("{Tab}[Space]");

  const updated = onChange.mock.lastCall?.[0];
  expect(updated?.[0].input.boqLineIds).toEqual(["1"]);
  rerender(
    <MaterialSampleLinesEditor
      item={null}
      rows={updated}
      options={options}
      error={{ id: errorId, message: "BOQ error" }}
      onChange={onChange}
    />,
  );
  const feedbackTarget = document.getElementById(errorId)!;
  feedbackTarget.focus();
  expect(document.activeElement).toBe(feedbackTarget);
  expect(within(feedbackTarget).getByRole("alert").textContent).toBe("BOQ error");

  await user.click(secondPicker);
  expect(firstPicker.getAttribute("aria-expanded")).toBe("false");
  expect(firstPicker.parentElement?.textContent).toContain("BOQ-001");
  expect(feedbackTarget.querySelectorAll('[role="checkbox"]')).toHaveLength(3);
  expect(container.querySelectorAll('[role="checkbox"]')).toHaveLength(3);
  await user.click(secondPicker);
  expect(container.querySelectorAll('[role="checkbox"]')).toHaveLength(0);
});
