import AdminDocumentUpload from "@/components/admin/AdminDocumentUpload";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { useI18n } from "@/lib/i18n";
import { isManagedDocumentPath } from "@/lib/url";
import { adminApi } from "@/services/adminApi";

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

/** One permit file: its name and preview, plus a replace control when `upload` is given. */
export default function PermitDocumentField({
  permitId,
  label,
  path,
  upload,
}: {
  permitId: number;
  label: string;
  path?: string | null;
  upload?: {
    uploadFile: (file: File) => Promise<string>;
    onUploaded: (paths: string[]) => void | Promise<void>;
    disabled: boolean;
    testId: string;
  };
}) {
  const { t } = useI18n();
  const stored = fileDisplayName(path);
  const extension = stored?.split(".").pop() ?? "";
  const unnamed = stored !== null && STORED_ID_NAME.test(stored);
  const fileName = unnamed ? `${label}.${extension}` : stored;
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
          <AdminFilePreview
            url={path}
            fileName={fileName}
            fetchFile={
              isManagedDocumentPath(path, "/files/business-documents/permits")
                ? async () => (await adminApi.getPermitDocumentContent(permitId, path)).data
                : undefined
            }
          />
        ) : null}
      </div>
      {upload ? <AdminDocumentUpload {...upload} compact /> : null}
    </div>
  );
}
