import { ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import { formatDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import type { PendingApprovalItem } from "@/services/admin/myWorkApi";

export const ROW_LINK =
  "flex flex-col gap-2 px-4 py-3 transition-colors hover:bg-muted/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring sm:flex-row sm:items-start sm:justify-between sm:gap-6";

/** Sources whose record opens in a dialog over the list; every other row opens its own page. */
const DIALOG_SOURCES = new Set(["IfcRelease"]);

export function ApprovalRow({
  item,
  onOpenDialog,
  showSource,
  showChevron,
}: {
  item: PendingApprovalItem;
  showSource?: boolean;
  showChevron?: boolean;
  onOpenDialog: (item: PendingApprovalItem) => void;
}) {
  const { t, lang } = useI18n();
  const step = item.stepNameKey ? t(item.stepNameKey) : item.stepName;
  const content = (
    <>
      <div className="min-w-0 space-y-1 break-words">
        {showSource && (
          <p className="text-xs font-medium text-muted-foreground">
            {t(`myWork.approvals.source.${item.source}`)}
          </p>
        )}
        <p className="font-medium">{item.title}</p>
        <p className="text-sm text-muted-foreground">
          {[item.code, item.projectCode].filter(Boolean).join(" · ")}
          {item.submittedByName &&
            ` · ${t("myWork.approvals.submittedBy", { name: item.submittedByName })}`}
        </p>
        {item.onBehalfOfUserName && (
          <p className="text-sm font-medium">
            {t("delegation.onBehalfOf", { name: item.onBehalfOfUserName })}
          </p>
        )}
      </div>
      <div className="flex shrink-0 flex-wrap gap-x-3 gap-y-1 text-sm sm:block sm:space-y-1 sm:text-right">
        {step && <p>{t("myWork.approvals.step", { step })}</p>}
        {item.submittedAt && (
          <p className="text-muted-foreground">
            {t("myWork.approvals.since", { date: formatDate(item.submittedAt, lang) })}
          </p>
        )}
      </div>
      {showChevron && (
        <ChevronRight
          aria-hidden="true"
          className="absolute right-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground"
        />
      )}
    </>
  );
  const rowClass = cn(ROW_LINK, showChevron && "relative pr-10");
  return (
    <li>
      {DIALOG_SOURCES.has(item.source) ? (
        <button
          type="button"
          onClick={() => onOpenDialog(item)}
          className={cn(rowClass, "w-full text-left")}
        >
          {content}
        </button>
      ) : (
        <Link to={item.linkUrl} className={rowClass}>
          {content}
        </Link>
      )}
    </li>
  );
}
