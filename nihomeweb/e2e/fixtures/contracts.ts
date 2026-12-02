import { expect, type APIRequestContext } from "@playwright/test";
import { TEST_USERS } from "./auth";

export async function uploadSignedContractScan(
  api: APIRequestContext,
  headers: Record<string, string>,
  contractId: number,
): Promise<number> {
  const response = await api.post(`/api/contracts/${contractId}/attachments`, {
    headers,
    multipart: {
      kind: "SignedScan",
      file: {
        name: "NICON-hop-dong-da-ky.pdf",
        mimeType: "application/pdf",
        buffer: Buffer.from("%PDF-1.4\nNICON signed contract fixture\n%%EOF"),
      },
    },
  });
  expect(response.status(), await response.text()).toBe(201);
  return (await response.json()).id as number;
}

// Every seeded account shares the password in TEST_USERS (Data/DbSeeder.cs).
async function tokenFor(api: APIRequestContext, phoneNumber: string): Promise<string> {
  const response = await api.post("/api/auth/login", {
    data: { phoneNumber, password: TEST_USERS.superAdmin.password },
  });
  expect(response.status(), await response.text()).toBe(200);
  return (await response.json()).accessToken as string;
}

/**
 * Sends a draft sale contract through the internal review and approves every step, so a test
 * can sign it. A sale contract is signed only after the review approves (NICON approval
 * matrix). Picks the first eligible person for each step. Returns the new row version.
 */
export async function approveContractReview(
  api: APIRequestContext,
  headers: Record<string, string>,
  contractId: number,
): Promise<string> {
  const admin = {
    Authorization: `Bearer ${await tokenFor(api, TEST_USERS.superAdmin.phoneNumber)}`,
  };
  const chainResponse = await api.get(`/api/contracts/${contractId}/review-chain`, { headers });
  expect(chainResponse.status(), await chainResponse.text()).toBe(200);
  const chain = (await chainResponse.json()) as {
    steps: { everyoneApproves: boolean; candidates: { id: number }[] }[];
    reviewers: { id: number }[];
  };
  // Pick a seeded account for each step: other tests create users whose password is not known.
  const seededPhones = new Set<string>(Object.values(TEST_USERS).map((user) => user.phoneNumber));
  const phoneOf = async (userId: number): Promise<string> =>
    (await (await api.get(`/api/users/${userId}`, { headers: admin })).json())
      .phoneNumber as string;
  const approverUserIds: number[] = [];
  for (const step of chain.steps.filter((item) => !item.everyoneApproves)) {
    let chosen: number | undefined;
    for (const candidate of step.candidates) {
      if (seededPhones.has(await phoneOf(candidate.id))) {
        chosen = candidate.id;
        break;
      }
    }
    expect(chosen, "each review step needs a seeded approver").toBeDefined();
    approverUserIds.push(chosen!);
  }
  // With no configured workflow, tag one reviewer so the review has a step.
  const reviewerUserIds = chain.steps.length === 0 ? [chain.reviewers[0].id] : [];
  const current = await (await api.get(`/api/contracts/${contractId}`, { headers })).json();
  const submitted = await api.post(`/api/contracts/${contractId}/review/submit`, {
    headers,
    data: { rowVersion: current.rowVersion, approverUserIds, reviewerUserIds },
  });
  expect(submitted.status(), await submitted.text()).toBe(200);
  let contract = await submitted.json();
  while (contract.status === "UnderReview") {
    const step = contract.reviewSteps[contract.reviewStepIndex] as { approverUserId: number };
    const user = await (
      await api.get(`/api/users/${step.approverUserId}`, { headers: admin })
    ).json();
    const approverHeaders = {
      Authorization: `Bearer ${await tokenFor(api, user.phoneNumber as string)}`,
    };
    const approved = await api.post(`/api/contracts/${contractId}/review/approve`, {
      headers: approverHeaders,
      data: { rowVersion: contract.rowVersion },
    });
    expect(approved.status(), await approved.text()).toBe(200);
    contract = await approved.json();
  }
  expect(contract.status).toBe("Approved");
  return contract.rowVersion as string;
}
