import { useId, useState, type ReactNode } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { Link, useSearchParams } from "react-router-dom";
import { KeyFigureStrip } from "@/components/admin/KeyFigureStrip";
import { StatusPill, type StatusTone } from "@/components/admin/StatusPill";
import { PersonChip } from "@/components/admin/PersonChip";
import { InlineWarning, PageEmpty, PageError, PageLoading } from "@/components/PageState";
import { Button } from "@/components/ui/button";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { usePermissions } from "@/hooks/usePermissions";
import { useUiError } from "@/hooks/useUiError";
import { ADMIN_PERMS } from "@/lib/adminPermissions";
import { formatDate, formatDateTime, formatNumber } from "@/lib/displaySettings";
import { useI18n } from "@/lib/i18n";
import { IfcReleaseDialog } from "@/pages/admin/design/IfcReleaseDetail";
import { taskPath } from "@/pages/admin/work-packages/taskPath";
import { taskStatusKey } from "@/pages/admin/work-packages/workPackageFormatting";
import {
  projectMeetingsApi,
  type MeetingPerson,
  type MeetingTask,
  type ProjectMeeting,
} from "@/services/admin/projectMeetingsApi";
import { useAppSelector } from "@/store";
import { MeetingEditor, MeetingTaskForm } from "./MeetingForms";

const linkClass =
  "inline-flex min-h-11 items-center justify-self-start text-sm font-medium text-primary underline";
const summaryLinkClass =
  "inline-flex max-w-full items-center rounded-sm text-left text-sm font-medium text-foreground underline-offset-4 hover:underline focus-visible:underline focus-visible:outline focus-visible:outline-2 focus-visible:outline-ring pointer-coarse:min-h-11";
const pillClass = "max-w-full whitespace-normal";
const taskTones: Record<string, StatusTone> = {
  InProgress: "info",
  Completed: "warning",
  Verified: "success",
  Confirmed: "success",
};
const PREVIEW_SIZE = 5;

export function ProjectMeetings({ projectId }: { projectId: number }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  if (!has(ADMIN_PERMS.projectMeetingsView)) {
    return params.get("tab") === "meetings" || params.has("meeting") ? (
      <div id="project-meetings" className="scroll-mt-20">
        <PageError message={t("meetings.noPermission")} />
      </div>
    ) : null;
  }
  return <MeetingsSection projectId={projectId} />;
}

