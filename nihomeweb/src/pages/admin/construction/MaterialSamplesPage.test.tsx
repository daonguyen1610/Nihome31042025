import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import type { MaterialSample } from "@/services/materialSamplesApi";
import { MaterialSamplesPage } from "./MaterialSamplesPage";

HTMLElement.prototype.scrollIntoView = vi.fn();

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({ t: (key: string) => key, lang: "en" }),
}));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: () => true }),
}));
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Invalid material code";
  return { useUiError: () => message };
});
vi.mock("@/components/ui/confirmation", () => ({ useConfirm: () => vi.fn() }));
vi.mock("./ConstructionWorkspaceShell", () => ({
  ConstructionWorkspaceShell: ({
    recordView,
  }: Pick<
    React.ComponentProps<typeof import("./ConstructionWorkspaceShell").ConstructionWorkspaceShell>,
    "recordView"
  >) =>
    recordView?.(
      { projectId: 1, closed: false, browse: false, designProjectId: null, designProjects: [] },
      "Project 1",
    ),
}));

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

const line = {
  id: 11,
  lineNumber: 1,
  name: "Granite",
  materialCode: null,
  specification: "",
  brand: "",
  origin: "",
  supplier: "",
  usageLocation: "",
  note: null,
  contractStartDate: null,
  plannedSubmitDate: "2026-01-01",
};
const draft: MaterialSample = {
  id: 1,
  operationalProjectId: 1,
  number: 1,
  code: "MV-01",
  summary: line.name,
  lineCount: 1,
  needByDate: "2099-01-01",
  status: "Draft",
  lateDays: 0,
  daysUntilReply: null,
  cancelReason: null,
  cancelledAt: null,
  createdByUserId: 1,
  createdByName: "Site staff",
  createdAt: "2026-01-01",
  updatedAt: "2026-01-01",
  rowVersion: "version",
  lines: [{ ...line, boqLines: [] }],
  rounds: [],
};
const pendingLine = { ...line, id: 21, boqItemCodes: "", result: null, resultComment: null };
const submitted: MaterialSample = {
  ...draft,
  lineCount: 2,
  lines: [...draft.lines, { ...draft.lines[0], id: 12, lineNumber: 2, materialCode: "EXISTING" }],
  status: "Submitted",
  rounds: [
    {
      id: 1,
      round: 1,
      recipient: "Owner",
      submittedDate: "2026-01-01",
      needByDate: "2099-01-01",
      result: null,
      resultDate: null,
      submittedByName: "Site staff",
      resultRecordedByName: null,
      resultRecordedAt: null,
      files: [],
      confirmation: null,
      lines: [pendingLine, { ...pendingLine, id: 22, lineNumber: 2, materialCode: "EXISTING" }],
    },
  ],
};
const evidence = () => new File(["specimen"], "sample.pdf", { type: "application/pdf" });

function openSample(item: MaterialSample) {
  vi.spyOn(api, "get").mockImplementation(async (url) => ({
    data: url.endsWith("/boq-lines") ? [] : [item],
  }));
  render(
    <MemoryRouter initialEntries={["/?id=1"]}>
      <MaterialSamplesPage />
    </MemoryRouter>,
  );
}

it("submits a draft whose line has no material code", async () => {
  const user = userEvent.setup();
  const post = vi.spyOn(api, "post").mockResolvedValue({ data: submitted });
  openSample(draft);
  await user.click(await screen.findByRole("button", { name: "materialSamples.action.submit" }));
  const dialog = within(screen.getByRole("dialog"));
  await user.upload(dialog.getByLabelText(/materialSamples\.field\.files/), evidence());
  await user.click(dialog.getByRole("button", { name: "materialSamples.confirm.submit" }));
  expect(post.mock.calls[0]?.[0]).toMatch(/\/submit$/);
});

it("sends a code only for an eligible result and attaches indexed errors to the input", async () => {
  const user = userEvent.setup();
  const post = vi
    .spyOn(api, "post")
    .mockRejectedValueOnce({
      response: { status: 400, data: { field: "results[0].materialCode" } },
    })
    .mockResolvedValue({ data: submitted });
  openSample(submitted);
  await user.click(await screen.findByRole("button", { name: "materialSamples.action.result" }));
  const dialog = within(screen.getByRole("dialog"));
  const [first, second] = dialog.getAllByRole("combobox");
  const choose = async (trigger: HTMLElement, result: string) => {
    trigger.focus();
    await user.keyboard("{Enter}");
    await user.click(
      await screen.findByRole("option", { name: `materialSamples.result.${result}` }),
    );
  };
  const label = "materialSamples.field.materialCode";
  expect(dialog.queryByRole("textbox", { name: label })).toBeNull();
  await choose(second, "Passed");
  expect(dialog.queryByRole("textbox", { name: label })).toBeNull();
  await choose(first, "PassedWithComments");
  const code = dialog.getByRole<HTMLInputElement>("textbox", { name: label });
  expect(code.maxLength).toBe(100);
  expect(code.hasAttribute("aria-required")).toBe(false);
  expect(code.name).toBe("results[0].materialCode");
  await user.type(code, "  GRANITE-1  ");
  await user.type(
    dialog.getAllByLabelText(/materialSamples\.field\.comment/)[0],
    "Recipient reply",
  );
  await user.upload(dialog.getByLabelText(/materialSamples\.field\.confirmation/), evidence());
  await user.click(dialog.getByRole("button", { name: "materialSamples.confirm.result" }));
  const firstPayload = post.mock.calls[0]?.[1] as FormData;
  expect(firstPayload.get("results[0].materialCode")).toBe("GRANITE-1");
  expect(firstPayload.has("results[1].materialCode")).toBe(false);
  expect((await dialog.findByRole("alert")).id).toBe(`${code.id}-error`);
  expect(document.activeElement).toBe(code);
  await choose(first, "Failed");
  expect(dialog.queryByRole("textbox", { name: label })).toBeNull();
  await user.click(dialog.getByRole("button", { name: "materialSamples.confirm.result" }));
  const secondPayload = post.mock.calls[1]?.[1] as FormData;
  expect(secondPayload.has("results[0].materialCode")).toBe(false);
});
