import { cleanup, render, screen, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Link, MemoryRouter, useLocation } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ConstructionRegisterList } from "./ConstructionRegisterList";
import { emptyConstructionListFilters } from "./useConstructionProjectPage";

const { get } = vi.hoisted(() => ({ get: vi.fn() }));
vi.mock("@/lib/api", () => ({ default: { get } }));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});

afterEach(() => {
  cleanup();
  get.mockReset();
});

function Search() {
  return <output aria-label="Query string">{useLocation().search}</output>;
}

function SavedState() {
  return <output aria-label="History state">{JSON.stringify(useLocation().state)}</output>;
}

function renderList(state?: unknown) {
  get.mockResolvedValue({
    data: { items: [], total: 0, page: 1, pageSize: 20, statusOptions: ["Confirmed", "Closed"] },
  });
  render(
    <MemoryRouter
      initialEntries={[{ pathname: "/hse", search: "?browse=1&status=Confirmed", state }]}
    >
      <ConstructionRegisterList register="hse" />
      <Link to="/hse?browse=1">sidebar</Link>
      <Link to="/hse?browse=1&status=Closed">closed</Link>
      <Search />
      <SavedState />
    </MemoryRouter>,
  );
}

function expectStatus(status: string | undefined) {
  expect(get).toHaveBeenLastCalledWith(
    "/construction/registers/hse",
    expect.objectContaining({ params: expect.objectContaining({ status }) }),
  );
}

it("filters the register by the URL status and shows the selected status", async () => {
  renderList();

  expectStatus("Confirmed");
  await userEvent.click(screen.getByRole("button", { name: /list\.filters/ }));
  expect((await screen.findByRole("combobox", { name: "common.status" })).textContent).toBe(
    "hse.status.Confirmed",
  );
});

it("uses restored filters ahead of the URL status", async () => {
  renderList({
    constructionList: {
      register: "hse",
      filters: { ...emptyConstructionListFilters, status: "Closed" },
      page: 1,
    },
  });

  expectStatus("Closed");
  await screen.findByText("construction.common.emptyFiltered");
});

it("clears the status from the URL and subsequent register requests", async () => {
  renderList();

  await userEvent.click(screen.getByRole("button", { name: "common.clearFilters" }));

  expect((await screen.findByText("?browse=1")).textContent).toBe("?browse=1");
  await waitFor(() => expectStatus(undefined));
  await screen.findByText("common.noResults");
});

it("follows the status in the URL when the location changes on the same page", async () => {
  renderList();
  await screen.findByText("construction.common.emptyFiltered");

  await userEvent.click(screen.getByRole("link", { name: "closed" }));
  await waitFor(() => expectStatus("Closed"));

  await userEvent.click(screen.getByRole("link", { name: "sidebar" }));
  await waitFor(() => expectStatus(undefined));
});

it("keeps the other saved filters on the history entry when the status changes", async () => {
  renderList({
    constructionList: {
      register: "hse",
      filters: { ...emptyConstructionListFilters, status: "Confirmed", search: "crane" },
      page: 2,
    },
  });
  await screen.findByText("construction.common.emptyFiltered");

  // jsdom has neither of the two methods Radix Select calls.
  Element.prototype.hasPointerCapture = () => false;
  Element.prototype.scrollIntoView = () => {};
  await userEvent.click(screen.getByRole("button", { name: /list\.filters/ }));
  await userEvent.click(await screen.findByRole("combobox", { name: "common.status" }));
  await userEvent.click(await screen.findByRole("option", { name: "hse.status.Closed" }));

  await waitFor(() => expectStatus("Closed"));
  const state = JSON.parse(screen.getByLabelText("History state").textContent ?? "null");
  expect(state.constructionList.filters).toMatchObject({ search: "crane", status: "Closed" });
});
