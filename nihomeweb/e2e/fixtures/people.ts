import type { Locator, Page } from "@playwright/test";

/** Match the person's label while preserving the role/department description. */
export function personOption(page: Page, name: string) {
  return page
    .locator('[data-people-picker="true"][data-state="open"] [cmdk-list]')
    .getByRole("option")
    .filter({ has: page.getByText(name, { exact: true }) });
}

/** The legal setup preselects nobody: pick the lead, then each new permit's doer and approver. */
export async function pickLegalPeople(
  page: Page,
  lead: string | null,
  assignee: string,
  approver: string,
) {
  const dialog = page.getByRole("dialog");
  const pick = async (box: Locator, name: string) => {
    await box.click();
    await personOption(page, name).click();
  };
  const boxes = (name: RegExp) => dialog.getByRole("combobox", { name });
  if (lead) await pick(boxes(/Chủ trì Pháp lý|Legal lead/), lead);
  const assignees = boxes(/Người thực hiện|Assignee/);
  await assignees.first().waitFor();
  for (const box of await assignees.all()) await pick(box, assignee);
  for (const box of await boxes(/Người duyệt|Approver/).all()) await pick(box, approver);
}

/** Open a "who is responsible" list and pick the first person it offers. */
export async function pickFirstPerson(page: Page, box: Locator) {
  await box.click();
  await page.locator('[cmdk-list] [role="option"]').first().click();
  // The list fades out; wait so the next dialog or search box lookup sees one match.
  await page.locator("[cmdk-list]").waitFor({ state: "detached" });
}
