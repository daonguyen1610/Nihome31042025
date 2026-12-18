import { StatusPill } from "@/components/admin/StatusPill";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useI18n } from "@/lib/i18n";
import type { QaQcTemplateResponse } from "@/services/adminApi";
import { parseQaQcTemplateSchema, type QaQcTemplateItem } from "./qaQcChecklist";
import type { QaQcTemplateGroup } from "./qaQcTemplateGroups";

/** The checklist of one version; empty when the stored JSON is unreadable. */
function readItems(template: QaQcTemplateResponse): QaQcTemplateItem[] {
  try {
    return parseQaQcTemplateSchema(template.schemaJson);
  } catch {
    return [];
  }
}

/** One QA/QC template read in full, every version with its checklist, opened over the list. */
export function QaQcTemplateDetailDialog({
  group,
  onClose,
}: {
  group: QaQcTemplateGroup<QaQcTemplateResponse> | null;
  onClose: () => void;
}) {
  const { t } = useI18n();
  return (
    <Dialog open={group !== null} onOpenChange={(open) => (open ? undefined : onClose())}>
      <DialogContent
        className="max-h-[90vh] max-w-2xl overflow-y-auto"
        data-testid="qa-template-detail"
      >
        {group && (
          <>
            <DialogHeader className="space-y-1.5 pr-6 text-left">
              <p className="font-mono text-sm text-muted-foreground">{group.code}</p>
              <DialogTitle className="break-words text-xl leading-snug">{group.name}</DialogTitle>
              <DialogDescription>
                {t("construction.qaQc.templateDetail.description")}
              </DialogDescription>
            </DialogHeader>
            {group.versions.map((template) => (
              <section key={template.id} className="space-y-1.5">
                <h3 className="flex flex-wrap items-center gap-2 text-sm font-semibold">
                  {t("construction.qaQc.versionLabel", { number: template.version })}
                  <StatusPill tone={template.isPublished ? "success" : "warning"}>
                    {t(
                      template.isPublished
                        ? "construction.qaQc.published"
                        : "construction.qaQc.draft",
                    )}
                  </StatusPill>
                </h3>
                <ol className="divide-y divide-border rounded-md border border-border">
                  {readItems(template).map((item) => (
                    <li key={item.code} className="space-y-0.5 px-3 py-2.5 text-sm">
                      <p className="font-medium">{item.title}</p>
                      {item.acceptanceCriteria && (
                        <p className="text-xs text-muted-foreground">
                          {t("construction.qaQc.detail.criteria")}: {item.acceptanceCriteria}
                        </p>
                      )}
                    </li>
                  ))}
                </ol>
              </section>
            ))}
          </>
        )}
      </DialogContent>
    </Dialog>
  );
}
