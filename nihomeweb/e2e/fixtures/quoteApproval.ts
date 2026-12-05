import { expect, type APIRequestContext } from "@playwright/test";

type Quote = { id: number; rowVersion: string; status: string };

/**
 * Submit with the exact rendered email that the selected approvers will receive, then approve step
 * by step. `approverHeaders[i]` signs in the person chosen for step i of the default quote chain.
 */
export async function submitAndApproveQuote(
  api: APIRequestContext,
  senderHeaders: Record<string, string>,
  approverHeaders: Record<string, string>[],
  quoteId: number,
  rowVersion: string,
): Promise<Quote> {
  const chainResponse = await api.get(`/api/quotes/${quoteId}/approval-chain`, {
    headers: senderHeaders,
  });
  expect(chainResponse.status(), await chainResponse.text()).toBe(200);
  const chain = (await chainResponse.json()) as { candidates: { id: number }[] }[];
  expect(chain, "one approver per step of the default chain").toHaveLength(approverHeaders.length);
  const approverUserIds: number[] = [];
  for (const [index, headers] of approverHeaders.entries()) {
    const me = await api.get("/api/users/me", { headers });
    expect(me.status(), await me.text()).toBe(200);
    const id = ((await me.json()) as { id: number }).id;
    expect(
      chain[index].candidates.some((candidate) => candidate.id === id),
      `approver ${index + 1} must be an eligible candidate of step ${index + 1}`,
    ).toBe(true);
    approverUserIds.push(id);
  }

  const preview = await api.post(`/api/quotes/${quoteId}/approval-email-preview`, {
    headers: senderHeaders,
    data: { approverUserIds, rowVersion },
  });
  expect(preview.status(), await preview.text()).toBe(200);
  const { previewToken } = (await preview.json()) as { previewToken: string };
  const submitted = await api.post(`/api/quotes/${quoteId}/submit`, {
    headers: senderHeaders,
    data: { approverUserIds, previewToken, rowVersion },
  });
  expect(submitted.status(), await submitted.text()).toBe(200);
  const pending = (await submitted.json()) as Quote;
  expect(pending.status).toBe("PendingApproval");
  await expect
    .poll(
      async () => {
        const response = await api.get(`/api/quotes/${quoteId}`, { headers: senderHeaders });
        expect(response.status(), await response.text()).toBe(200);
        return ((await response.json()) as { approvalEmailStatus: string }).approvalEmailStatus;
      },
      { timeout: 25_000 },
    )
    .toBe("Sent");

  let result = pending;
  for (const headers of approverHeaders) {
    const approved = await api.post(`/api/quotes/${quoteId}/approve`, {
      headers,
      data: { rowVersion: result.rowVersion },
    });
    expect(approved.status(), await approved.text()).toBe(200);
    result = (await approved.json()) as Quote;
  }
  expect(result.status).toBe("Approved");
  return result;
}
