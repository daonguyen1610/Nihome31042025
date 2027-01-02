import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import api from "@/lib/api";
import { saveBlob } from "@/lib/boqWorkbook";
import type { MaterialSample } from "@/services/materialSamplesApi";
import { MaterialSampleList } from "./MaterialSampleList";
import { BchQaQcPortal } from "./BchQaQcPortal";

HTMLElement.prototype.scrollIntoView = vi.fn();
vi.stubGlobal("matchMedia", () => ({
  matches: false,
  addEventListener: () => {},
  removeEventListener: () => {},
}));
vi.mock("@/components/ui/scrollable-tabs-list", async () => ({
  ScrollableTabsList: (await import("@/components/ui/tabs")).TabsList,
}));
vi.mock("@/lib/boqWorkbook", () => ({ saveBlob: vi.fn() }));

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({
    t: (
      key: string,
      values?: { codes?: string; number?: string; lines?: string; passed?: number; total?: number },
    ) => {
      if (key === "materialSamples.lineNumber") return `Line ${values?.number}`;
      if (key === "materialSamples.summary.droppedLines") return `${key}: ${values?.lines}`;
      if (key === "materialSamples.passedCount")
        return `Passed ${values?.passed}/${values?.total} lines`;
      return values?.codes ?? key;
    },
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
const confirm = vi.fn();
vi.mock("@/components/ui/confirmation", () => ({ useConfirm: () => confirm }));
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
      passed: false,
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
    <MemoryRouter initialEntries={["/?tab=materialSamples&id=1"]}>
      <BchQaQcPortal />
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

it("shows the passed line count from the material sample register", async () => {
  const get = vi.spyOn(api, "get").mockResolvedValue({
    data: {
      items: [
        {
          id: 1,
          code: "MV-01",
          title: "Granite (+1)",
          status: "Failed",
          projectId: 1,
          projectCode: "PJ-01",
          projectName: "Project 1",
          materialSample: { lineCount: 2, passedCount: 1 },
        },
      ],
      total: 1,
    },
  });
  render(
    <MemoryRouter initialEntries={["/qa-qc?tab=materialSamples"]}>
      <MaterialSampleList projectId={null} browse />
    </MemoryRouter>,
  );

  expect((await screen.findAllByText("Passed 1/2 lines")).length).toBeGreaterThan(0);
  expect(get).toHaveBeenCalledWith("/construction/registers/materialSamples", expect.anything());
});

const failed: MaterialSample = {
  ...submitted,
  status: "Failed",
  lines: [
    { ...draft.lines[0], passed: true, note: " Keep spacing ", plannedSubmitDate: null },
    { ...submitted.lines[1], name: "Marble", boqLines: [] },
  ],
  rounds: [
    {
      ...submitted.rounds[0],
      result: "Failed",
      lines: submitted.rounds[0].lines.map((row, index) => ({
        ...row,
        result: index === 0 ? "Passed" : "Failed",
      })),
    },
  ],
};

it("keeps the passed line read-only and confirms approval before saving it unchanged", async () => {
  const user = userEvent.setup();
  const patch = vi.spyOn(api, "patch").mockResolvedValue({ data: { ...failed, status: "Passed" } });
  confirm.mockResolvedValueOnce(false).mockResolvedValueOnce(true);
  openSample(failed);
  await user.click(await screen.findByRole("button", { name: "materialSamples.action.edit" }));
  const dialog = within(screen.getByRole("dialog"));
  expect(dialog.getByText("materialSamples.lockedLine")).toBeTruthy();
  expect(dialog.queryByDisplayValue("Granite")).toBeNull();
  expect(dialog.getByDisplayValue("Marble")).toBeTruthy();
  await user.click(dialog.getByRole("button", { name: "materialSamples.removeLine" }));
  const save = dialog.getByRole("button", { name: "materialSamples.confirm.edit" });
  await user.click(save);
  expect(confirm).toHaveBeenCalledWith("materialSamples.confirmApproval", expect.anything());
  expect(patch).not.toHaveBeenCalled();
  await user.click(save);
  expect(patch.mock.calls[0]?.[1]).toMatchObject({
    lines: [
      {
        id: "11",
        name: "Granite",
        note: " Keep spacing ",
        plannedSubmitDate: null,
        boqLineIds: ["1"],
      },
    ],
  });
});

it("names only lines still awaiting approval in the resubmission dialog", async () => {
  const user = userEvent.setup();
  openSample(failed);
  await user.click(await screen.findByRole("button", { name: "materialSamples.action.resubmit" }));
  const dialog = within(screen.getByRole("dialog"));
  expect(dialog.getByText("materialSamples.linesToSubmit")).toBeTruthy();
  expect(dialog.getByRole("heading", { name: /Marble/ })).toBeTruthy();
  expect(dialog.queryByText(/Granite/)).toBeNull();
});

it("directs staff to edit and save when every line has passed", async () => {
  openSample({ ...failed, lines: [failed.lines[0]], lineCount: 1 });
  expect(await screen.findByText("materialSamples.error.nothingToSubmit")).toBeTruthy();
  expect(screen.queryByRole("button", { name: "materialSamples.action.resubmit" })).toBeNull();
});

it("hides the comment of a line that was dropped to close the slip", async () => {
  const rejected = {
    ...pendingLine,
    lineNumber: 2,
    name: "Marble",
    result: "Failed" as const,
    resultComment: "No",
  };
  openSample({
    ...failed,
    status: "Passed",
    lines: [failed.lines[0]],
    lineCount: 1,
    rounds: [{ ...failed.rounds[0], lines: [rejected] }],
  });
  await screen.findByText("materialSamples.rounds");
  expect(screen.getByText("materialSamples.summary.closedWithoutAnswer")).toBeTruthy();
  expect(screen.getByText("materialSamples.summary.droppedLines: Line 2 · Marble")).toBeTruthy();
  expect(screen.getAllByText("No")).toHaveLength(1);
});

it("explains closure on save when no lines were dropped", async () => {
  openSample({
    ...failed,
    status: "PassedWithComments",
    lines: failed.lines.map((row) => ({ ...row, passed: true })),
  });
  expect(await screen.findByText("materialSamples.summary.closedWithoutAnswer")).toBeTruthy();
  expect(screen.queryByText(/materialSamples\.summary\.droppedLines/)).toBeNull();
});

it("downloads the unsubmitted copy and the selected round as Word files", async () => {
  const user = userEvent.setup();
  openSample({ ...failed, rounds: [{ ...failed.rounds[0], id: 42 }] });
  const copy = await screen.findByRole("button", {
    name: "materialSamples.action.unsubmittedSlip",
  });
  const blob = new Blob(["slip"]);
  vi.mocked(api.get).mockResolvedValue({
    data: blob,
    headers: { "content-disposition": 'attachment; filename="TC-M06_MV-01.docx"' },
  });
  await user.click(copy);
  const url = "/operational-projects/1/construction/material-samples/1/slip";
  expect(api.get).toHaveBeenLastCalledWith(url, {
    params: { roundId: undefined },
    responseType: "blob",
  });
  await user.click(screen.getByRole("button", { name: "materialSamples.action.slip" }));
  expect(api.get).toHaveBeenLastCalledWith(url, { params: { roundId: 42 }, responseType: "blob" });
  expect(saveBlob).toHaveBeenCalledTimes(2);
  expect(saveBlob).toHaveBeenCalledWith(blob, "TC-M06_MV-01.docx");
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