function MeetingsSection({ projectId }: { projectId: number }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const { has } = usePermissions();
  const userId = useAppSelector((state) => state.auth.user?.userId);
  const [params, setParams] = useSearchParams();
  const [creating, setCreating] = useState(false);
  const client = useQueryClient();
  const listKey = ["project-meetings", projectId, userId];
  const summaryKey = ["project-meetings-weekly-summary", projectId, userId];
  const list = useQuery({
    queryKey: listKey,
    queryFn: async ({ signal }) => (await projectMeetingsApi.list(projectId, signal)).data,
    retry: false,
  });
  const status = isAxiosError(list.error) ? list.error.response?.status : undefined;
  const data = status === 403 || status === 404 ? undefined : list.data;
  const loadError = list.isError ? uiError(list.error) : null;
  const canManage = Boolean(data?.canManage && has(ADMIN_PERMS.projectMeetingsManage));
  const minutes = useListPreview(data?.meetings ?? []);
  const summary = useWeeklySummary(projectId, summaryKey);
  const overdueIds = new Set(
    summary.isError ? [] : summary.data?.overdue.map(({ taskId }) => taskId),
  );
  const requestedMinute = params.get("meeting");
  const selected = data?.meetings.find(({ id }) => String(id) === requestedMinute);

  function selectMinute(id: number | null) {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (id === null) next.delete("meeting");
        else next.set("meeting", String(id));
        return next;
      },
      { replace: true },
    );
  }

  function updateList(meeting: ProjectMeeting) {
    void client.cancelQueries({ queryKey: listKey, exact: true });
    const updated = client.setQueryData<typeof data>(listKey, (current) => {
      if (!current) return current;
      const meetings = current.meetings.filter(({ id }) => id !== meeting.id);
      meetings.push(meeting);
      meetings.sort((a, b) => b.meetingDate.localeCompare(a.meetingDate) || b.id - a.id);
      return { ...current, meetings };
    });
    if (updated && updated.meetings.findIndex(({ id }) => id === meeting.id) >= PREVIEW_SIZE) {
      minutes.expand();
    }
    void client.invalidateQueries({ queryKey: summaryKey, exact: true });
  }

  return (
    <section
      id="project-meetings"
      className="min-w-0 scroll-mt-20 space-y-5 [overflow-wrap:anywhere]"
    >
      <h2 className="text-lg font-semibold">{t("meetings.section")}</h2>
      <WeeklySummary summary={summary} />
      <div className="erp-surface rounded-xl border border-border/80 bg-card">
        <div className="flex flex-wrap items-center justify-between gap-3 border-b px-4 py-3">
          <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
            <h3 id={minutes.headingId} className="font-semibold">
              {t("meetings.minutes")}
            </h3>
            {minutes.toggle}
          </div>
          {canManage && <Button onClick={() => setCreating(true)}>{t("meetings.create")}</Button>}
        </div>
        {data && loadError && (
          <InlineWarning message={loadError} onRetry={() => void list.refetch()} />
        )}
        {!data && loadError ? (
          <PageError message={loadError} onRetry={() => void list.refetch()} />
        ) : !data ? (
          <PageLoading />
        ) : !data.meetings.length ? (
          <PageEmpty message={t("meetings.empty")} />
        ) : (
          <ul id={minutes.listId} className="divide-y">
            {minutes.visibleItems.map((meeting) => (
              <li key={meeting.id}>
                <button
                  type="button"
                  onClick={() => selectMinute(meeting.id)}
                  className="grid min-h-11 w-full grid-cols-1 gap-1 px-4 py-3 text-left text-sm hover:bg-muted/50 focus-visible:outline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring sm:grid-cols-[auto_minmax(0,1fr)_minmax(0,32%)] sm:items-start sm:gap-4"
                >
                  <time
                    dateTime={meeting.meetingDate}
                    className="font-mono tabular-nums text-muted-foreground"
                  >
                    {formatDate(meeting.meetingDate, lang)}
                  </time>
                  <span className="min-w-0">
                    <span className="block font-medium">{meeting.title}</span>
                    <span className="mt-1 block text-xs text-muted-foreground">
                      {meeting.attendees?.trim()
                        ? t("meetings.attendeeLine", { names: meeting.attendees })
                        : t("meetings.noAttendees")}
                    </span>
                  </span>
                  <span className="flex flex-wrap items-center gap-2 text-xs sm:justify-end sm:text-right">
                    <span className="tabular-nums">
                      {t("meetings.assignedCount", {
                        conclusions: formatNumber(meeting.conclusions.length),
                        tasks: formatNumber(meeting.conclusions.filter(({ task }) => task).length),
                      })}
                    </span>
                    {meeting.conclusions.some(
                      ({ task }) => task && overdueIds.has(task.taskId),
                    ) && (
                      <StatusPill tone="warning" className={pillClass}>
                        {t("meetings.taskOverdue")}
                      </StatusPill>
                    )}
                  </span>
                </button>
              </li>
            ))}
          </ul>
        )}
      </div>
      {creating && canManage && (
        <MeetingEditor
          projectId={projectId}
          onClose={() => setCreating(false)}
          onSaved={(meeting) => {
            updateList(meeting);
            setCreating(false);
          }}
        />
      )}
      {selected && data && (
        <MeetingDetail
          key={selected.id}
          meeting={selected}
          projectId={projectId}
          canManage={canManage}
          assignees={data.assignees}
          confirmers={data.confirmers}
          onClose={() => selectMinute(null)}
          onSaved={updateList}
        />
      )}
      {requestedMinute && data && !selected && (
        <Dialog open onOpenChange={(open) => !open && selectMinute(null)}>
          <DialogContent>
            <DialogHeader>
              <DialogTitle>{t("meetings.minutes")}</DialogTitle>
              <DialogDescription>{loadError ?? t("meetings.notFound")}</DialogDescription>
            </DialogHeader>
          </DialogContent>
        </Dialog>
      )}
    </section>
  );
}

function useWeeklySummary(projectId: number, queryKey: readonly unknown[]) {
  return useQuery({
    queryKey,
    queryFn: async ({ signal }) => (await projectMeetingsApi.weeklySummary(projectId, signal)).data,
    retry: false,
  });
}

