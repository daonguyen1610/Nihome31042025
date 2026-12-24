import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { statusToneClass, type StatusTone } from "../construction/constructionStatus";
import { Badge } from "@/components/ui/badge";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import type { PermitChecklistItemResponse, PermitStatus } from "@/services/adminApi";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";

type Translate = (key: string, params?: Record<string, string | number>) => string;

const STATUS_TONE: Record<PermitStatus, StatusTone> = {
  NotStarted: "muted",
  Preparing: "info",
  Submitted: "info",
  UnderReview: "info",
  NeedMoreDocs: "warning",
  Issued: "success",
  Rejected: "danger",
  Expired: "danger",
};

export const formatDate = (iso?: string | null, lang: string = "vi"): string => {
  if (!iso) return "—";
  try {
    return formatDateInZone(iso, lang);
  } catch {
    return iso;
  }
};

export const PermitStatusBadge = ({ status }: { status: PermitStatus }) => {
  const { t } = useI18n();
  return (
    <Badge
      variant="outline"
      className={cn("whitespace-nowrap", statusToneClass(STATUS_TONE[status]))}
    >
      {t(`permits.status.${status}`)}
    </Badge>
  );
};

export const PermitExemptionBadge = ({
  status,
}: {
  status: PermitChecklistItemResponse["exemptionStatus"];
}) => {
  const { t } = useI18n();
  if (!status) return null;
  return (
    <Badge
      variant="outline"
      className={statusToneClass(status === "Approved" ? "success" : "warning")}
    >
      {t(`permits.exemption.status.${status}`)}
    </Badge>
  );
};

/** Deadline warnings in words; colour only backs them up. */
export const riskLabels = (row: PermitChecklistItemResponse, t: Translate) =>
  [
    row.isOverdue && t("permits.risk.overduePill"),
    row.isDueSoon && t("permits.risk.dueSoonPill"),
    row.isExpiringSoon && t("permits.risk.expiringSoonPill"),
  ].filter(Boolean) as string[];

/** The one date that matters now: validity once issued, otherwise the submission deadline. */
export const keyDate = (row: PermitChecklistItemResponse, t: Translate, lang: string) => {
  if (row.status === "Issued" || row.status === "Expired")
    return {
      label: t("permits.field.expiresAtShort"),
      value: formatDate(row.expiresAt, lang),
    };
  return {
    label: t("permits.field.targetDeadlineShort"),
    value: formatDate(row.targetDeadline, lang),
  };
};

export const permitNextStep = (
  row: PermitChecklistItemResponse,
  t: Translate,
  lang: string,
): string => {
  switch (row.status) {
    case "Expired":
      return t("permits.next.renew");
    case "Rejected":
      return t("permits.next.rejected");
    case "NeedMoreDocs":
      return t("permits.next.needMoreDocs");
    case "Submitted":
    case "UnderReview":
      return t("permits.next.underReview");
    case "Issued": {
      if (!row.expiresAt) return t("permits.next.valid");
      const date = formatDate(row.expiresAt, lang);
      return t(row.isExpiringSoon ? "permits.next.renewSoon" : "permits.next.validUntil", { date });
    }
    default:
      return t(row.isOverdue ? "permits.next.submitOverdue" : "permits.next.notSubmitted");
  }
};

const WORK_TASK_STATUSES = [
  "Planned",
  "InProgress",
  "Completed",
  "Verified",
  "Cancelled",
  "Disabled",
];

export const taskStatusLabel = (t: Translate, status?: string | null) =>
  status && WORK_TASK_STATUSES.includes(status) ? t(taskStatusKey(status)) : (status ?? "—");
