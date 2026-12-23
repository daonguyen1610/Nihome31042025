import { useId, useState, type ReactNode } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { Link, useSearchParams } from "react-router-dom";
import { PersonChip } from "@/components/admin/PersonChip";
import { PageEmpty, PageError, PageLoading } from "@/components/PageState";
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

const linkClass = "inline-flex min-h-11 items-center text-sm font-medium text-primary underline";
const summaryLinkClass =
  "inline-flex items-center rounded-sm text-left text-sm font-medium text-foreground underline-offset-4 hover:underline focus-visible:underline focus-visible:outline focus-visible:outline-2 focus-visible:outline-ring pointer-coarse:min-h-11";
const SUMMARY_PREVIEW_SIZE = 5;

export function ProjectMeetings({ projectId }: { projectId: number }) {
  const { t } = useI18n();
  const { has } = usePermissions();
  const [params] = useSearchParams();
  if (!has(ADMIN_PERMS.projectMeetingsView)) {
    return params.get("tab") === "meetings" ? (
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
  const data = list.isError ? undefined : list.data;
  const canManage = Boolean(data?.canManage && has(ADMIN_PERMS.projectMeetingsManage));
  const requestedMinute = params.get("tab") === "meetings" ? params.get("meeting") : null;
  const selected = data?.meetings.find(({ id }) => String(id) === requestedMinute);

  function selectMinute(id: number | null) {
    setParams(
      (current) => {
        const next = new URLSearchParams(current);
        if (id === null) next.delete("meeting");
        else {
          next.set("tab", "meetings");
          next.set("meeting", String(id));
        }
        return next;
      },
      { replace: true },
    );
  }

  function updateList(meeting: ProjectMeeting) {
    void client.cancelQueries({ queryKey: listKey, exact: true });
    client.setQueryData<typeof data>(listKey, (current) => {
      if (!current) return current;
      const meetings = current.meetings.filter(({ id }) => id !== meeting.id);
      meetings.push(meeting);
      meetings.sort((a, b) => b.meetingDate.localeCompare(a.meetingDate) || b.id - a.id);
      return { ...current, meetings };
    });
    void client.invalidateQueries({ queryKey: summaryKey, exact: true });
  }

  return (
    <section id="project-meetings" className="scroll-mt-20 space-y-5 rounded-xl border bg-card p-4">
      <h2 className="text-lg font-semibold">{t("meetings.section")}</h2>
      <WeeklySummary projectId={projectId} queryKey={summaryKey} />
      <div className="space-y-3 border-t pt-4">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <h3 className="font-semibold">{t("meetings.minutes")}</h3>
          {canManage && <Button onClick={() => setCreating(true)}>{t("meetings.create")}</Button>}
        </div>
        {list.isError ? (
          <PageError message={uiError(list.error)} onRetry={() => void list.refetch()} />
        ) : !data ? (
          <PageLoading />
        ) : !data.meetings.length ? (
          <PageEmpty message={t("meetings.empty")} />
        ) : (
          <ul className="divide-y rounded-lg border">
            {data.meetings.map((meeting) => (
              <li key={meeting.id}>
                <button
                  type="button"
                  onClick={() => selectMinute(meeting.id)}
                  className="block min-h-11 w-full px-3 py-2 text-left hover:bg-muted/50 focus-visible:outline focus-visible:outline-2 focus-visible:-outline-offset-2 focus-visible:outline-ring"
                >
                  <span className="block text-sm font-medium [overflow-wrap:anywhere]">
                    {meeting.title}
                  </span>
                  <span className="mt-1 block text-xs text-muted-foreground">
                    {t("meetings.row", {
                      date: formatDate(meeting.meetingDate, lang),
                      conclusions: formatNumber(meeting.conclusions.length),
                      tasks: formatNumber(meeting.conclusions.filter(({ task }) => task).length),
                    })}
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
              <DialogDescription>{t("meetings.notFound")}</DialogDescription>
            </DialogHeader>
          </DialogContent>
        </Dialog>
      )}
    </section>
  );
}

function WeeklySummary({
  projectId,
  queryKey,
}: {
  projectId: number;
  queryKey: readonly unknown[];
}) {
  const { t, lang } = useI18n();
  const uiError = useUiError();
  const [releaseId, setReleaseId] = useState<number | null>(null);
  const summary = useQuery({
    queryKey,
    queryFn: async ({ signal }) => (await projectMeetingsApi.weeklySummary(projectId, signal)).data,
    retry: false,
  });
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
          <p className="text-sm text-muted-foreground">
            {t("meetings.summaryRange", {
              from: formatDate(data.from, lang),
              to: formatDate(data.to, lang),
            })}
          </p>
          <div className="divide-y rounded-lg border">
            {(["completed", "overdue"] as const).map((group) => (
              <WeeklySummaryGroup
                key={group}
                title={t(group === "completed" ? "meetings.completed" : "meetings.overdue")}
                items={data[group]}
                renderRow={(task) => (
                  <WeeklySummaryRow
                    key={task.taskId}
                    person={task.assigneeName}
                    metadata={[
                      t("meetings.summaryDue", { date: formatDate(task.dueOn, lang) }),
                      t(taskStatusKey(task.status)),
                    ]}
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
            ))}
            <WeeklySummaryGroup
              title={t("meetings.pendingApprovals")}
              items={data.pendingApprovals}
              renderRow={(approval) => (
                <WeeklySummaryRow
                  key={`${approval.source}-${approval.id}`}
                  person={approval.submittedByName}
                  metadata={[
                    approval.submittedAt &&
                      t("myWork.approvals.since", { date: formatDate(approval.submittedAt, lang) }),
                    t(
                      approval.isConfirmation
                        ? "myWork.approvals.source.TaskConfirmation"
                        : "meetings.approvalPending",
                    ),
                  ]}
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
          </div>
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

function WeeklySummaryGroup<T>({
  title,
  items,
  renderRow,
}: {
  title: string;
  items: T[];
  renderRow: (item: T) => ReactNode;
}) {
  const { t } = useI18n();
  const listId = useId();
  const [expanded, setExpanded] = useState(false);
  const visibleItems = expanded ? items : items.slice(0, SUMMARY_PREVIEW_SIZE);
  return (
    <section className="px-3 py-2">
      <div className="flex flex-wrap items-center justify-between gap-x-3 gap-y-1">
        <h4 id={`${listId}-heading`} className="text-sm font-semibold">
          {title}{" "}
          <span className="font-mono text-muted-foreground">({formatNumber(items.length)})</span>
        </h4>
        {items.length > SUMMARY_PREVIEW_SIZE && (
          <Button
            type="button"
            size="sm"
            variant="ghost"
            id={`${listId}-toggle`}
            aria-labelledby={`${listId}-toggle ${listId}-heading`}
            aria-controls={listId}
            aria-expanded={expanded}
            onClick={() => setExpanded(!expanded)}
          >
            {t(expanded ? "meetings.showLess" : "common.viewAll")}
          </Button>
        )}
      </div>
      {items.length > 0 && (
        <ul id={listId} className="mt-1 divide-y">
          {visibleItems.map(renderRow)}
        </ul>
      )}
    </section>
  );
}

function WeeklySummaryRow({
  children,
  person,
  metadata,
}: {
  children: ReactNode;
  person?: string | null;
  metadata: (string | null | undefined)[];
}) {
  return (
    <li className="flex flex-col gap-1 py-1.5 [overflow-wrap:anywhere] sm:flex-row sm:items-baseline sm:justify-between sm:gap-4">
      <div className="min-w-0">{children}</div>
      <p className="text-xs text-muted-foreground sm:max-w-[60%] sm:text-right">
        {person?.trim() && (
          <>
            <PersonChip
              name={person}
              size="xs"
              className="max-w-full align-middle [&>span:last-child]:whitespace-normal"
            />
            {" · "}
          </>
        )}
        {metadata.filter(Boolean).join(" · ")}
      </p>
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
      <DialogContent className="[overflow-wrap:anywhere] sm:max-w-2xl">
        <DialogHeader>
          <DialogTitle className="leading-snug">{meeting.title}</DialogTitle>
          <DialogDescription>
            {t("meetings.recorded", {
              date: formatDate(meeting.meetingDate, lang),
              person: meeting.createdByName,
            })}
          </DialogDescription>
        </DialogHeader>
        {canManage && (
          <div>
            <Button variant="outline" onClick={() => setEditing(true)}>
              {t("meetings.edit")}
            </Button>
          </div>
        )}
        <MeetingText meeting={meeting} />
        <section className="space-y-2">
          <h3 className="text-sm font-semibold">{t("meetings.conclusions")}</h3>
          {meeting.conclusions.length ? (
            <ul className="divide-y rounded-lg border">
              {meeting.conclusions.map(({ id, text, task }) => (
                <li key={id} className="space-y-3 p-3">
                  <p className="whitespace-pre-wrap text-sm">{text}</p>
                  {task ? (
                    <MeetingTaskFacts task={task} />
                  ) : canManage ? (
                    <Button size="sm" variant="outline" onClick={() => setConclusionId(id)}>
                      {t("meetings.assign")}
                    </Button>
                  ) : null}
                </li>
              ))}
            </ul>
          ) : (
            <p className="text-sm text-muted-foreground">{t("meetings.emptyConclusions")}</p>
          )}
        </section>
        <details className="rounded-lg border px-3">
          <summary className="min-h-11 cursor-pointer py-3 text-sm font-medium">
            {t("meetings.history")}
          </summary>
          {meeting.history.length ? (
            <ol className="space-y-3 pb-3">
              {meeting.history.map(({ changedByName, changedAt, before }, index) => (
                <li key={`${changedAt}-${index}`} className="space-y-3 rounded-lg bg-muted/40 p-3">
                  <p className="text-sm text-muted-foreground">
                    {t("meetings.changedBy", {
                      person: changedByName,
                      date: formatDateTime(changedAt, lang),
                    })}
                  </p>
                  <p className="text-sm font-medium">
                    {before.title} · {formatDate(before.meetingDate, lang)}
                  </p>
                  <MeetingText meeting={before} />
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
      </DialogContent>
    </Dialog>
  );
}

function MeetingText({ meeting }: { meeting: Pick<ProjectMeeting, "attendees" | "content"> }) {
  const { t } = useI18n();
  return (
    <dl className="space-y-3 text-sm">
      <div>
        <dt className="font-semibold">{t("meetings.attendees")}</dt>
        <dd className="mt-1 whitespace-pre-wrap">
          {meeting.attendees || t("meetings.noAttendees")}
        </dd>
      </div>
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
    <div className="rounded-lg border border-border/60 bg-workspace/40 p-3">
      <dl className="grid gap-2 text-sm sm:grid-cols-2">
        <div>
          <dt className="text-muted-foreground">{t("meetings.assignee")}</dt>
          <dd>
            <PersonChip
              name={task.assigneeName}
              className="[&>span:last-child]:whitespace-normal"
            />
          </dd>
        </div>
        <div>
          <dt className="text-muted-foreground">{t("meetings.confirmer")}</dt>
          <dd>
            <PersonChip
              name={task.confirmerName}
              fallback={t("meetings.noConfirmer")}
              className="[&>span:last-child]:whitespace-normal"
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
            {t("meetings.statusProgressValue", {
              status: t(taskStatusKey(task.status)),
              progress: formatNumber(task.progressPercent),
            })}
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
