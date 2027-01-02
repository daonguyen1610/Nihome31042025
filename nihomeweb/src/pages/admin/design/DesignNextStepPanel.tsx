import { useCallback, useEffect, useState } from "react";
import { ArrowRight } from "lucide-react";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { useUiError } from "@/hooks/useUiError";
import { formatDate, formatNumber } from "@/lib/displaySettings";
import { InlineWarning, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { ListPagination } from "@/components/admin/ListPagination";
import {
  adminApi,
  type DesignProjectResponse,
  type DesignProjectStage,
  type DesignScheduleResponse,
} from "@/services/adminApi";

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

const MY_WORK_PAGE_SIZE = 100;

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
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [mine, setMine] = useState<DesignScheduleResponse | null>(null);
  const [minePending, setMinePending] = useState(false);
  const [counts, setCounts] = useState<Counts>({});
  const [error, setError] = useState<string | null>(null);

  const getMyPage = useCallback(
    (page: number) =>
      project.operationalProjectId
        ? adminApi
            .getDesignSchedule(project.operationalProjectId, {
              designProjectId: project.id,
              assignedToMe: true,
              page,
              pageSize: MY_WORK_PAGE_SIZE,
            })
            .then(({ data }) => data)
        : Promise.resolve(null),
    [project.id, project.operationalProjectId],
  );

  const openMyPage = useCallback(
    async (page: number) => {
      setMinePending(true);
      setError(null);
      try {
        setMine(await getMyPage(page));
      } catch (failure) {
        setError(uiError(failure));
      } finally {
        setMinePending(false);
      }
    },
    [getMyPage, uiError],
  );

  const load = useCallback(async () => {
    setError(null);
    const scheduleId = project.operationalProjectId;
    const schedule = (filter: { pendingApprovalOnly?: boolean; overdueOnly?: boolean }) =>
      scheduleId
        ? adminApi
            .getDesignSchedule(scheduleId, { designProjectId: project.id, pageSize: 1, ...filter })
            .then(({ data }) => data.tasks.totalCount)
        : Promise.resolve(undefined);
    setMinePending(Boolean(scheduleId));
    const [pending, overdue, reviews, mySchedule] = await Promise.allSettled([
      schedule({ pendingApprovalOnly: true }),
      schedule({ overdueOnly: true }),
      adminApi.listDesignReviews(project.id).then(({ data }) => data),
      getMyPage(1),
    ]);
    setMine(mySchedule.status === "fulfilled" ? mySchedule.value : null);
    setMinePending(false);
    const failure = [pending, overdue, reviews, mySchedule].find(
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
  }, [getMyPage, project.id, project.operationalProjectId, uiError]);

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
    <>
      <section className="space-y-3 p-5" aria-labelledby="design-my-work-title">
        <h2 id="design-my-work-title" className="text-sm font-semibold">
          {t("designProjects.overview.mine.title")}
        </h2>
        {minePending ? (
          <PageLoading />
        ) : mine ? (
          <>
            {mine.tasks.items.length ? (
              <ul className="divide-y divide-border">
                {mine.tasks.items.map((task) => {
                  const done = task.status === "Completed" && task.approvalStatus === "Approved";
                  const status = done
                    ? "done"
                    : task.status === "NotStarted"
                      ? "notStarted"
                      : "doing";
                  const detail =
                    task.approvalStatus === "Pending"
                      ? "pending"
                      : task.approvalStatus === "Rejected"
                        ? "rejected"
                        : task.status === "OnHold"
                          ? "onHold"
                          : task.status === "WaitingForDepartment"
                            ? "waiting"
                            : null;
                  return (
                    <li key={task.id} className="grid gap-1 py-2 text-sm sm:grid-cols-[1fr_auto]">
                      <span className="font-medium">{task.name}</span>
                      <span>{t(`designProjects.overview.mine.${status}`)}</span>
                      {detail && (
                        <span className="text-muted-foreground">
                          {t(`designProjects.overview.mine.${detail}`)}
                          {detail === "rejected" &&
                            task.reviewComment &&
                            " · " + task.reviewComment}
                        </span>
                      )}
                      <span
                        className={task.overdue ? "text-danger-strong" : "text-muted-foreground"}
                      >
                        {t("designProjects.overview.mine.due", {
                          date: formatDate(task.plannedEnd, lang),
                        })}
                        {task.overdue && " · " + t("designProjects.overview.mine.overdue")}
                      </span>
                    </li>
                  );
                })}
              </ul>
            ) : (
              <p className="text-sm text-muted-foreground">
                {t("designProjects.overview.mine.empty")}
              </p>
            )}
            {mine.tasks.totalCount > MY_WORK_PAGE_SIZE && (
              <ListPagination
                page={mine.tasks.page}
                pageSize={MY_WORK_PAGE_SIZE}
                total={mine.tasks.totalCount}
                onPageChange={openMyPage}
              />
            )}
          </>
        ) : (
          <p className="text-sm text-muted-foreground">
            {!error && project.operationalProjectId
              ? t("designProjects.overview.mine.noAccess")
              : t("designProjects.overview.mine.unavailable")}
          </p>
        )}
      </section>
      <section className="p-5" aria-labelledby="design-next-step-title">
        <div className="flex flex-wrap items-start justify-between gap-3">
          <div className="min-w-0">
            <h2 id="design-next-step-title" className="text-sm font-semibold text-foreground">
              {t("designProjects.overview.mine.dossierProgress")}
            </h2>
            <p className="mt-1 text-sm text-muted-foreground">
              {t(`designProjects.overview.nextStep.${project.currentStage}`)}
            </p>
            {mine &&
              (mine.progressPercent != null ? (
                <p className="mt-2 text-sm">
                  {t("designProjects.overview.mine.progress", {
                    percent: formatNumber(mine.progressPercent),
                  })}
                </p>
              ) : (
                <div className="mt-2 flex flex-wrap items-center gap-2">
                  <p className="text-sm text-muted-foreground">
                    {t("designProjects.overview.mine.noProgress")}
                  </p>
                  <Button variant="outline" size="sm" onClick={() => onOpenTab("schedule")}>
                    {t("designProjects.detail.tab.schedule")}
                  </Button>
                </div>
              ))}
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
          <dl className="mt-4 grid grid-cols-2 gap-x-6 gap-y-4 md:grid-cols-4">
            {waiting.map(([key, tab]) => {
              const count = counts[key] ?? 0;
              return (
                <div key={key} className="min-w-0">
                  <dt className="text-xs text-muted-foreground">
                    {t(`designProjects.overview.count.${key}`)}
                  </dt>
                  <dd className="mt-1">
                    <button
                      type="button"
                      className={cn(
                        "text-2xl font-semibold tabular-nums underline-offset-4 hover:underline",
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
    </>
  );
}