function WeeklySummary({ summary }: { summary: ReturnType<typeof useWeeklySummary> }) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [releaseId, setReleaseId] = useState<number | null>(null);
  const data = summary.data;
  return (
    <div className="space-y-3">
      <h3 className="font-semibold">{t("meetings.summary")}</h3>
      {summary.isError ? (
        <PageError message={uiError(summary.error)} onRetry={() => void summary.refetch()} />
      ) : !data ? (
        <PageLoading />
      ) : (
        <>
          <KeyFigureStrip
            className="[&_dd]:font-mono [&>div]:justify-start"
            items={[
              {
                label: t("meetings.completed"),
                value: data.completed.length,
                note: (
                  <span className="tabular-nums">
                    {t("meetings.summaryRange", {
                      from: formatDate(data.from, lang),
                      to: formatDate(data.to, lang),
                    })}
                  </span>
                ),
              },
              {
                label: t("meetings.overdue"),
                value: data.overdue.length,
                valueClassName: data.overdue.length > 0 ? "text-warning-strong" : undefined,
              },
              { label: t("meetings.pendingApprovals"), value: data.pendingApprovals.length },
            ]}
          />
          {!data.completed.length && !data.overdue.length && !data.pendingApprovals.length ? (
            <p className="text-sm text-muted-foreground">{t("meetings.emptyWeek")}</p>
          ) : (
            <div className="@container divide-y rounded-xl border border-border/80 bg-card">
              {(["overdue", "pendingApprovals", "completed"] as const).map((group) =>
                group === "pendingApprovals" ? (
                  <WeeklySummaryGroup
                    key={group}
                    title={t("meetings.pendingApprovals")}
                    items={data.pendingApprovals}
                    renderRow={(approval) => (
                      <WeeklySummaryRow
                        key={`${approval.source}-${approval.id}`}
                        person={approval.submittedByName}
                        date={
                          approval.submittedAt
                            ? t("myWork.approvals.since", {
                                date: formatDate(approval.submittedAt, lang),
                              })
                            : undefined
                        }
                        status={t(
                          approval.isConfirmation
                            ? "myWork.approvals.source.TaskConfirmation"
                            : "meetings.approvalPending",
                        )}
                        tone="warning"
                      >
                        {approval.source === "IfcRelease" ? (
                          <button
                            type="button"
                            className={summaryLinkClass}
                            onClick={() => setReleaseId(approval.id)}
                          >
                            {approval.title}
                          </button>
                        ) : (
                          <Link to={approval.linkUrl} className={summaryLinkClass}>
                            {approval.title}
                          </Link>
                        )}
                      </WeeklySummaryRow>
                    )}
                  />
                ) : (
                  <WeeklySummaryGroup
                    key={group}
                    title={t(group === "completed" ? "meetings.completed" : "meetings.overdue")}
                    items={data[group]}
                    renderRow={(task) => (
                      <WeeklySummaryRow
                        key={task.taskId}
                        person={task.assigneeName}
                        date={
                          group === "overdue" ? (
                            <span className="text-warning-strong">
                              {t("myWork.group.overdue")} {formatDate(task.dueOn, lang)}
                            </span>
                          ) : (
                            t("meetings.summaryDue", { date: formatDate(task.dueOn, lang) })
                          )
                        }
                        status={t(taskStatusKey(task.status))}
                        tone={taskTones[task.status] ?? "neutral"}
                      >
                        <Link
                          to={taskPath(task.workPackageId, task.taskId)}
                          className={summaryLinkClass}
                        >
                          {task.title}
                        </Link>
                      </WeeklySummaryRow>
                    )}
                  />
                ),
              )}
            </div>
          )}
        </>
      )}
      <IfcReleaseDialog
        releaseId={releaseId}
        onClose={() => setReleaseId(null)}
        onChanged={() => void summary.refetch()}
      />
    </div>
  );
}

function useListPreview<T>(items: T[]) {
  const { t } = useI18n();
  const listId = useId();
  const headingId = `${listId}-heading`;
  const [expanded, setExpanded] = useState(false);
  return {
    listId,
    headingId,
    expand: () => setExpanded(true),
    visibleItems: expanded ? items : items.slice(0, PREVIEW_SIZE),
    toggle: items.length > PREVIEW_SIZE && (
      <Button
        type="button"
        size="sm"
        variant="ghost"
        id={`${listId}-toggle`}
        aria-labelledby={`${listId}-toggle ${headingId}`}
        aria-controls={listId}
        aria-expanded={expanded}
        onClick={() => setExpanded(!expanded)}
      >
        {t(expanded ? "meetings.showLess" : "common.viewAll")}
      </Button>
    ),
  };
}

function WeeklySummaryGroup<T>({
  title,
  items,
  renderRow,
}: {
  title: string;
  items: T[];
  renderRow: (item: T) => ReactNode;
}) {
  const { listId, headingId, visibleItems, toggle } = useListPreview(items);
  if (!items.length) return null;
  return (
    <section>
      <div className="flex flex-wrap items-center justify-between gap-2 bg-workspace/65 px-4 py-2">
        <h4 id={headingId} className="text-sm font-semibold">
          {title}
        </h4>
        {toggle}
      </div>
      <ul id={listId} className="divide-y">
        {visibleItems.map(renderRow)}
      </ul>
    </section>
  );
}

