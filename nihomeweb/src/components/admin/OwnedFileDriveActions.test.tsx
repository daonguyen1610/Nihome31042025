import { render, screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { OwnedFileDriveActions } from "./OwnedFileDriveActions";

const file = { sourceEntityType: "MaterialSampleFile", sourceRecordId: 7, syncStatus: "Pending" };
vi.mock("@/hooks/useProjectDocumentIndex", () => ({
  useProjectDocumentIndex: () => [
    file,
    { ...file, sourceEntityType: "MaterialSampleRound" },
    ...[8, 8].map((sourceRecordId) => ({ ...file, sourceRecordId })),
  ],
}));
vi.mock("@/hooks/useProjectDocumentActions", () => ({
  useProjectDocumentActions: () => ({}),
  syncStatusTone: { Pending: "neutral" },
}));
vi.mock("@/lib/i18n", () => ({ useI18n: () => ({ t: (key: string) => key }) }));
vi.mock("@/hooks/usePermissions", () => ({ usePermissions: () => ({ has: () => false }) }));
vi.mock("./SyncedFileActions", () => ({ SyncedFileActions: () => null }));

it("matches only a unique owned document when no path or name is provided", () => {
  const props = { projectId: 1, entityType: file.sourceEntityType, recordId: 7 };
  const { rerender, unmount } = render(<OwnedFileDriveActions {...props} />);
  expect(screen.getByTestId("owned-file-drive-actions")).toBeTruthy();
  rerender(<OwnedFileDriveActions {...props} recordId={8} />);
  expect(screen.queryByTestId("owned-file-drive-actions")).toBeNull();
  rerender(<OwnedFileDriveActions {...props} fileName="other.pdf" />);
  expect(screen.queryByTestId("owned-file-drive-actions")).toBeNull();
  unmount();
});
