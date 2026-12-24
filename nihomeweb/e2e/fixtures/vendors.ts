import { APIRequestContext, expect } from "@playwright/test";
import { loginToken, TEST_USERS } from "./auth";

/** A new supplier is quoted or contracted only after the head of Procurement approves it. */
export async function approveVendor<T extends { id: number; rowVersion: string }>(
  api: APIRequestContext,
  vendor: T,
): Promise<T> {
  const token = await loginToken(api, TEST_USERS.procurementManager);
  const response = await api.post(`/api/vendors/${vendor.id}/approve`, {
    headers: { Authorization: `Bearer ${token}` },
    data: { note: "E2E supplier profile checked", rowVersion: vendor.rowVersion },
  });
  expect(response.ok(), await response.text()).toBe(true);
  return response.json();
}
