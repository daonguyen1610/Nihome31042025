import "@testing-library/jest-dom/vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import { MemoryRouter } from "react-router-dom";
import { afterEach, expect, it, vi } from "vitest";
import { ConfirmationProvider } from "@/components/ui/confirmation";
import type { MyWorkItem } from "@/services/admin/myWorkApi";
import MyWorkBoard from "./MyWorkBoard";

vi.mock("@/lib/i18n", () => ({
  useI18n: () => ({ t: (key: string) => key, lang: "en" }),
}));

afterEach(cleanup);

it.each(["OnHold", "WaitingForDepartment"])(
  "keeps %s construction work read-only in Doing",
  (status) => {
    const task: MyWorkItem = {
      id: 12,
      source: "ConstructionTask",
      status,
      code: "CT-12",
      title: "Excavation",
      relation: "Assigned",
      containerName: "West site",
      isInternal: false,
      isOpen: true,
      progressPercent: 20,
      isToday: false,
      isDueSoon: true,
      isDueToday: false,
      isEarly: false,
      isPersonal: false,
      isOverdue: false,
      priority: "High",
      isPriority: true,
      requiresVerification: false,
      canVerify: false,
      linkUrl: "/admin/construction/cm/schedule?tab=tasks&projectId=7&taskId=12",
    };
    render(
      <MemoryRouter>
        <ConfirmationProvider>
          <MyWorkBoard items={[task]} loading={false} locked={false} onChanged={vi.fn()} />
        </ConfirmationProvider>
      </MemoryRouter>,
    );
    const doing = within(screen.getByRole("region", { name: /myWork\.board\.column\.doing/ }));
    const card = doing.getByRole("listitem");
    expect(card).toHaveTextContent(`constructionTasks.status.${status}`);
    expect(card).toHaveTextContent("myWork.board.constructionReadOnly");
    expect(card).toHaveAttribute("draggable", "false");
    expect(doing.queryByRole("button")).toBeNull();
    expect(doing.getByRole("link", { name: task.title })).toHaveAttribute("href", task.linkUrl);
  },
);
