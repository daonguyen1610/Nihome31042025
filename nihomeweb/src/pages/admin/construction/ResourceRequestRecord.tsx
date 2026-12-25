import type { ReactNode } from "react";
import {
  ArrowRight,
  CalendarDays,
  CheckCircle2,
  ListTree,
  Package,
  Truck,
  type LucideIcon,
} from "lucide-react";
import { LateRequestNote } from "@/components/admin/LateRequestNote";
import { MaterialSampleWarnings } from "@/components/admin/MaterialSampleWarnings";
import { approvalHistoryTitle, isBoqExcessState } from "@/lib/approvalHistory";
import { formatDate, formatDateTime, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import type { ConstructionResourceRequestResponse } from "@/services/admin/types/operationalProjects";

type Row = ConstructionResourceRequestResponse;
type Translate = ReturnType<typeof useI18n>["t"];

const FINISHED_STATUSES = ["CmApproved", "ResourceApproved", "MaterialRequestSubmitted"];

function handoffKey(row: Row) {
  if (row.suppliedAt) return "Supplied";
  return row.procurementContractId ? "ContractLinked" : row.handoffStatus;
}

function nextStep(t: Translate, row: Row) {
  if (row.suppliedAt) return t("construction.resource.next.Supplied");
  if (row.waitingForVariation) return t("construction.resource.next.WaitingForVariation");
  const name = row.approvalSteps?.[row.status === "PendingResourceSiteCheck" ? 0 : 1]?.approverName;
  return t(`construction.resource.next.${row.status}`, { name: name ?? "—" });
}

/** Whole days from today to the need-by date, both read as plain calendar dates. */
function daysUntil(date: string) {
  const today = new Date().toLocaleDateString("en-CA");
  return Math.round((Date.parse(date.slice(0, 10)) - Date.parse(today)) / 86_400_000);
}

function timeline(t: Translate, row: Row) {
  const info = row.record;
  if (!info) return [];
  const history = row.approvalHistory ?? [];
  const events = history.map((entry) => ({
    at: entry.at,
    title: approvalHistoryTitle(t, entry, "construction.status"),
    by: entry.userName,
    note: entry.reason,
    code: isBoqExcessState(entry.state),
  }));
  const add = (at: string | null | undefined, title: string, by?: string | null, note?: string) => {
    if (at) events.push({ at, title, by, note, code: false });
  };
  add(info.createdAt, t("construction.resource.event.created"), info.createdByName);
  if (!history.some((entry) => entry.state.startsWith("PendingResource"))) {
    add(info.submittedAt, t("construction.resource.event.submitted"), info.submittedByName);
  }
  if (row.status === "CmApproved" || row.status === "CmRejected") {
    add(
      info.cmReviewedAt,
      t(`construction.status.${row.status}`),
      info.cmReviewedByName,
      row.cmDecisionReason ?? undefined,
    );
  }
  add(row.suppliedAt, t("construction.handoff.Supplied"), info.suppliedByName);
  return events.sort((a, b) => Date.parse(a.at) - Date.parse(b.at));
}

function Figure({
  icon: Icon,
  label,
  children,
}: {
  icon: LucideIcon;
  label: string;
  children: ReactNode;
}) {
  return (
    <div className="flex min-w-0 gap-3 bg-card p-4">
      <Icon aria-hidden className="mt-0.5 hidden h-5 w-5 shrink-0 text-muted-foreground sm:block" />
      <div className="min-w-0">
        <dt className="text-xs text-muted-foreground">{label}</dt>
        <dd className="mt-1 break-words text-base font-semibold">{children}</dd>
      </div>
    </div>
  );
}

function Facts({
  title,
  items,
}: {
  title: string;
  items: (readonly [string, ReactNode] | null)[];
}) {
  return (
    <section className="space-y-3 p-4">
      <h2 className="text-sm font-semibold">{title}</h2>
      <dl className="space-y-3">
        {items.map(
          (item) =>
            item && (
              <div key={item[0]} className="grid grid-cols-[8.5rem_minmax(0,1fr)] gap-3 text-sm">
                <dt className="text-muted-foreground">{item[0]}</dt>
                <dd className="break-words">{item[1] || "—"}</dd>
              </div>
            ),
        )}
      </dl>
    </section>
  );
}

export function ResourceRequestRecord({
  row,
  projectId,
  back,
  badges,
  actions,
  fallback,
  referencesError,
}: {
  row?: Row;
  projectId: number;
  back: ReactNode;
  badges: ReactNode;
  actions: ReactNode;
  fallback: ReactNode;
  referencesError: ReactNode;
}) {
  const { t, lang } = useI18n();
  const finished = !!row && (!!row.suppliedAt || FINISHED_STATUSES.includes(row.status));
  const NextIcon = finished ? CheckCircle2 : ArrowRight;
  const days = row && !row.suppliedAt && row.status !== "CmRejected" && daysUntil(row.needByDate);
  const info = row?.record;
  const events = row ? timeline(t, row) : [];

  return (
    <div className="space-y-4" data-testid="construction-resource-detail">
      <section className="erp-surface space-y-3 rounded-xl border border-t-[3px] border-t-warning bg-card p-4 sm:p-5">
        {back}
        {row && (
          <div className="flex flex-wrap items-start justify-between gap-4">
            <div className="min-w-0 flex-1 basis-80 space-y-3">
              <h1 className="flex flex-wrap items-center gap-2 text-xl font-semibold">
                <span className="rounded-md border border-warning/30 bg-warning-soft px-2 py-1 font-mono text-sm text-warning-strong">
                  {row.code}
                </span>
                {t(`construction.resource.recordTitle.${row.type}`)}
              </h1>
              <p className="max-w-prose break-words">{row.reason}</p>
              <div className="flex flex-wrap items-center gap-x-3 gap-y-2">
                {badges}
                <p className="flex items-center gap-2 text-sm font-medium">
                  <NextIcon
                    aria-hidden
                    className={`h-4 w-4 shrink-0 ${finished ? "text-success-strong" : "text-primary"}`}
                  />
                  {nextStep(t, row)}
                </p>
              </div>
            </div>
            {actions}
          </div>
        )}
      </section>
      {referencesError}
      {!row ? (
        fallback
      ) : (
        <>
          <dl className="erp-surface grid grid-cols-2 gap-px overflow-hidden rounded-xl border bg-border lg:grid-cols-4">
            <Figure icon={Package} label={t("construction.resource.quantity")}>
              {formatNumber(row.quantity)} {row.unit}
            </Figure>
            <Figure icon={CalendarDays} label={t("construction.resource.needBy")}>
              {formatDate(row.needByDate, lang)}
              {typeof days === "number" && (
                <span
                  className={`block text-sm font-medium ${days < 0 ? "text-danger-strong" : "text-muted-foreground"}`}
                >
                  {t(
                    days < 0 ? "construction.resource.daysLate" : "construction.resource.daysLeft",
                    { days: Math.abs(days) },
                  )}
                </span>
              )}
            </Figure>
            <Figure icon={ListTree} label={t("construction.common.wbs")}>
              {row.wbsCode || "—"}
            </Figure>
            <Figure icon={Truck} label={t("construction.resource.handoff")}>
              {t(`construction.handoff.${handoffKey(row)}`)}
            </Figure>
          </dl>
          <MaterialSampleWarnings
            projectId={projectId}
            lines={[{ warnings: row.materialSampleWarnings }]}
          />
          <LateRequestNote entries={row.approvalHistory} />
          <div className="grid items-start gap-4 xl:grid-cols-[minmax(0,1fr)_352px]">
            <div className="erp-surface divide-y rounded-xl border bg-card xl:order-2">
              <Facts
                title={t("construction.resource.section.request")}
                items={[
                  row.type === "Material"
                    ? [t("construction.resource.boqLine"), info?.boqLine]
                    : null,
                  row.submittedAmount != null
                    ? [
                        t("construction.resource.estimatedValue"),
                        <>
                          {formatNumber(row.submittedAmount)} ₫
                          {row.submittedWithoutPrice && (
                            <span className="block text-muted-foreground">
                              {t("construction.resource.submittedWithoutPrice")}
                            </span>
                          )}
                        </>,
                      ]
                    : null,
                  [t("construction.resource.createdBy"), info?.createdByName],
                ]}
              />
              <Facts
                title={t("construction.resource.section.people")}
                items={[
                  [t("construction.resource.siteUser"), info?.responsibleSiteUserName],
                  [t("construction.resource.procurementUser"), info?.assignedProcurementUserName],
                  ...(row.approvalSteps ?? []).map(
                    (step) => [step.name, step.approverName] as const,
                  ),
                ]}
              />
            </div>
            <section className="erp-surface rounded-xl border bg-card p-4 sm:p-5">
              <h2 className="text-sm font-semibold">{t("procurement.request.detail.history")}</h2>
              <ol className="mt-4">
                {events.map((event, index) => (
                  <li
                    key={`${event.at}-${index}`}
                    className="relative pb-5 pl-6 last:pb-0 before:absolute before:bottom-0 before:left-[5px] before:top-4 before:w-px before:bg-border last:before:hidden"
                  >
                    <span
                      aria-hidden
                      className={`absolute left-0 top-1.5 h-[11px] w-[11px] rounded-full border-2 ${index === events.length - 1 ? "border-primary bg-primary" : "border-border bg-card"}`}
                    />
                    <p className="text-sm font-medium">{event.title}</p>
                    <p className="text-xs text-muted-foreground">
                      {[event.by, formatDateTime(event.at, lang)].filter(Boolean).join(" · ")}
                    </p>
                    {event.note && (
                      <p
                        className={`mt-2 max-w-prose whitespace-pre-wrap rounded-md bg-muted px-3 py-2 text-sm [overflow-wrap:anywhere] ${event.code ? "font-mono" : ""}`}
                      >
                        {event.note}
                      </p>
                    )}
                  </li>
                ))}
              </ol>
            </section>
          </div>
        </>
      )}
    </div>
  );
}
