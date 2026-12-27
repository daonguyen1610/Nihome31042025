import { act, cleanup, render, screen } from "@testing-library/react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import { loadDisplaySettings } from "@/lib/displaySettings";
import ProtectedRoute from "./ProtectedRoute";

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@/lib/session", () => ({
  canRestoreSession: () => false,
  loadTokens: () => null,
  restoreSession: vi.fn(),
}));
vi.mock("@/store", () => ({
  useAppDispatch: () => vi.fn(),
  useAppSelector: () => ({ user: { role: "ADMIN" }, accessToken: "token" }),
}));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

// A form that opened on the default zone would save an unedited time in the wrong one.
it("opens a signed-in page only after the company time zone has loaded", async () => {
  let answer: (value: unknown) => void = () => {};
  vi.spyOn(api, "get").mockReturnValue(new Promise((resolve) => (answer = resolve)) as never);
  const loading = loadDisplaySettings();
  render(
    <MemoryRouter>
      <Routes>
        <Route element={<ProtectedRoute />}>
          <Route path="/" element={<p>the page</p>} />
        </Route>
      </Routes>
    </MemoryRouter>,
  );
  expect(screen.queryByText("the page")).toBeNull();

  await act(async () => {
    answer({ data: { timeZoneId: "Asia/Tokyo" } });
    await loading;
  });
  expect(screen.getByText("the page")).toBeTruthy();
});
