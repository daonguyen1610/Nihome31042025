import type { ReactNode } from "react";
import { ArchivedBadge } from "@/components/admin/RecordArchive";
import { SyncedFileActions } from "@/components/admin/SyncedFileActions";
import { useProjectDocumentActions } from "@/hooks/useProjectDocumentActions";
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
import { type ProjectDocumentResponse, type QaQcDossierResponse } from "@/services/adminApi";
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
  /** Sending an evidence file again or checking it on Drive needs the project manage permission. */
  canManageFiles: boolean;
  /** Called after an evidence file was checked or sent again, so the caller reloads the documents. */
  onFilesChanged: () => void;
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
  canManageFiles,
  onFilesChanged,
  onClose,
  actions,
}: Props) {
  const { t } = useI18n();
  const fileActions = useProjectDocumentActions(projectId, onFilesChanged);
  const checklist = row ? readChecklist(row) : [];
  return (
    <Dialog open={row !== null} onOpenChange={(open) => (open ? undefined : onClose())}>
      <DialogContent className="max-w-2xl [overflow-wrap:anywhere]" data-testid="qa-qc-detail">
        {row && (
          <>
            <DialogHeader className="space-y-1.5 pr-6 text-left">
              <p className="flex flex-wrap items-center gap-2">
                <span className="font-mono text-sm text-muted-foreground">{row.code}</span>
                <ConstructionStatusBadge tone={QA_QC_STATUS_TONE[row.status]}>
                  {t(`construction.qaQc.status.${row.status}`)}
                </ConstructionStatusBadge>
                <ArchivedBadge record={row} />
              </p>
              <DialogTitle className="break-words text-xl leading-snug">{row.title}</DialogTitle>
              <DialogDescription>{t("construction.qaQc.detail.description")}</DialogDescription>
            </DialogHeader>

            {actions && (
              <section
                className="flex flex-wrap items-center gap-2"
                aria-label={t("construction.qaQc.detail.manageActions")}
              >
                {actions}
              </section>
            )}

            <div className="min-w-0 divide-y divide-border/80">
              <dl className="grid gap-x-6 gap-y-4 pb-4 sm:grid-cols-3">
                <div>
                  <dt className="text-xs text-muted-foreground">{t("construction.common.wbs")}</dt>
                  <dd className="mt-1 font-mono text-sm font-medium [overflow-wrap:anywhere]">
                    {row.wbsCode}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("construction.qaQc.template")}
                  </dt>
                  <dd className="mt-1 font-mono text-sm font-medium [overflow-wrap:anywhere]">
                    {templateCode} · v{row.templateVersion}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">
                    {t("construction.qaQc.ifcRelease")}
                  </dt>
                  <dd className="mt-1 font-mono text-sm font-medium [overflow-wrap:anywhere]">
                    {ifcLabel}
                  </dd>
                </div>
              </dl>

              <section className="space-y-2 py-4">
                <h3 className="text-sm font-semibold text-foreground">
                  {t("construction.qaQc.detail.checklist")}
                </h3>
                <ul className="divide-y divide-border">
                  {checklist.map(({ item, result }) => (
                    <li
                      key={item.code}
                      className="space-y-0.5 py-2.5 text-sm first:pt-0 last:pb-0 [overflow-wrap:anywhere]"
                    >
                      <div className="flex items-baseline justify-between gap-3">
                        <span className="min-w-0 font-medium">{item.title}</span>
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

              <section className="space-y-2 pt-4">
                <h3 className="text-sm font-semibold text-foreground">
                  {t("construction.qaQc.evidence")} ({formatNumber(row.evidence.length)})
                </h3>
                {row.evidence.length === 0 ? (
                  <p className="text-sm text-muted-foreground">
                    {t("construction.qaQc.detail.noEvidence")}
                  </p>
                ) : (
                  <ul className="divide-y divide-border">
                    {row.evidence.map((item) => {
                      const document = documents.find((d) => d.id === item.projectDocumentId);
                      return (
                        <li
                          key={item.projectDocumentId}
                          className="flex flex-wrap items-center justify-between gap-2 py-2 text-sm first:pt-0 last:pb-0 [overflow-wrap:anywhere]"
                        >
                          <div className="min-w-0">
                            <p className="break-words">
                              {document?.originalFileName ||
                                t("construction.qaQc.detail.unavailableFileLabel")}
                            </p>
                            <p className="text-xs text-muted-foreground">
                              {t(`construction.qaQc.evidenceType.${item.evidenceType}`)}
                            </p>
                          </div>
                          {document ? (
                            <SyncedFileActions
                              document={document}
                              controller={fileActions}
                              canManage={canManageFiles}
                              allowDelete={false}
                            />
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
            </div>
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}
