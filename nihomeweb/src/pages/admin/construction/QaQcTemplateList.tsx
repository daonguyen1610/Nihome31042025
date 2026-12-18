import { useState } from "react";
import { ChevronDown, ClipboardCheck, Eye, FilePlus2 } from "lucide-react";
import { StatusPill } from "@/components/admin/StatusPill";
import { Button } from "@/components/ui/button";
import { useI18n } from "@/lib/i18n";
import { adminApi, type QaQcTemplateResponse } from "@/services/adminApi";
import { ConstructionDeletionControl } from "./ConstructionDeletionControl";
import { QaQcTemplateDetailDialog } from "./QaQcTemplateDetailDialog";
import type { QaQcTemplateGroup } from "./qaQcTemplateGroups";

interface ListProps {
  projectId: number;
  groups: QaQcTemplateGroup<QaQcTemplateResponse>[];
  canManage: boolean;
  onNewVersion: (template: QaQcTemplateResponse) => void;
  onPublish: (template: QaQcTemplateResponse) => void;
  onDeleted: (template: QaQcTemplateResponse) => void;
}

/** One row for each template code. Versions show in words, and older ones stay out of the way until asked for. */
export function QaQcTemplateList({ groups, ...actions }: ListProps) {
  return (
    <ul className="erp-surface divide-y divide-border/70 overflow-hidden rounded-xl border border-border/80 bg-card">
      {groups.map((group) => (
        <TemplateRow key={group.code} group={group} {...actions} />
      ))}
    </ul>
  );
}

function TemplateRow({
  group,
  projectId,
  canManage,
  onNewVersion,
  onPublish,
  onDeleted,
}: Omit<ListProps, "groups"> & { group: QaQcTemplateGroup<QaQcTemplateResponse> }) {
  const { t } = useI18n();
  const [showHistory, setShowHistory] = useState(false);
  const [detailOpen, setDetailOpen] = useState(false);
  const { inUse, pendingDraft } = group;
  const older = group.versions.filter((row) => row !== inUse && row !== pendingDraft);
  const version = (row: QaQcTemplateResponse) =>
    t("construction.qaQc.versionLabel", { number: row.version });

  return (
    <li className="space-y-3 px-4 py-3.5 sm:px-5">
      <div className="flex flex-col gap-3 md:flex-row md:items-start md:justify-between">
        <div className="min-w-0 space-y-1.5">
          <div className="flex flex-wrap items-center gap-2">
            <span className="rounded-md border border-border bg-workspace/90 px-2 py-0.5 font-mono text-[11px] font-semibold tabular-nums">
              {group.code}
            </span>
            {inUse ? (
              <StatusPill tone="success">
                {t("construction.qaQc.published")} · {version(inUse)}
              </StatusPill>
            ) : (
              <StatusPill tone="neutral">{t("construction.qaQc.notPublishedYet")}</StatusPill>
            )}
          </div>
          <button
            type="button"
            onClick={() => setDetailOpen(true)}
            className="block max-w-full break-words rounded text-left text-sm font-medium leading-snug underline-offset-2 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            {group.name}
          </button>
        </div>
        <div className="flex shrink-0 flex-wrap gap-2 self-start">
          <Button size="sm" variant="outline" onClick={() => setDetailOpen(true)}>
            <Eye className="mr-2 h-4 w-4" aria-hidden />
            {t("construction.qaQc.viewDetail")}
          </Button>
          {canManage && (
            <Button
              size="sm"
              variant="outline"
              aria-label={t("construction.qaQc.newVersionTitle", { code: group.code })}
              onClick={() => onNewVersion(group.latest)}
            >
              <FilePlus2 className="mr-2 h-4 w-4" aria-hidden />
              {t("construction.qaQc.newVersion")}
            </Button>
          )}
        </div>
      </div>

      {pendingDraft && (
        <div className="flex flex-col gap-2 rounded-lg border border-warning/30 bg-warning-soft/60 px-3 py-2.5 sm:flex-row sm:items-center sm:justify-between">
          <div className="min-w-0 space-y-0.5">
            <StatusPill tone="warning">
              {t("construction.qaQc.draft")} · {version(pendingDraft)}
            </StatusPill>
            <p className="text-xs text-muted-foreground">{t("construction.qaQc.draftNote")}</p>
          </div>
          {canManage && (
            <div className="flex flex-wrap items-center gap-1.5">
              <Button size="sm" variant="outline" onClick={() => onPublish(pendingDraft)}>
                <ClipboardCheck className="mr-2 h-4 w-4" aria-hidden />
                {t("construction.qaQc.publish")}
              </Button>
              <ConstructionDeletionControl
                rowVersion={pendingDraft.rowVersion}
                getImpact={() => adminApi.getQaQcTemplateDeletionImpact(projectId, pendingDraft.id)}
                deleteRecord={(request) =>
                  adminApi.deleteQaQcTemplate(projectId, pendingDraft.id, request)
                }
                onDeleted={() => onDeleted(pendingDraft)}
              />
            </div>
          )}
        </div>
      )}

      {older.length > 0 && (
        <div>
          <button
            type="button"
            aria-expanded={showHistory}
            onClick={() => setShowHistory((open) => !open)}
            className="inline-flex items-center gap-1 rounded-md text-xs font-medium text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ChevronDown
              className={`h-3.5 w-3.5 transition-transform duration-150 ${showHistory ? "rotate-180" : ""}`}
              aria-hidden
            />
            {t("construction.qaQc.versionHistory", { count: older.length })}
          </button>
          {showHistory && (
            <ul className="mt-2 divide-y divide-border/60 rounded-lg border border-border/70 bg-workspace/50">
              {older.map((row) => (
                <li
                  key={row.id}
                  className="flex flex-wrap items-center justify-between gap-2 px-3 py-2"
                >
                  <span className="text-sm">
                    {version(row)}
                    <span className="ml-2 text-xs text-muted-foreground">
                      {t(
                        row.isPublished ? "construction.qaQc.published" : "construction.qaQc.draft",
                      )}
                    </span>
                  </span>
                  {canManage && (
                    <Button
                      size="sm"
                      variant="ghost"
                      onClick={() => onNewVersion(row)}
                      aria-label={t("construction.qaQc.newVersionFrom", { number: row.version })}
                    >
                      <FilePlus2 className="mr-2 h-4 w-4" aria-hidden />
                      {t("construction.qaQc.newVersionFromThis")}
                    </Button>
                  )}
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
      <QaQcTemplateDetailDialog
        group={detailOpen ? group : null}
        onClose={() => setDetailOpen(false)}
      />
    </li>
  );
}
