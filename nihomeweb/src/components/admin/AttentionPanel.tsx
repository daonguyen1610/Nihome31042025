import { useQuery } from "@tanstack/react-query";
import { Link } from "react-router-dom";
import { ArrowRight, CheckCircle2, ChevronRight } from "lucide-react";
import { ListSkeleton, PageError } from "@/components/PageState";
import { StatusPill } from "@/components/admin/StatusPill";
import { useI18n } from "@/lib/i18n";
import { formatDate } from "@/lib/displaySettings";
import { cn } from "@/lib/utils";
import { myWorkApi, type MyWorkItem } from "@/services/admin/myWorkApi";
import { groupNumber } from "@/lib/numberFormat";

const SHOWN = 5;
const urgency = (item: MyWorkItem) =>
  (item.isOverdue ? 1000 + (item.overdueDays ?? 0) : 0) +
  (item.isPriority ? 500 : 0) +
  (item.isDueSoon ? 100 : 0);

/** What is waiting for this person, most urgent first: the first thing the dashboard says. */
export function AttentionPanel() {
  const { t, lang } = useI18n();
  const query = useQuery({
    queryKey: ["dashboard-my-work"],
    queryFn: async () => (await myWorkApi.get()).data,
  });
  const open = (query.data?.items ?? []).filter((item) => item.isOpen);
  const urgent = open.toSorted((a, b) => urgency(b) - urgency(a));
  const counts = [
    {
      label: t("dash.attention.overdue"),
      value: open.filter((item) => item.isOverdue).length,
      tone: "text-danger-strong",
      surface: "border-danger/30 bg-danger-soft",
      topBar: "border-t-danger/50",
    },
    {
      label: t("dash.attention.dueSoon"),
      value: open.filter((item) => item.isDueSoon && !item.isOverdue).length,
      tone: "text-warning-strong",
      surface: "border-warning/40 bg-warning-soft",
      topBar: "border-t-warning/50",
    },
    {
      label: t("dash.attention.open"),
      value: open.length,
      tone: "text-foreground",
      surface: "",
      topBar: "border-t-info/50",
    },
  ];

  return (
    <section
      className="erp-surface flex h-full flex-col overflow-hidden rounded-xl border border-border/85 bg-card"
      aria-labelledby="dash-attention-title"
    >
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 bg-workspace/70 px-4 py-3">
        <div className="flex items-center gap-2">
          <h2 id="dash-attention-title" className="text-sm font-semibold tracking-tight">
            {t("dash.attention.title")}
          </h2>
          {!query.isLoading && !query.isError && open.length > 0 && (
            <span className="inline-flex items-center rounded-md bg-brand-soft px-1.5 py-0.5 font-mono text-[11px] font-medium tabular-nums text-brand">
              {groupNumber(open.length)}
            </span>
          )}
        </div>
        <Link
          to="/admin/my-work"
          className="inline-flex items-center gap-1 text-xs font-medium text-brand hover:underline pointer-coarse:min-h-11"
        >
          {t("dash.attention.all")} <ArrowRight className="h-3.5 w-3.5" aria-hidden />
        </Link>
      </div>
      {query.isLoading ? (
        <div className="p-4">
          <ListSkeleton />
        </div>
      ) : query.isError ? (
        <div className="p-4">
          <PageError message={t("myWork.loadError")} onRetry={() => void query.refetch()} />
        </div>
      ) : (
        <div className="flex flex-1 flex-col">
          <dl className="grid grid-cols-3 divide-x divide-border/80 border-b border-border/80">
            {counts.map((count) => (
              // Jobber-style 3px semantic top accent appears only when items need attention.
              <div
                key={count.label}
                className={cn(
                  "flex flex-col-reverse justify-end border-t-[3px] px-4 py-3 transition-colors",
                  count.value > 0 ? count.topBar : "border-t-transparent",
                  count.value > 0 && count.tone === "text-danger-strong" && "bg-danger-soft/55",
                  count.value > 0 && count.tone === "text-warning-strong" && "bg-warning-soft/55",
                )}
              >
                <dt className="mt-0.5 text-xs font-medium text-muted-foreground">{count.label}</dt>
                <dd
                  className={cn(
                    "text-2xl font-semibold tracking-tight tabular-nums leading-none",
                    count.value > 0 ? count.tone : "text-foreground",
                  )}
                >
                  {groupNumber(count.value)}
                </dd>
              </div>
            ))}
          </dl>
          {urgent.length === 0 ? (
            <div className="bg-blueprint-grid flex flex-1 flex-col items-center justify-center gap-2.5 px-6 py-8 text-center">
              <span className="flex h-10 w-10 items-center justify-center rounded-xl bg-success-soft text-success-strong ring-1 ring-inset ring-success/30 shadow-xs">
                <CheckCircle2 className="h-5 w-5" strokeWidth={2} aria-hidden />
              </span>
              <p className="max-w-sm text-[13px] font-medium text-muted-foreground">
                {t("dash.attention.none")}
              </p>
            </div>
          ) : (
            <ul className="divide-y divide-border/80">
              {urgent.slice(0, SHOWN).map((item) => (
                <li key={`${item.source}-${item.id}`}>
                  <Link
                    to={item.linkUrl}
                    className="group flex flex-wrap items-center gap-x-3 gap-y-1.5 px-4 py-2.5 transition-colors hover:bg-workspace/70 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring"
                  >
                    <span
                      className={cn(
                        "h-2 w-2 shrink-0 rounded-full",
                        item.isOverdue
                          ? "bg-danger-strong"
                          : item.isDueSoon
                            ? "bg-warning-strong"
                            : "bg-muted-foreground/40",
                      )}
                      aria-hidden
                    />
                    <span className="min-w-0 flex-1 basis-52">
                      <span className="block text-sm font-medium text-foreground group-hover:text-primary transition-colors">
                        {item.title}
                      </span>
                      <span className="mt-0.5 flex flex-wrap items-center gap-1.5 text-xs text-muted-foreground">
                        {item.code && (
                          <span className="inline-flex items-center rounded border border-border bg-muted/60 px-1 py-0.2 font-mono text-[11px] font-medium text-foreground/80">
                            {item.code}
                          </span>
                        )}
                        <span className="truncate">
                          {[item.containerCode, item.containerName].filter(Boolean).join(" · ")}
                        </span>
                      </span>
                      {item.relation === "Created" && item.assigneeName && (
                        <span className="mt-0.5 block text-xs font-medium text-foreground/80">
                          {t("myWork.assignedTo", { name: item.assigneeName })}
                        </span>
                      )}
                    </span>
                    <span className="flex items-center gap-2 shrink-0">
                      {item.isOverdue ? (
                        <StatusPill tone="danger">
                          {t("myWork.overdueDays", { days: item.overdueDays ?? 0 })}
                        </StatusPill>
                      ) : item.plannedEnd ? (
                        <StatusPill tone={item.isDueSoon ? "warning" : "neutral"}>
                          {t("myWork.due", {
                            date: formatDate(item.plannedEnd, lang, { timeZone: "UTC" }),
                          })}
                        </StatusPill>
                      ) : null}
                      <ChevronRight
                        className="h-4 w-4 text-muted-foreground/60 transition-transform group-hover:translate-x-0.5 group-hover:text-foreground"
                        aria-hidden
                      />
                    </span>
                  </Link>
                </li>
              ))}
            </ul>
          )}
        </div>
      )}
    </section>
  );
}