function WeeklySummaryRow({
  children,
  person,
  date,
  status,
  tone,
}: {
  children: ReactNode;
  person?: string | null;
  date?: ReactNode;
  status: string;
  tone: StatusTone;
}) {
  return (
    <li className="grid grid-cols-1 justify-items-start gap-1 px-4 py-2 @2xl:grid-cols-[minmax(0,1fr)_10rem_9rem_9rem] @2xl:items-center @2xl:gap-4">
      <div className="min-w-0 max-w-full @2xl:[overflow-wrap:anywhere]">{children}</div>
      <div className="flex min-w-0 max-w-full flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground @2xl:contents">
        {person?.trim() && (
          <PersonChip
            name={person}
            size="xs"
            className="max-w-full [&>span:last-child]:whitespace-normal"
          />
        )}
        <span className="tabular-nums @max-2xl:empty:hidden @2xl:col-start-3 @2xl:whitespace-nowrap">
          {date}
        </span>
      </div>
      <StatusPill tone={tone} className={`${pillClass} max-w-full whitespace-normal`}>
        {status}
      </StatusPill>
    </li>
  );
}

function MeetingDetail({
  meeting,
  projectId,
  canManage,
  assignees,
  confirmers,
  onClose,
  onSaved,
}: {
  meeting: ProjectMeeting;
  projectId: number;
  canManage: boolean;
  assignees: MeetingPerson[];
  confirmers: MeetingPerson[];
  onClose: () => void;
  onSaved: (meeting: ProjectMeeting) => void;
}) {
  const { t, lang } = useI18n();
  const [editing, setEditing] = useState(false);
  const [conclusionId, setConclusionId] = useState<number | null>(null);
  const assignment = meeting.conclusions.find(({ id }) => id === conclusionId);
  return (
    <Dialog open onOpenChange={(open) => !open && onClose()}>
      <DialogContent className="max-h-[calc(100dvh_-_2rem)] grid-rows-[auto_minmax(0,1fr)] overflow-hidden [overflow-wrap:anywhere] sm:max-w-5xl">
        <DialogHeader className="pr-10 text-left">
          <div className="flex flex-wrap items-center justify-between gap-2">
            <DialogTitle className="min-w-0 flex-1 basis-56 leading-snug">
              {meeting.title}
            </DialogTitle>
            {canManage && (
              <Button size="sm" variant="outline" onClick={() => setEditing(true)}>
                {t("meetings.edit")}
              </Button>
            )}
          </div>
          <DialogDescription>
            {t("meetings.recorded", {
              date: formatDate(meeting.meetingDate, lang),
              person: meeting.createdByName,
            })}
          </DialogDescription>
        </DialogHeader>
        <div className="min-h-0 space-y-4 overflow-y-auto overscroll-contain pr-1">
          <p className="whitespace-pre-wrap text-sm">
            {meeting.attendees?.trim()
              ? t("meetings.attendeeLine", { names: meeting.attendees })
              : t("meetings.noAttendees")}
          </p>
          <MeetingText meeting={meeting} />
          <section className="space-y-2">
            <h3 className="text-sm font-semibold">{t("meetings.conclusions")}</h3>
            {meeting.conclusions.length ? (
              <ol className="list-decimal divide-y border-t ps-5 text-sm marker:font-semibold marker:text-muted-foreground">
                {meeting.conclusions.map(({ id, text, task }) => (
                  <li key={id} className="py-3 ps-1">
                    <div className="grid grid-cols-1 items-start gap-2 lg:grid-cols-[minmax(0,1fr)_minmax(0,3fr)] lg:gap-4">
                      <p className="whitespace-pre-wrap font-medium">{text}</p>
                      {task ? (
                        <MeetingTaskFacts task={task} />
                      ) : canManage ? (
                        <Button
                          className="justify-self-start lg:justify-self-end"
                          size="sm"
                          variant="outline"
                          onClick={() => setConclusionId(id)}
                        >
                          {t("meetings.assign")}
                        </Button>
                      ) : (
                        <p className="text-sm text-muted-foreground">{t("meetings.unassigned")}</p>
                      )}
                    </div>
                  </li>
                ))}
              </ol>
            ) : (
              <p className="text-sm text-muted-foreground">{t("meetings.emptyConclusions")}</p>
            )}
          </section>
          <details className="border-t">
            <summary className="min-h-11 cursor-pointer py-3 text-sm font-medium">
              {t("meetings.history")}
            </summary>
            {meeting.history.length ? (
              <ol className="divide-y pb-3">
                {meeting.history.map(({ changedByName, changedAt, before }, index) => (
                  <li key={`${changedAt}-${index}`} className="space-y-3 py-3">
                    <p className="text-sm text-muted-foreground">
                      {t("meetings.changedBy", {
                        person: changedByName,
                        date: formatDateTime(changedAt, lang),
                      })}
                    </p>
                    <p className="text-sm font-medium">
                      {before.title} · {formatDate(before.meetingDate, lang)}
                    </p>
                    <MeetingText meeting={before} showAttendees />
                    {before.conclusions.length > 0 && (
                      <div className="space-y-1">
                        <h4 className="text-sm font-semibold">{t("meetings.conclusions")}</h4>
                        <ul className="list-disc space-y-1 ps-5 text-sm">
                          {before.conclusions.map((text, row) => (
                            <li key={row} className="whitespace-pre-wrap">
                              {text}
                            </li>
                          ))}
                        </ul>
                      </div>
                    )}
                  </li>
                ))}
              </ol>
            ) : (
              <p className="pb-3 text-sm text-muted-foreground">{t("meetings.emptyHistory")}</p>
            )}
          </details>
          {editing && canManage && (
            <MeetingEditor
              projectId={projectId}
              meeting={meeting}
              onClose={() => setEditing(false)}
              onSaved={(updated) => {
                onSaved(updated);
                setEditing(false);
              }}
            />
          )}
          {assignment && canManage && (
            <MeetingTaskForm
              projectId={projectId}
              minuteId={meeting.id}
              conclusion={assignment}
              assignees={assignees}
              confirmers={confirmers}
              onClose={() => setConclusionId(null)}
              onSaved={(updated) => {
                onSaved(updated);
                setConclusionId(null);
              }}
            />
          )}
        </div>
      </DialogContent>
    </Dialog>
  );
}

