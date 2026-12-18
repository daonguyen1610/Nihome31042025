import { useState, type ReactNode } from "react";
import { Download, Loader2 } from "lucide-react";
import AdminFilePreview from "@/components/admin/AdminFilePreview";
import { Button } from "@/components/ui/button";
import { useToast } from "@/hooks/use-toast";
import { useUiError } from "@/hooks/useUiError";
import { saveBlob } from "@/lib/boqWorkbook";
import { StatusPill } from "@/components/admin/StatusPill";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import { formatNumber } from "@/lib/displaySettings";
import {
  adminApi,
  type ProjectDocumentResponse,
  type QaQcDossierResponse,
} from "@/services/adminApi";
import { ConstructionStatusBadge } from "./constructionUi";
import { QA_QC_STATUS_TONE } from "./constructionStatus";
import {
  buildQaQcChecklistResults,
  parseQaQcTemplateSchema,
  type QaQcChecklistResult,
  type QaQcTemplateItem,
} from "./qaQcChecklist";

interface Props {
  projectId: number;
  row: QaQcDossierResponse | null;
  templateCode: string;
  ifcLabel: string;
  documents: ProjectDocumentResponse[];
  onClose: () => void;
  /** The edit and delete controls, or the reason there are none; the caller knows the permissions. */
  actions: ReactNode;
}

/** The checklist the dossier was filled in against, with its result; empty when the stored JSON is unreadable. */
function readChecklist(row: QaQcDossierResponse) {
  try {
    const items = parseQaQcTemplateSchema(row.templateSnapshotJson);
    const results = buildQaQcChecklistResults(items, row.checklistResultsJson);
    return items.map((item, index) => ({ item, result: results[index] }));
  } catch {
    return [] as Array<{ item: QaQcTemplateItem; result: QaQcChecklistResult }>;
  }
}

