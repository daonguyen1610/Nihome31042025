import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, expect, it, vi } from "vitest";
import { adminApi } from "@/services/adminApi";
import { OperationalProjectQuickCreate } from "./OperationalProjectQuickCreate";

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key, lang: "en" }) }));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));
vi.mock("@/hooks/useUiError", () => ({ useUiError: () => () => "error" }));
vi.mock("@/hooks/useResponsibleOptions", () => ({ useResponsibleOptions: () => [] }));
vi.mock("@/components/ui/searchable-select", () => ({
  SearchableSelect: ({ onChange }: { onChange: (value: string) => void }) => (
    <button type="button" onClick={() => onChange("7")}>
      pick manager
    </button>
  ),
}));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

// The server numbers the record in the year it is saved, not the year the form opened.
it.each([
  ["", null],
  ["ABC-1", "ABC-1"],
])("sends a code only when the user typed one (%s)", async (typed, sent) => {
  vi.spyOn(adminApi, "suggestOperationalProjectCode").mockResolvedValue({
    data: { code: "PJ-2026-009" },
  } as never);
  const create = vi
    .spyOn(adminApi, "createOperationalProject")
    .mockResolvedValue({ data: {} } as never);
  const user = userEvent.setup();
  render(
    <OperationalProjectQuickCreate customerId={1} suggestedName="Tower" onCreated={vi.fn()} />,
  );

  await user.click(screen.getByTestId("opportunity-project-quick-create"));
  const code = await screen.findByDisplayValue("PJ-2026-009");
  if (typed) {
    await user.clear(code);
    await user.type(code, typed);
  }
  await user.click(screen.getByText("pick manager"));
  await user.click(screen.getByText("opportunities.project.quickSubmit"));

  expect(create).toHaveBeenCalledWith(expect.objectContaining({ code: sent }));
});
