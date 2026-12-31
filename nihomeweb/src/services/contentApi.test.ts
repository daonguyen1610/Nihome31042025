import { expect, it, vi } from "vitest";
import api from "@/lib/api";
import { contentApi } from "./contentApi";

vi.mock("@/lib/api", () => ({ default: { get: vi.fn() } }));

it("retries the public job positions request once after a failed refresh", async () => {
  const response = { data: [] };
  const get = vi.mocked(api.get);
  get.mockRejectedValueOnce(new Error("Session refresh failed")).mockResolvedValueOnce(response);

  await expect(contentApi.getJobPositions("en")).resolves.toBe(response);
  expect(get.mock.calls).toEqual([["/job-positions?lang=en"], ["/job-positions?lang=en"]]);
});
