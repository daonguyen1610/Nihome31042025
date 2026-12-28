import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, expect, it, vi } from "vitest";
import { adminApi, type ConstructionQsBatchResponse } from "@/services/adminApi";
import { QsBatchApprovalActions } from "./QsBatchApprovalActions";

vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("@/hooks/useOnBehalfDecisions", () => ({ useOnBehalfDecisions: () => () => null }));
vi.mock("./ConstructionReviewActions", () => ({ ConstructionReviewActions: () => null }));
vi.mock("@/services/adminApi", () => ({
  adminApi: {
    withdrawConstructionQsBatch: vi.fn(),
    takeOverConstructionQsBatch: vi.fn(),
    recordQsOwnerDispatch: vi.fn(),
  },
}));

afterEach(cleanup);

it.each([
  ["withdraw", "takeOver", adminApi.withdrawConstructionQsBatch],
  ["takeOver", "withdraw", adminApi.takeOverConstructionQsBatch],
] as const)("requires a reason for %s and hides %s", async (action, hidden, save) => {
  const row = {
    id: 7,
    rowVersion: "v1",
    status: action === "withdraw" ? "PendingCmReview" : "Draft",
    canWithdraw: action === "withdraw",
    canTakeOver: action === "takeOver",
  } as ConstructionQsBatchResponse;
  const onChanged = vi.fn();
  render(
    <QsBatchApprovalActions projectId={3} row={row} canSubmit={false} onChanged={onChanged} />,
  );

  const name = `construction.qs.approval.${action}`;
  expect(screen.queryByRole("button", { name: `construction.qs.approval.${hidden}` })).toBeNull();
  await userEvent.click(screen.getByRole("button", { name }));
  const dialog = within(screen.getByRole("dialog"));
  const reason = dialog.getByRole("textbox");
  const confirm = dialog.getByRole("button", { name });
  await userEvent.type(reason, "  ");
  expect(confirm.hasAttribute("disabled")).toBe(true);
  await userEvent.type(reason, "Reassigned ");
  await userEvent.click(confirm);
  expect(save).toHaveBeenCalledWith(3, 7, "v1", "Reassigned");
  expect(onChanged).toHaveBeenCalledTimes(1);
});
