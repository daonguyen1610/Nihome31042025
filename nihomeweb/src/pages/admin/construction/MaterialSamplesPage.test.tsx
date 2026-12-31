import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import type { MaterialSample } from "@/services/materialSamplesApi";
import { MaterialSamplesPage } from "./MaterialSamplesPage";

HTMLElement.prototype.scrollIntoView = vi.fn();

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({
    t: (key: string, values?: { codes?: string }) => values?.codes ?? key,
    lang: "en",
  }),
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
  specification: "Polished finish",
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
  lines: [
    {
      ...line,
      boqLines: [{ projectBoqLineId: 1, itemCode: "BOQ-01", description: "Flooring", unit: "m²" }],
    },
  ],
  rounds: [],
};
const pendingLine = { ...line, id: 21, boqItemCodes: "BOQ-01", result: null, resultComment: null };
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

function openSample(item: MaterialSample | null) {
  const get = vi.spyOn(api, "get").mockImplementation(async (url) => {
    if (url.endsWith("/boq-lines")) return { data: [] };
    expect(url).toBe("/operational-projects/1/construction/material-samples/1");
    if (!item) {
      throw Object.assign(new Error("Not found"), {
        isAxiosError: true,
        response: { status: 404 },
      });
    }
    return { data: item };
  });
  render(
    <MemoryRouter initialEntries={["/?id=1"]}>
      <MaterialSamplesPage />
    </MemoryRouter>,
  );
  return get;
}

it("shows the missing record state when the detail endpoint returns 404", async () => {
  const get = openSample(null);

  expect(await screen.findByText("materialSamples.recordMissing")).toBeTruthy();
  expect(get).toHaveBeenCalledWith("/operational-projects/1/construction/material-samples/1");
  expect(screen.queryByRole("alert")).toBeNull();
});

it("submits a draft whose line has no material code", async () => {
  const user = userEvent.setup();
  const post = vi.spyOn(api, "post").mockResolvedValue({ data: submitted });
  openSample(draft);
  await user.click(await screen.findByRole("button", { name: "materialSamples.action.submit" }));
  const dialog = within(screen.getByRole("dialog"));
  expect(document.activeElement).toBe(
    dialog.getByLabelText(/materialSamples\.field\.submittedDate/),
  );
  expect(dialog.getByText("BOQ-01").closest("details")).toBeNull();
  const summary = dialog.getByText("materialSamples.lineDetails");
  const details = summary.closest("details");
  expect(details?.open).toBe(false);
  expect(details?.contains(dialog.getByText(line.specification))).toBe(true);
  await user.click(summary);
  expect(details?.open).toBe(true);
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
  expect(document.activeElement).toBe(first);
  expect(dialog.getByText("EXISTING").closest("details")).toBeNull();
  expect(dialog.getAllByText("BOQ-01").every((code) => !code.closest("details"))).toBe(true);
  for (const summary of dialog.getAllByText("materialSamples.lineDetails")) {
    expect(summary.closest("details")?.open).toBe(false);
  }
  expect(dialog.getAllByText(line.specification).every((field) => field.closest("details"))).toBe(
    true,
  );
  expect(first.closest("details")).toBeNull();
  expect(second.closest("details")).toBeNull();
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