/** One QA/QC dossier read in full, opened over the list so the reader keeps their place. */
export function QaQcDossierDetailDialog({
  projectId,
  row,
  templateCode,
  ifcLabel,
  documents,
  onClose,
  actions,
}: Props) {
  const { t } = useI18n();
  const { toast } = useToast();
  const uiError = useUiError();
  const [downloading, setDownloading] = useState<number | null>(null);
  const fetchFile = (documentId: number) =>
    adminApi.downloadProjectDocument(projectId, documentId).then((res) => res.data);
  const download = async (document: ProjectDocumentResponse) => {
    setDownloading(document.id);
    try {
      saveBlob(await fetchFile(document.id), document.originalFileName);
    } catch (cause) {
      toast({ title: t("common.error"), description: uiError(cause), variant: "destructive" });
    } finally {
      setDownloading(null);
    }
  };
  const checklist = row ? readChecklist(row) : [];
  return (
    <Dialog open={row !== null} onOpenChange={(open) => (open ? undefined : onClose())}>
      <DialogContent className="max-h-[90vh] max-w-2xl overflow-y-auto" data-testid="qa-qc-detail">
        {row && (
          <>
            <DialogHeader className="space-y-1.5 pr-6 text-left">
              <p className="flex flex-wrap items-center gap-2">
                <span className="font-mono text-sm text-muted-foreground">{row.code}</span>
                <ConstructionStatusBadge tone={QA_QC_STATUS_TONE[row.status]}>
                  {t(`construction.qaQc.status.${row.status}`)}
                </ConstructionStatusBadge>
              </p>
              <DialogTitle className="break-words text-xl leading-snug">{row.title}</DialogTitle>
              <DialogDescription>{t("construction.qaQc.detail.description")}</DialogDescription>
            </DialogHeader>

            <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-3">
              <div>
                <dt className="text-muted-foreground">{t("construction.common.wbs")}</dt>
                <dd className="font-mono">{row.wbsCode}</dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{t("construction.qaQc.template")}</dt>
                <dd className="font-mono">
                  {templateCode} · v{row.templateVersion}
                </dd>
              </div>
              <div>
                <dt className="text-muted-foreground">{t("construction.qaQc.ifcRelease")}</dt>
                <dd className="font-mono">{ifcLabel}</dd>
              </div>
            </dl>

            <section className="space-y-1.5">
              <h3 className="text-sm font-semibold">{t("construction.qaQc.detail.checklist")}</h3>
              <ul className="divide-y divide-border rounded-md border border-border">
                {checklist.map(({ item, result }) => (
                  <li key={item.code} className="space-y-0.5 px-3 py-2.5 text-sm">
                    <div className="flex flex-wrap items-baseline justify-between gap-2">
                      <span className="font-medium">{item.title}</span>
                      <StatusPill
                        tone={
                          result.result === "Pass"
                            ? "success"
                            : result.result === "Fail"
                              ? "danger"
                              : "neutral"
                        }
                      >
                        {t(`construction.qaQc.resultValue.${result.result}`)}
                      </StatusPill>
                    </div>
                    {item.acceptanceCriteria && (
                      <p className="text-xs text-muted-foreground">
                        {t("construction.qaQc.detail.criteria")}: {item.acceptanceCriteria}
                      </p>
                    )}
                    {result.note && <p className="text-xs break-words">{result.note}</p>}
                  </li>
                ))}
              </ul>
            </section>

            <section className="space-y-1.5">
              <h3 className="text-sm font-semibold">
                {t("construction.qaQc.evidence")} ({formatNumber(row.evidence.length)})
              </h3>
              {row.evidence.length === 0 ? (
                <p className="text-sm text-muted-foreground">
                  {t("construction.qaQc.detail.noEvidence")}
                </p>
              ) : (
                <ul className="divide-y divide-border rounded-md border border-border">
                  {row.evidence.map((item) => {
                    const document = documents.find((d) => d.id === item.projectDocumentId);
                    const canOpen =
                      document?.isDownloadable &&
                      (document.syncStatus !== "Missing" || document.hasServerCopy);
                    return (
                      <li
                        key={item.projectDocumentId}
                        className="flex flex-wrap items-center justify-between gap-2 px-3 py-2 text-sm"
                      >
                        <div className="min-w-0">
                          <p className="break-words">
                            {document?.originalFileName ?? `#${item.projectDocumentId}`}
                          </p>
                          <p className="text-xs text-muted-foreground">
                            {t(`construction.qaQc.evidenceType.${item.evidenceType}`)}
                          </p>
                        </div>
                        {document && canOpen ? (
                          <div className="flex flex-wrap items-center gap-2">
                            <AdminFilePreview
                              fileName={document.originalFileName}
                              contentType={document.contentType}
                              label={t("common.previewFile")}
                              showLabel
                              variant="outline"
                              size="sm"
                              fetchFile={() => fetchFile(document.id)}
                            />
                            <Button
                              size="sm"
                              variant="outline"
                              disabled={downloading === document.id}
                              aria-label={t("operationalProjects.documents.downloadAria", {
                                name: document.originalFileName,
                              })}
                              onClick={() => void download(document)}
                            >
                              {downloading === document.id ? (
                                <Loader2 className="mr-1.5 h-4 w-4 animate-spin" aria-hidden />
                              ) : (
                                <Download className="mr-1.5 h-4 w-4" aria-hidden />
                              )}
                              {t("operationalProjects.documents.download")}
                            </Button>
                          </div>
                        ) : (
                          <p className="text-xs text-muted-foreground">
                            {t("construction.qaQc.detail.fileUnavailable")}
                          </p>
                        )}
                      </li>
                    );
                  })}
                </ul>
              )}
            </section>

            <section className="space-y-1.5">
              <h3 className="text-sm font-semibold">{t("construction.qaQc.detail.actions")}</h3>
              <div className="flex flex-wrap items-center gap-2">{actions}</div>
            </section>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}
