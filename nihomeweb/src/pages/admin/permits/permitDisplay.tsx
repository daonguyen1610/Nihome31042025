import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { Badge } from "@/components/ui/badge";
import { formatDate as formatDateInZone } from "@/lib/displaySettings";
import type { PermitChecklistItemResponse, PermitStatus } from "@/services/adminApi";

type Translate = (key: string, params?: Record<string, string | number>) => string;

const NEUTRAL = "border-border bg-muted text-muted-foreground";
const INFO = "border-info/30 bg-info-soft text-info-strong";
const WARNING = "border-warning/40 bg-warning-soft text-warning-strong";
const SUCCESS = "border-success/30 bg-success-soft text-success-strong";
const DANGER = "border-destructive/20 bg-danger-soft text-danger-strong";

const STATUS_TONE: Record<PermitStatus, string> = {
  NotStarted: NEUTRAL,
  Preparing: INFO,
  Submitted: INFO,
  UnderReview: INFO,
  NeedMoreDocs: WARNING,
  Issued: SUCCESS,
  Rejected: DANGER,
  Expired: DANGER,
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
    <Badge variant="outline" className={cn("whitespace-nowrap", STATUS_TONE[status])}>
      {t(`permits.status.${status}`)}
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
      return t("permits.next.expired");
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
  status && WORK_TASK_STATUSES.includes(status)
    ? t(`workPackages.taskStatus.${status}`)
    : (status ?? "—");
