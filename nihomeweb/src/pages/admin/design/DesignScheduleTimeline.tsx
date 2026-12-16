import { Diamond, Link2 } from "lucide-react";
import { Badge } from "@/components/ui/badge";
import { useI18n } from "@/lib/i18n";
import type {
  DesignScheduleTaskResponse,
  OperationalProjectMemberResponse,
} from "@/services/adminApi";
import { formatDate } from "@/lib/displaySettings";
import { InfoTip } from "@/components/ui/info-tip";

interface Props {
  tasks: DesignScheduleTaskResponse[];
  members: OperationalProjectMemberResponse[];
}

const day = 86_400_000;
const timestamp = (value: string) => Date.parse(`${value.slice(0, 10)}T00:00:00Z`);

export const DesignScheduleTimeline = ({ tasks, members }: Props) => {
  const { t, lang } = useI18n();
  if (!tasks.length)
    return (
      <div className="bg-blueprint-grid rounded-xl border border-dashed border-border p-8 text-center text-sm text-muted-foreground">
        {t("designProjects.schedule.timeline.empty")}
      </div>
    );

  const start = Math.min(...tasks.map((task) => timestamp(task.plannedStart)));
  const end = Math.max(...tasks.map((task) => timestamp(task.plannedEnd)));
  const totalDays = Math.max(1, Math.round((end - start) / day) + 1);
  const format = (value: number) =>
    formatDate(value, lang, { dateStyle: "medium", timeZone: "UTC" });
  const taskById = new Map(tasks.map((task) => [task.id, task]));
  const memberById = new Map(members.map((member) => [member.id, member]));

  return (
    <section
      className="erp-surface rounded-xl border border-border border-t-[3px] border-t-violet-500 bg-card p-5"
      aria-labelledby="design-schedule-timeline-title"
    >
      <div className="flex flex-wrap items-end justify-between gap-2">
        <div>
          <h3
            id="design-schedule-timeline-title"
            className="flex items-center gap-2 font-semibold text-foreground"
          >
            {t("designProjects.schedule.timeline.title")}
            <InfoTip>{t("designProjects.schedule.timeline.description")}</InfoTip>
          </h3>
        </div>
        <span className="rounded-md border border-border/70 bg-workspace/60 px-2 py-0.5 font-mono text-xs tabular-nums text-muted-foreground">
          {format(start)} – {format(end)}
        </span>
      </div>
      <div
        className="mt-4 overflow-x-auto pb-2"
        role="region"
        aria-labelledby="design-schedule-timeline-title"
        tabIndex={0}
      >
        <div className="min-w-[720px] space-y-2">
          {tasks.map((task) => {
            const left = ((timestamp(task.plannedStart) - start) / day / totalDays) * 100;
            const duration =
              Math.round((timestamp(task.plannedEnd) - timestamp(task.plannedStart)) / day) + 1;
            const width = Math.max(1.5, (duration / totalDays) * 100);
            return (
              <article
                key={task.id}
                className="grid grid-cols-[240px_1fr] items-center gap-3 rounded-lg border border-border/70 bg-workspace/30 p-2.5 transition-colors hover:bg-sky-50/40"
              >
                <div className="min-w-0">
                  <div className="flex items-center gap-1.5">
                    {task.isMilestone ? (
                      <Diamond className="h-3.5 w-3.5 shrink-0 fill-warning text-warning-strong" />
                    ) : null}
                    <strong className="truncate text-sm text-foreground">{task.name}</strong>
                  </div>
                  <p className="mt-0.5 truncate text-xs text-muted-foreground">
                    <span className="font-mono font-medium text-violet-700">{task.code}</span> ·{" "}
                    {memberById.get(task.assigneeMemberId)?.userName ??
                      t("designProjects.schedule.value.unknown")}
                  </p>
                </div>
                <div>
                  <div
                    className="relative h-8 rounded bg-muted"
                    aria-label={`${task.name}: ${task.plannedStart} – ${task.plannedEnd}`}
                  >
                    <div
                      className={
                        task.overdue
                          ? "absolute top-1 h-6 rounded bg-destructive"
                          : "absolute top-1 h-6 rounded bg-info"
                      }
                      style={{ left: `${left}%`, width: `${width}%` }}
                    >
                      <div
                        className="h-full rounded bg-success/80"
                        style={{ width: `${task.progressPercent}%` }}
                      />
                    </div>
                  </div>
                  {task.predecessorTaskIds.length ? (
                    <div className="mt-1 flex flex-wrap items-center gap-1 text-xs text-muted-foreground">
                      <Link2 className="h-3 w-3" />
                      <span>{t("designProjects.schedule.timeline.after")}</span>
                      {task.predecessorTaskIds.map((id) => (
                        <Badge key={id} variant="outline" className="px-1 py-0 font-mono text-xs">
                          {taskById.get(id)?.code ?? `#${id}`}
                        </Badge>
                      ))}
                    </div>
                  ) : null}
                </div>
              </article>
            );
          })}
        </div>
      </div>
    </section>
  );
};
