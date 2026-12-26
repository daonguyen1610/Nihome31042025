import { StatusPill } from "@/components/admin/StatusPill";
import { useState } from "react";
import { useQueries, useQuery } from "@tanstack/react-query";
import { ChevronLeft, ChevronRight } from "lucide-react";
import { Link } from "react-router-dom";
import { PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import { formatDate, formatNumber, todayIsoDate } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { cn } from "@/lib/utils";
import { hrRequestsApi, type HrCalendarLeave } from "@/services/admin/hrRequestsApi";
import { calendarMonth, leaveRangeChunks, shiftCalendarMonth } from "./leaveCalendarDates";

const WEEKDAYS = [
  "2024-01-01",
  "2024-01-02",
  "2024-01-03",
  "2024-01-04",
  "2024-01-05",
  "2024-01-06",
  "2024-01-07",
];

const STATUS_BORDER = {
  Pending: "border-dashed",
  Approved: "border-solid",
};

/** Both are yellow; a public holiday is the deeper one. */
const HOLIDAY_FILL = "border-warning-strong/70 bg-warning/30 text-foreground";

const MOBILE_MARK = {
  holiday: "size-1.5 rounded-full bg-warning-strong",
  Pending: "w-2.5 border-b-2 border-dashed border-warning-strong",
  Approved: "w-2.5 border-b-2 border-solid border-warning-strong",
};

function calendarQuery(from: string, to: string, lang: string, revision: number) {
  return {
    queryKey: ["hr-requests-calendar", from, to, lang, revision],
    queryFn: async ({ signal }: { signal: AbortSignal }) =>
      (await hrRequestsApi.calendar({ from, to, lang }, signal)).data,
  };
}

interface LeaveCalendarProps {
  month: string;
  onMonthChange: (date: string) => void;
  revision?: number;
  requestLink?: (id: number) => string;
  picker?: { from: string; to: string; onSelect: (day: string) => void };
}

export function LeaveCalendar({
  month,
  onMonthChange,
  revision = 0,
  requestLink,
  picker,
}: LeaveCalendarProps) {
  const { t, lang } = useI18n();
  const today = todayIsoDate();
  const { from, to, weeks } = calendarMonth(month);
  const previous = shiftCalendarMonth(from, -1);
  const next = shiftCalendarMonth(from, 1);
  const [selected, setSelected] = useState(month);
  const activeDay = selected >= from && selected <= to ? selected : from;
  const calendar = useQuery(calendarQuery(from, to, lang, revision));

  const range = picker ? leaveRangeChunks(picker.from, picker.to) : [];
  const countInMonth = !!picker && range.length === 1 && picker.from >= from && picker.to <= to;
  const countQueries = useQueries({
    queries: countInMonth
      ? []
      : range.map((chunk) => calendarQuery(chunk.from, chunk.to, lang, revision)),
  });
  const countError = countQueries.some((query) => query.isError);
  const countReady = countInMonth
    ? calendar.isSuccess
    : countQueries.every((query) => query.isSuccess);
  const count = countInMonth
    ? calendar.data?.workingDays.filter((day) => day >= picker.from && day <= picker.to).length
    : countQueries.reduce((total, query) => total + (query.data?.workingDays.length ?? 0), 0);

  const monthLabel = formatDate(from, lang, { month: "long", year: "numeric" });
  const fullDate = (day: string) => formatDate(day, lang, { dateStyle: "full" });
  const statusLabel = (leave: HrCalendarLeave) => t(`hrRequests.status.${leave.status}`);
  const leaveLabel = (leave: HrCalendarLeave) =>
    t("hrRequests.calendar.leaveLabel", { name: leave.requesterName, status: statusLabel(leave) });
  const holidays = new Map(calendar.data?.holidays.map((holiday) => [holiday.date, holiday.name]));
  const workingDays = new Set(calendar.data?.workingDays);
  const leavesOn = (day: string) =>
    workingDays.has(day)
      ? (calendar.data?.leaves.filter((leave) => leave.from <= day && day <= leave.to) ?? [])
      : [];
  const activeLeaves = leavesOn(activeDay);

  function showMonth(day: string) {
    setSelected(day);
    onMonthChange(day);
  }

  return (
    <section
      className="erp-surface min-w-0 space-y-3 p-2 sm:p-4"
      aria-label={t("hrRequests.calendar.title")}
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className="text-base font-semibold first-letter:uppercase" aria-live="polite">
          {monthLabel}
        </h2>
        <div className="flex items-center gap-1">
          <Button
            type="button"
            variant="outline"
            size="icon"
            aria-label={t("hrRequests.calendar.previous")}
            disabled={previous === from}
            onClick={() => showMonth(previous)}
          >
            <ChevronLeft className="size-4" aria-hidden />
          </Button>
          <Button type="button" variant="outline" size="sm" onClick={() => showMonth(today)}>
            {t("hrRequests.calendar.today")}
          </Button>
          <Button
            type="button"
            variant="outline"
            size="icon"
            aria-label={t("hrRequests.calendar.next")}
            disabled={next === from}
            onClick={() => showMonth(next)}
          >
            <ChevronRight className="size-4" aria-hidden />
          </Button>
        </div>
      </div>
      {picker && (
        <p className="text-sm text-muted-foreground">{t("hrRequests.calendar.pickerHint")}</p>
      )}
      <ul
        className="flex flex-wrap gap-x-2 gap-y-1 text-xs"
        aria-label={t("hrRequests.calendar.legend")}
      >
        <li className={cn("flex items-center gap-1 rounded border px-1.5 py-0.5", HOLIDAY_FILL)}>
          <span aria-hidden className={cn(MOBILE_MARK.holiday, "sm:hidden")} />
          {t("hrRequests.calendar.holiday")}
        </li>
        <li className="flex items-center gap-1">
          <span aria-hidden className={cn(MOBILE_MARK.Pending, "sm:hidden")} />
          <StatusPill tone="warning">{t("hrRequests.status.Pending")}</StatusPill>
        </li>
        <li className="flex items-center gap-1">
          <span aria-hidden className={cn(MOBILE_MARK.Approved, "sm:hidden")} />
          <StatusPill tone="success">{t("hrRequests.status.Approved")}</StatusPill>
        </li>
        <li className="rounded border border-border bg-muted px-1.5 py-0.5 text-muted-foreground">
          {t("hrRequests.calendar.sunday")}
        </li>
      </ul>
      {calendar.isPending && <PageLoading />}
      {calendar.isError && (
        <PageError
          message={t("hrRequests.calendar.loadError")}
          onRetry={() => void calendar.refetch()}
        />
      )}
      {calendar.isSuccess && (
        <>
          <div
            role="table"
            aria-label={monthLabel}
            className="-mx-2 space-y-0.5 sm:mx-0 sm:space-y-1"
          >
            <div role="row" className="grid grid-cols-7 gap-0.5 sm:gap-1">
              {WEEKDAYS.map((day) => (
                <div
                  key={day}
                  role="columnheader"
                  aria-label={formatDate(day, lang, { weekday: "long" })}
                  className="min-w-0 text-center text-xs font-medium text-muted-foreground"
                >
                  {formatDate(day, lang, { weekday: "short" })}
                </div>
              ))}
            </div>
            {weeks.map((week, index) => (
              <div key={index} role="row" className="grid grid-cols-7 gap-0.5 sm:gap-1">
                {week.map((day, weekday) => {
                  if (!day) return <div key={weekday} role="cell" />;
                  const holiday = holidays.get(day);
                  const leaves = leavesOn(day);
                  const inRange = picker
                    ? !!picker.from && day >= picker.from && day <= (picker.to || picker.from)
                    : day === activeDay;
                  const approved = leaves.some((leave) => leave.status === "Approved");
                  const pending = leaves.some((leave) => leave.status === "Pending");
                  return (
                    <div key={day} role="cell" className="min-w-0">
                      <button
                        type="button"
                        aria-label={[fullDate(day), holiday, ...leaves.map(leaveLabel)]
                          .filter(Boolean)
                          .join(". ")}
                        aria-current={day === today ? "date" : undefined}
                        aria-pressed={inRange}
                        disabled={!!picker && day < today}
                        onClick={() => {
                          setSelected(day);
                          picker?.onSelect(day);
                        }}
                        className={cn(
                          "flex min-h-11 w-full min-w-0 flex-col items-center gap-0.5 rounded-md border p-0.5 text-xs hover:border-foreground/40 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-ring disabled:cursor-default sm:items-start sm:p-1.5",
                          picker ? "sm:min-h-11" : "sm:min-h-16",
                          weekday === 6 && "bg-muted text-muted-foreground",
                          leaves.length > 0 &&
                            "border-warning-strong/50 bg-warning-soft text-foreground",
                          holiday && HOLIDAY_FILL,
                          pending && !approved && STATUS_BORDER.Pending,
                          inRange && "shadow-[inset_0_0_0_2px_hsl(var(--primary))]",
                        )}
                      >
                        <span
                          className={cn(
                            "rounded-sm px-0.5 font-mono",
                            day === today && "bg-primary font-semibold text-primary-foreground",
                          )}
                        >
                          {formatNumber(Number(day.slice(-2)))}
                        </span>
                        {(holiday || leaves.length > 0) && (
                          <span aria-hidden className="flex h-2 items-center gap-0.5 sm:hidden">
                            {holiday && <span className={MOBILE_MARK.holiday} />}
                            {pending && <span className={MOBILE_MARK.Pending} />}
                            {approved && <span className={MOBILE_MARK.Approved} />}
                          </span>
                        )}
                        {holiday && (
                          <span className="hidden w-full break-words text-left sm:block">
                            {holiday}
                          </span>
                        )}
                        {leaves.slice(0, 2).map((leave) => (
                          <span
                            key={leave.id}
                            className={cn(
                              "hidden w-full break-words rounded border border-warning-strong/40 px-0.5 text-left sm:block",
                              STATUS_BORDER[leave.status],
                            )}
                          >
                            {leaveLabel(leave)}
                          </span>
                        ))}
                        {leaves.length > 2 && (
                          <span className="hidden sm:block">
                            {t("hrRequests.calendar.more", {
                              count: formatNumber(leaves.length - 2),
                            })}
                          </span>
                        )}
                      </button>
                    </div>
                  );
                })}
              </div>
            ))}
          </div>
          <div
            hidden={!!picker && !activeLeaves.length && !holidays.has(activeDay)}
            className="space-y-1 rounded-lg border bg-workspace/40 p-2 text-sm sm:p-3"
            aria-live="polite"
          >
            <h3 className="font-medium">{fullDate(activeDay)}</h3>
            {holidays.get(activeDay) && <p>{holidays.get(activeDay)}</p>}
            {!activeLeaves.length && !holidays.has(activeDay) && (
              <p className="text-muted-foreground">{t("hrRequests.calendar.emptyDay")}</p>
            )}
            {!!activeLeaves.length && (
              <ul className="space-y-1">
                {activeLeaves.map((leave) => (
                  <li
                    key={leave.id}
                    className={cn(
                      "break-words border-l-2 border-warning-strong/50 pl-2",
                      STATUS_BORDER[leave.status],
                    )}
                  >
                    <span className="mr-2">{leave.requesterName}</span>
                    <StatusPill tone={leave.status === "Approved" ? "success" : "warning"}>
                      {statusLabel(leave)}
                    </StatusPill>
                    {requestLink && (
                      <>
                        {" · "}
                        <Link
                          to={requestLink(leave.id)}
                          className="whitespace-nowrap font-mono text-primary underline focus-visible:outline focus-visible:outline-2 focus-visible:outline-ring"
                        >
                          {leave.code}
                        </Link>
                      </>
                    )}
                  </li>
                ))}
              </ul>
            )}
          </div>
        </>
      )}
      {!!range.length && (
        <div className="text-sm" aria-live="polite">
          {countReady && t("hrRequests.calendar.workingDays", { count: formatNumber(count) })}
          {!countReady && !countError && !calendar.isError && t("common.loading")}
          {countError && (
            <PageError
              message={t("hrRequests.calendar.countError")}
              onRetry={() =>
                countQueries
                  .filter((query) => query.isError)
                  .forEach((query) => void query.refetch())
              }
            />
          )}
        </div>
      )}
    </section>
  );
}
