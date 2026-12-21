import type { Timeline } from "@/lib/scheduleTimeline";
import { cn } from "@/lib/utils";

/** A month or year stays readable while its band is scrolled under the name column. */
const STICKY_LABEL =
  "sticky left-[var(--gantt-name,0px)] block w-max max-w-full truncate px-1 text-xs text-muted-foreground";

/** Year and month bands, or day labels on a short range, with the today line. */
export function TimelineHeader({ timeline }: { timeline: Timeline }) {
  return (
    <div className="relative h-9">
      {timeline.days.length ? (
        <div className="flex h-full items-stretch" data-testid="schedule-days">
          {timeline.days.map((date, index) => (
            <div key={index} title={date} className="relative min-w-0 flex-1 border-l">
              {index % Math.ceil(timeline.total / 4) === 0 &&
                (timeline.total - index) * 4 >= timeline.total && (
                  <span className="pointer-events-none absolute left-1 top-2 z-[1] whitespace-nowrap bg-card text-xs tabular-nums">
                    {date}
                  </span>
                )}
            </div>
          ))}
        </div>
      ) : (
        <>
          {timeline.years.map((year) => (
            <div
              key={year.key}
              className="absolute top-0 h-4 overflow-x-clip border-l border-border/60"
              style={{ left: `${year.left}%`, width: `${year.width}%` }}
            >
              <span className={cn(STICKY_LABEL, "leading-4")}>{year.label}</span>
            </div>
          ))}
          {timeline.months.map((month, index) => {
            // Partial edge columns are too narrow for a label; the year band still covers them.
            const labelled =
              (!month.partial || timeline.months.length === 1) && index % timeline.labelEvery === 0;
            const span = Math.min(timeline.labelEvery, timeline.months.length - index);
            return (
              <div
                key={month.key}
                className="absolute bottom-0 top-4 overflow-x-clip border-l border-border/60"
                style={{ left: `${month.left}%`, width: `${month.width}%` }}
              >
                {labelled && (
                  <span
                    className={cn(STICKY_LABEL, "leading-5")}
                    style={{ maxWidth: `${span * 100}%` }}
                  >
                    {month.label}
                  </span>
                )}
              </div>
            );
          })}
        </>
      )}
      <TodayLine timeline={timeline} />
    </div>
  );
}

export function TodayLine({ timeline }: { timeline: Timeline }) {
  if (timeline.todayLeft == null) return null;
  return (
    <span
      className="absolute inset-y-0 w-px bg-info"
      style={{ left: `${timeline.todayLeft}%` }}
      aria-hidden
    />
  );
}
