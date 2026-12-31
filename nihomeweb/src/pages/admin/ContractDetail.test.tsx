import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import type { ReactNode } from "react";
import { MemoryRouter, Route, Routes } from "react-router-dom";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { ConfirmationProvider } from "@/components/ui/confirmation";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { approvalDelegationsApi } from "@/services/admin/approvalDelegationsApi";
import { adminApi, type ContractResponse } from "@/services/adminApi";
import ContractDetail from "./ContractDetail";

vi.mock("@/components/layout/AdminLayout", () => ({
  default: ({ children }: { children: ReactNode }) => children,
}));
vi.mock("@/lib/i18n", () => {
  const t = (key: string) => key;
  return { useI18n: () => ({ t, lang: "en" }) };
});
vi.mock("@/hooks/useUiError", () => {
  const message = () => "Upload failed";
  return { useUiError: () => message };
});
vi.mock("@/hooks/useUploadLimit", () => ({ useUploadLimit: () => null }));
vi.mock("@/hooks/useApprovalEmailSwitches", () => ({
  useApprovalEmailSwitches: () => () => false,
}));
vi.mock("@/hooks/useOnBehalfDecisions", () => ({ useOnBehalfDecisions: () => () => null }));
vi.mock("@/store", () => ({ useAppSelector: () => 7 }));
vi.mock("@/hooks/usePermissions", () => ({
  usePermissions: () => ({ has: (code: string) => code === ADMIN_PERMS.contractsManage }),
}));

beforeEach(() => {
  vi.stubGlobal(
    "ResizeObserver",
    class {
      observe() {}
      disconnect() {}
    },
  );
  vi.stubGlobal("requestAnimationFrame", vi.fn());
});

afterEach(() => {
  cleanup();
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

it.each([false, true])(
  "guides signing to the scan upload (Documents already open: %s)",
  async (open) => {
    const contract = {
      id: 1,
      contractNumber: "HD-1",
      ownerUserId: 7,
      status: "Approved",
      direction: "Upstream",
      currency: "VND",
      hasSignedScan: false,
      paymentMilestones: [],
    } satisfies Partial<ContractResponse>;
    vi.spyOn(adminApi, "getContract").mockResolvedValue({ data: contract } as Awaited<
      ReturnType<typeof adminApi.getContract>
    >);
    for (const method of [
      "listContractAppendices",
      "listContractAttachments",
      "getContractTimeline",
      "listKpiEligibleUsers",
    ] as const) {
      vi.spyOn(adminApi, method).mockResolvedValue({ data: [] } as Awaited<
        ReturnType<(typeof adminApi)[typeof method]>
      >);
    }
    vi.spyOn(adminApi, "getContractClassificationOptions").mockResolvedValue({
      data: {},
    } as Awaited<ReturnType<typeof adminApi.getContractClassificationOptions>>);
    vi.spyOn(adminApi, "getContractBoqCeiling").mockResolvedValue({
      data: { violations: [] },
    } as Awaited<ReturnType<typeof adminApi.getContractBoqCeiling>>);
    vi.spyOn(approvalDelegationsApi, "uses").mockResolvedValue({ data: [] } as Awaited<
      ReturnType<typeof approvalDelegationsApi.uses>
    >);
    vi.spyOn(adminApi, "uploadContractAttachment").mockRejectedValue(new Error("Upload failed"));

    render(
      <MemoryRouter initialEntries={[`/admin/contracts/1${open ? "?tab=documents" : ""}`]}>
        <ConfirmationProvider>
          <Routes>
            <Route path="/admin/contracts/:id" element={<ContractDetail />} />
          </Routes>
        </ConfirmationProvider>
      </MemoryRouter>,
    );

    const sign = await screen.findByRole("button", {
      name: "contracts.detail.transition.markSigned",
    });
    const documentType = () =>
      screen.getByRole("combobox", { name: "contracts.documents.typeLabel" });
    if (open) {
      expect(documentType().textContent).toBe("contracts.documents.kind.Supporting");
      const picker = screen.getByTestId("contract-attachment-files");
      fireEvent.change(picker, {
        target: { files: [new File(["failed"], "failed.pdf", { type: "application/pdf" })] },
      });
      await userEvent.click(screen.getByRole("button", { name: "contracts.documents.upload" }));
      await screen.findByText("Upload failed");
      fireEvent.change(picker, {
        target: { files: [new File(["scan"], "scan.pdf", { type: "application/pdf" })] },
      });
    }

    await userEvent.click(sign);
    expect(documentType().textContent).toBe("contracts.documents.kind.SignedScan");
    if (open) {
      expect(screen.getByText("Upload failed")).toBeTruthy();
      expect(screen.getByText("scan.pdf")).toBeTruthy();
    }

    await userEvent.click(screen.getByRole("tab", { name: "contracts.detail.tab.info" }));
    await userEvent.click(screen.getByRole("tab", { name: "contracts.detail.tab.documents" }));
    expect(documentType().textContent).toBe("contracts.documents.kind.Supporting");
  },
);
