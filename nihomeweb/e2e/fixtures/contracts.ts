import { expect, type APIRequestContext } from "@playwright/test";
import { loginToken, TEST_USERS } from "./auth";
import { seededUserById } from "./seededUsers";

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
  const admin = { Authorization: `Bearer ${await loginToken(api, TEST_USERS.superAdmin)}` };
  const chainResponse = await api.get(`/api/contracts/${contractId}/review-chain`, { headers });
  expect(chainResponse.status(), await chainResponse.text()).toBe(200);
  const chain = (await chainResponse.json()) as {
    steps: { everyoneApproves: boolean; candidates: { id: number }[] }[];
    reviewers: { id: number }[];
  };
  // Pick seeded accounts: other tests create users whose password is not known.
  const approverUserIds: number[] = [];
  // Everyone on an everyone-approves step decides it, so they cannot also be picked for another step.
  const decidingEveryone = new Set(
    chain.steps
      .filter((step) => step.everyoneApproves)
      .flatMap((step) => step.candidates.map((c) => c.id)),
  );
  // A person decides one step only, so each step takes the first seeded person not yet used.
  const firstSeeded = async (people: { id: number }[]) => {
    for (const person of people)
      if (
        !approverUserIds.includes(person.id) &&
        !decidingEveryone.has(person.id) &&
        (await seededUserById(api, admin, person.id))
      )
        return person.id;
    return undefined;
  };
  for (const step of chain.steps) {
    if (step.everyoneApproves) {
      // Everyone holding the permission approves, so the fixture must be able to sign in as each of them.
      for (const candidate of step.candidates)
        expect(
          await seededUserById(api, admin, candidate.id),
          `user ${candidate.id} must approve an everyone-approves step but is not a seeded account`,
        ).toBeDefined();
      continue;
    }
    const chosen = await firstSeeded(step.candidates);
    expect(chosen, "each review step needs a seeded approver").toBeDefined();
    approverUserIds.push(chosen!);
  }
  // With no configured workflow, tag one seeded reviewer so the review has a step.
  const reviewerUserIds: number[] = [];
  if (chain.steps.length === 0) {
    const reviewer = await firstSeeded(chain.reviewers);
    expect(reviewer, "a seeded account must be able to review the contract").toBeDefined();
    reviewerUserIds.push(reviewer!);
  }
  const current = await (await api.get(`/api/contracts/${contractId}`, { headers })).json();
  const submitted = await api.post(`/api/contracts/${contractId}/review/submit`, {
    headers,
    data: { rowVersion: current.rowVersion, approverUserIds, reviewerUserIds },
  });
  expect(submitted.status(), await submitted.text()).toBe(200);
  let contract = await submitted.json();
  while (contract.status === "UnderReview") {
    const step = contract.reviewSteps[contract.reviewStepIndex] as { approverUserId: number };
    const approver = await seededUserById(api, admin, step.approverUserId);
    expect(approver, "the current review step needs a seeded approver").toBeDefined();
    const approverHeaders = { Authorization: `Bearer ${await loginToken(api, approver!)}` };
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