function MeetingText({
  meeting,
  showAttendees = false,
}: {
  meeting: Pick<ProjectMeeting, "attendees" | "content">;
  showAttendees?: boolean;
}) {
  const { t } = useI18n();
  return (
    <dl className="space-y-3 text-sm">
      {showAttendees && (
        <div>
          <dt className="font-semibold">{t("meetings.attendees")}</dt>
          <dd className="mt-1 whitespace-pre-wrap">
            {meeting.attendees || t("meetings.noAttendees")}
          </dd>
        </div>
      )}
      <div>
        <dt className="font-semibold">{t("meetings.content")}</dt>
        <dd className="mt-1 whitespace-pre-wrap">{meeting.content || t("meetings.noContent")}</dd>
      </div>
    </dl>
  );
}

function MeetingTaskFacts({ task }: { task: MeetingTask }) {
  const { t, lang } = useI18n();
  const { has } = usePermissions();
  return (
    <div className="grid min-w-0 grid-cols-1 items-start gap-2 lg:grid-cols-[minmax(0,1fr)_auto]">
      <dl className="grid min-w-0 grid-cols-2 gap-3 text-sm max-sm:[overflow-wrap:anywhere] lg:grid-cols-[minmax(0,1fr)_minmax(0,1fr)_minmax(0,6rem)_minmax(0,13rem)] [&_dt]:mb-1 [&_dt]:text-xs [&_dt]:text-muted-foreground">
        <div>
          <dt className="text-muted-foreground">{t("meetings.assignee")}</dt>
          <dd>
            <PersonChip
              name={task.assigneeName}
              className="max-w-full [&>span:last-child]:whitespace-normal"
            />
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("meetings.confirmer")}</dt>
          <dd>
            <PersonChip
              name={task.confirmerName}
              fallback={t("meetings.noConfirmer")}
              className="max-w-full [&>span:last-child]:whitespace-normal"
            />
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("meetings.due")}</dt>
          <dd className="font-mono">{formatDate(task.dueOn, lang)}</dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("meetings.statusProgress")}</dt>
          <dd>
            <StatusPill
              className={`${pillClass} max-sm:max-w-full max-sm:whitespace-normal`}
              tone={taskTones[task.status] ?? "neutral"}
            >
              {t("meetings.statusProgressValue", {
                status: t(taskStatusKey(task.status)),
                progress: formatNumber(task.progressPercent),
              })}
            </StatusPill>
          </dd>
        </div>
      </dl>
      {has(ADMIN_PERMS.workPackages) && (
        <Link to={taskPath(task.workPackageId, task.taskId)} className={linkClass}>
          {t("meetings.openTask")}
        </Link>
      )}
    </div>
  );
}
