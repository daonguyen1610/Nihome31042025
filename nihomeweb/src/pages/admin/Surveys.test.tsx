import { cleanup, render, screen, waitFor, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { adminApi } from "@/services/adminApi";
import { contentApi } from "@/services/contentApi";
import AdminSurveys from "./Surveys";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: React.ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "vi" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Request failed";
  return { useUiError: () => message };
});
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => true }) }));

const page = <T,>(items: T[]) => ({ data: { items, total: items.length, page: 1, pageSize: 100 } });

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it("asks for the customer first, filters projects, and clears the old project when the customer changes", async () => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      unobserve() {}
      disconnect() {}
    },
  );
  Element.prototype.scrollIntoView = vi.fn();
  vi.spyOn(adminApi, "listSurveys").mockResolvedValue(
    page([]) as Awaited<ReturnType<typeof adminApi.listSurveys>>,
  );
  vi.spyOn(adminApi, "getMasterDataOptions").mockResolvedValue({ data: [] } as Awaited<
    ReturnType<typeof adminApi.getMasterDataOptions>
  >);
  vi.spyOn(contentApi, "getProjects").mockResolvedValue({ data: [] } as Awaited<
    ReturnType<typeof contentApi.getProjects>
  >);
  vi.spyOn(adminApi, "getPeopleDirectory").mockResolvedValue({
    data: { items: [], total: 0 },
  } as Awaited<ReturnType<typeof adminApi.getPeopleDirectory>>);
  vi.spyOn(adminApi, "listOperationalProjects").mockResolvedValue(
    page([
      { id: 10, code: "PJ-10", name: "North site", customerId: 1, customerName: "North" },
      { id: 20, code: "PJ-20", name: "South site", customerId: 2, customerName: "South" },
    ]) as Awaited<ReturnType<typeof adminApi.listOperationalProjects>>,
  );
  vi.spyOn(adminApi, "listOpportunities").mockResolvedValue(
    page([
      {
        id: 100,
        operationalProjectId: 10,
        customerId: 1,
        customerName: "North",
        name: "North deal",
      },
    ]) as Awaited<ReturnType<typeof adminApi.listOpportunities>>,
  );
  const create = vi
    .spyOn(adminApi, "createSurvey")
    .mockResolvedValue({} as Awaited<ReturnType<typeof adminApi.createSurvey>>);

  render(
    <MemoryRouter>
      <AdminSurveys />
    </MemoryRouter>,
  );

  const user = userEvent.setup();
  await user.click((await screen.findAllByRole("button", { name: "surveys.new" }))[0]);
  const dialog = within(await screen.findByRole("dialog"));
  const [customer, project] = dialog.getAllByRole("combobox");
  expect(customer.getAttribute("aria-required")).toBe("true");
  await user.click(customer);
  await user.click(await screen.findByRole("option", { name: "North" }));
  await user.click(project);
  expect(screen.queryByRole("option", { name: /South site/ })).toBeNull();
  await user.click(await screen.findByRole("option", { name: /North site/ }));
  expect(project.textContent).toContain("PJ-10");

  await user.click(customer);
  await user.click(await screen.findByRole("option", { name: "South" }));
  expect(project.textContent).toContain("surveys.form.operationalProjectPlaceholder");
  await user.type(dialog.getByRole("textbox", { name: /surveys.field.location/ }), "South site");
  await user.click(dialog.getByRole("button", { name: "surveys.new" }));
  expect(dialog.getByText("surveys.form.operationalProjectRequired")).toBeTruthy();
  expect(create).not.toHaveBeenCalled();

  await user.click(project);
  expect(screen.queryByRole("option", { name: /North site/ })).toBeNull();
  await user.click(await screen.findByRole("option", { name: /South site/ }));
  await user.click(dialog.getByRole("button", { name: "surveys.new" }));
  await waitFor(() =>
    expect(create).toHaveBeenCalledWith(
      expect.objectContaining({
        operationalProjectId: 20,
        linkedOpportunityId: null,
        surveyorUserId: null,
        participantUserIds: [],
      }),
    ),
  );
  expect(create.mock.calls[0][0]).not.toHaveProperty("customerId");
});
