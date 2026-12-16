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
    },
    {
      label: t("dash.attention.dueSoon"),
      value: open.filter((item) => item.isDueSoon && !item.isOverdue).length,
      tone: "text-warning-strong",
      surface: "border-warning/40 bg-warning-soft",
    },
    { label: t("dash.attention.open"), value: open.length, tone: "text-foreground", surface: "" },
  ];

  return (
    <section
      className="flex h-full flex-col overflow-hidden rounded-xl border border-border/90 bg-card shadow-[0_1px_2px_rgba(22,25,32,0.03)]"
      aria-labelledby="dash-attention-title"
    >
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-border/80 bg-workspace/60 px-4 py-3">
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
          <dl className="grid grid-cols-3 divide-x divide-border border-b border-border">
            {counts.map((count) => (
              // Colour only when something waits, so a quiet day stays quiet.
              <div
                key={count.label}
                className={cn(
                  "flex flex-col-reverse justify-end px-4 py-3",
                  count.value > 0 && count.surface && "bg-opacity-60",
                  count.value > 0 && count.tone === "text-danger-strong" && "bg-danger-soft/65",
                  count.value > 0 && count.tone === "text-warning-strong" && "bg-warning-soft/65",
                )}
              >
                <dt className="mt-0.5 text-xs font-medium text-muted-foreground">{count.label}</dt>
                <dd
                  className={cn(
                    "text-2xl font-bold tracking-tight tabular-nums leading-none",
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
              <span className="flex h-9 w-9 items-center justify-center rounded-lg border border-border bg-card text-success-strong shadow-[0_1px_2px_rgba(22,25,32,0.05)]">
                <CheckCircle2 className="h-4.5 w-4.5" strokeWidth={1.85} aria-hidden />
              </span>
              <p className="max-w-sm text-[13px] font-medium text-foreground/75">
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
                      <span className="mt-0.5 block text-xs text-muted-foreground">
                        {[item.code, item.containerCode, item.containerName]
                          .filter(Boolean)
                          .join(" · ")}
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
