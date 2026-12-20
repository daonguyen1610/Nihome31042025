import AdminDocumentUpload from "@/components/admin/AdminDocumentUpload";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { OwnedFileDriveActions } from "@/components/admin/OwnedFileDriveActions";
import { useI18n } from "@/lib/i18n";
import { isManagedDocumentPath } from "@/lib/url";
import { adminApi, type PermitDocumentKind } from "@/services/adminApi";

/** Upload storage names files with a random id, which means nothing to the reader. */
const STORED_ID_NAME = /^[0-9a-f]{32}\.\w+$/i;

const fileDisplayName = (path?: string | null) => {
  if (!path) return null;
  const name = path.split("/").pop() ?? path;
  try {
    return decodeURIComponent(name);
  } catch {
    return name;
  }
};

/** One permit file: its name and preview, plus a replace control when `onUploaded` is given. */
export default function PermitDocumentField({
  permitId,
  operationalProjectId,
  kind,
  label,
  path,
  onUploaded,
  disabled,
  testId,
}: {
  permitId: number;
  operationalProjectId: number;
  kind: PermitDocumentKind;
  label: string;
  path?: string | null;
  onUploaded?: () => Promise<void>;
  disabled?: boolean;
  testId?: string;
}) {
  const { t } = useI18n();
  const stored = fileDisplayName(path);
  const extension = stored?.split(".").pop() ?? "";
  const unnamed = stored !== null && STORED_ID_NAME.test(stored);
  const fileName = unnamed ? `${label}.${extension}` : stored;
  const uploadFile = async (file: File) => {
    const { data } = await adminApi.uploadPermitDocument(permitId, kind, file);
    const saved = kind === "SubmittedPackage" ? data.submittedFilePath : data.issuedFilePath;
    if (!saved) throw new Error(t("common.documentUpload.error"));
    return saved;
  };
  return (
    <div className="space-y-2 py-3">
      <div className="flex items-start justify-between gap-3">
        <div className="min-w-0">
          <p className="text-sm font-medium">{label}</p>
          <p className="break-words text-xs text-muted-foreground">
            {unnamed
              ? t("permits.document.attached", { type: extension.toUpperCase() })
              : (fileName ?? t("permits.document.none"))}
          </p>
        </div>
        {path ? (
          <div className="flex flex-wrap items-center justify-end gap-2">
            <AdminFilePreview
              url={path}
              fileName={fileName}
              fetchFile={
                isManagedDocumentPath(path, "/files/business-documents/permits")
                  ? async () => (await adminApi.getPermitDocumentContent(permitId, path)).data
                  : undefined
              }
            />
            <OwnedFileDriveActions
              projectId={operationalProjectId}
              entityType="PermitChecklistItem"
              recordId={permitId}
              path={path}
            />
          </div>
        ) : null}
      </div>
      {onUploaded ? (
        <AdminDocumentUpload
          uploadFile={uploadFile}
          onUploaded={onUploaded}
          disabled={disabled}
          testId={testId}
          compact
        />
      ) : null}
    </div>
  );
}
