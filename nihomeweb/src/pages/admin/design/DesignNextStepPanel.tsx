import { useCallback, useEffect, useState } from "react";
import { ArrowRight } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useUiError } from "@/hooks/useUiError";
import { formatNumber } from "@/lib/displaySettings";
import { InlineWarning } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { adminApi, type DesignProjectResponse, type DesignProjectStage } from "@/services/adminApi";

/** Tab that holds the work which moves each stage forward. */
const NEXT_STEP_TAB: Record<DesignProjectStage, string> = {
  Concept: "concept",
  BasicDesign: "basic",
  ShopDrawing: "shop",
  Completed: "ifc",
};

type Counts = {
  tasksPending?: number;
  tasksOverdue?: number;
  reviewsInternal?: number;
  reviewsClient?: number;
};

const isForbidden = (reason: unknown) =>
  (reason as { response?: { status?: number } })?.response?.status === 403;

/** Overview card: what moves the dossier forward and what is waiting on someone. */
export function DesignNextStepPanel({
  project,
  onOpenTab,
}: {
  project: DesignProjectResponse;
  onOpenTab: (tab: string) => void;
}) {
  const { t } = useI18n();
  const uiError = useUiError();
  const [counts, setCounts] = useState<Counts>({});
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    const scheduleId = project.operationalProjectId;
    const schedule = (filter: { pendingApprovalOnly?: boolean; overdueOnly?: boolean }) =>
      scheduleId
        ? adminApi
            .getDesignSchedule(scheduleId, { designProjectId: project.id, pageSize: 1, ...filter })
            .then(({ data }) => data.tasks.totalCount)
        : Promise.resolve(undefined);
    const [pending, overdue, reviews] = await Promise.allSettled([
      schedule({ pendingApprovalOnly: true }),
      schedule({ overdueOnly: true }),
      adminApi.listDesignReviews(project.id).then(({ data }) => data),
    ]);
    const failure = [pending, overdue, reviews].find(
      (result): result is PromiseRejectedResult =>
        result.status === "rejected" && !isForbidden(result.reason),
    );
    if (failure) setError(uiError(failure.reason));
    const reviewList = reviews.status === "fulfilled" ? reviews.value : null;
    setCounts({
      tasksPending: pending.status === "fulfilled" ? pending.value : undefined,
      tasksOverdue: overdue.status === "fulfilled" ? overdue.value : undefined,
      reviewsInternal: reviewList?.filter((review) => review.status === "InternalReview").length,
      reviewsClient: reviewList?.filter((review) => review.status === "SubmittedToClient").length,
    });
  }, [project.id, project.operationalProjectId, uiError]);

  useEffect(() => {
    void load();
  }, [load]);

  const nextTab = NEXT_STEP_TAB[project.currentStage];
  const waiting = (
    [
      ["tasksPending", "schedule"],
      ["tasksOverdue", "schedule"],
      ["reviewsInternal", "reviews"],
      ["reviewsClient", "reviews"],
    ] as const
  ).filter(([key]) => counts[key] !== undefined);

  return (
    <section
      className="rounded-xl border border-border/80 bg-card p-5 shadow-[0_2px_10px_-3px_rgba(15,23,42,0.06)]"
      aria-labelledby="design-next-step-title"
    >
      <div className="flex flex-wrap items-start justify-between gap-3">
        <div className="min-w-0">
          <h2 id="design-next-step-title" className="text-base font-semibold text-foreground">
            {t("designProjects.overview.nextStep.title")}
          </h2>
          <p className="mt-1 text-sm text-muted-foreground">
            {t(`designProjects.overview.nextStep.${project.currentStage}`)}
          </p>
        </div>
        {project.currentStage !== "Completed" && (
          <Button variant="outline" size="sm" onClick={() => onOpenTab(nextTab)}>
            {t(`designProjects.detail.tab.${nextTab}`)}
            <ArrowRight className="ml-1 h-4 w-4" aria-hidden />
          </Button>
        )}
      </div>

      {error && (
        <div className="mt-4">
          <InlineWarning message={error} onRetry={() => void load()} />
        </div>
      )}
      {waiting.length > 0 && (
        <dl className="mt-4 grid grid-cols-2 gap-3 md:grid-cols-4">
          {waiting.map(([key, tab]) => {
            const count = counts[key] ?? 0;
            const alertTone =
              count > 0 && key === "tasksOverdue"
                ? "border-danger/30 bg-danger-soft"
                : count > 0
                  ? "border-warning/30 bg-warning-soft"
                  : "border-border/80 bg-workspace/70";
            return (
              <div key={key} className={cn("rounded-lg border px-3.5 py-2.5", alertTone)}>
                <dt className="text-xs font-medium text-muted-foreground">
                  {t(`designProjects.overview.count.${key}`)}
                </dt>
                <dd className="mt-1">
                  <button
                    type="button"
                    className={cn(
                      "text-2xl font-bold tabular-nums underline-offset-4 hover:underline",
                      count > 0 && key === "tasksOverdue"
                        ? "text-danger-strong"
                        : count > 0
                          ? "text-warning-strong"
                          : "text-foreground",
                    )}
                    onClick={() => onOpenTab(tab)}
                    aria-label={`${t(`designProjects.overview.count.${key}`)}: ${formatNumber(count)}`}
                  >
                    {formatNumber(count)}
                  </button>
                </dd>
              </div>
            );
          })}
        </dl>
      )}
    </section>
  );
}
